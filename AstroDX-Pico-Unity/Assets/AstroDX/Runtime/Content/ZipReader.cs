using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace AstroDX.Runtime.Content
{
    /// <summary>
    ///     Minimal ZIP local-file-header / central-directory reader used by
    ///     <see cref="AdxArchive" />. Reads the central directory to validate entries,
    ///     then streams each member's data in bounded chunks during installation —
    ///     never materializing an archive-sized copy of anything.
    ///     Supports stored (0) and deflate (8) methods, which is what .adx/.zip
    ///     level and skin packages use in practice.
    /// </summary>
    internal static class ZipFormat
    {
        public const uint LocalHeaderSignature = 0x04034b50;
        public const uint CentralSignature = 0x02014b50;
        public const uint EndSignature = 0x06054b50;
        public const uint DataDescriptorSignature = 0x08074b50;

        public const ushort MethodStored = 0;
        public const ushort MethodDeflate = 8;

        /// <summary>Normal per-entry hard limit (official scale: packages up to 2 GiB).</summary>
        public const long MaxEntryBytes = 2L * 1024 * 1024 * 1024 - 1;

        public const long MaxArchiveBytes = 2L * 1024 * 1024 * 1024;

        /// <summary>Sane cap so a corrupt archive can't force unbounded work.</summary>
        public const int MaxEntries = 100_000;

        public static ushort ReadUInt16(byte[] buffer, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(offset, 2));

        public static uint ReadUInt32(byte[] buffer, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(offset, 4));
    }

    internal sealed class ZipEntry
    {
        public string Name = string.Empty;
        public ushort Method;
        public uint Crc32;
        public long CompressedSize;
        public long UncompressedSize;
        public long LocalHeaderOffset;
        public ushort Flags;
        public uint ExternalAttributes;
    }

    internal sealed class ZipReader : IDisposable
    {
        private readonly Stream _stream;
        private readonly long _length;
        private readonly byte[] _buffer = new byte[64];

        public ZipReader(Stream stream)
        {
            _stream = stream ?? throw new ArgumentNullException(nameof(stream));
            if (!stream.CanRead || !stream.CanSeek)
                throw new ArgumentException("Stream must be readable and seekable.", nameof(stream));
            _length = stream.Length;
        }

        public long Length => _length;

        /// <summary>
        ///     Locates and parses the central directory. Also validates the archive
        ///     does not exceed the documented 2 GiB scale.
        /// </summary>
        public List<ZipEntry> ReadCentralDirectory()
        {
            if (_length < 22)
                throw new InvalidDataException("File is too small to be a ZIP archive.");

            if (_length > ZipFormat.MaxArchiveBytes)
                throw new InvalidDataException(
                    $"Archive is {_length} bytes; the documented maximum is {ZipFormat.MaxArchiveBytes}.");

            // Scan backwards for the End Of Central Directory record (max comment 64KiB).
            var tailLength = (int)Math.Min(_length, 22 + 65535);
            var tail = ReadBytesAt(_length - tailLength, tailLength);

            var eocdOffset = -1;
            for (var i = tail.Length - 22; i >= 0; i--)
            {
                if (ZipFormat.ReadUInt32(tail, i) == ZipFormat.EndSignature)
                {
                    eocdOffset = i;
                    break;
                }
            }

            if (eocdOffset < 0)
                throw new InvalidDataException("End of central directory record not found (not a ZIP archive?).");

            var eocd = tail.AsSpan(eocdOffset, Math.Min(22, tail.Length - eocdOffset));
            var entryCount = (int)BinaryPrimitives.ReadUInt16LittleEndian(eocd.Slice(10));
            var centralSize = BinaryPrimitives.ReadUInt32LittleEndian(eocd.Slice(12));
            var centralOffset = BinaryPrimitives.ReadUInt32LittleEndian(eocd.Slice(16));

            if (entryCount > ZipFormat.MaxEntries)
                throw new InvalidDataException($"Archive claims {entryCount} entries; refusing.");

            // ZIP64 guard: classic EOCD only; 0xFFFF/0xFFFFFFFF markers mean ZIP64.
            if (centralOffset == 0xFFFFFFFF || centralSize == 0xFFFFFFFF ||
                entryCount == ushort.MaxValue)
                throw new InvalidDataException("ZIP64 archives are not supported.");

            if ((long)centralOffset + centralSize > _length)
                throw new InvalidDataException("Central directory extends past end of file (corrupt archive).");

            var central = ReadBytesAt(centralOffset, checked((int)centralSize));

            var entries = new List<ZipEntry>(entryCount);
            var position = 0;
            for (var index = 0; index < entryCount; index++)
            {
                if (position + 46 > central.Length ||
                    ZipFormat.ReadUInt32(central, position) != ZipFormat.CentralSignature)
                    throw new InvalidDataException($"Corrupt central directory entry {index}.");

                var entry = new ZipEntry
                {
                    Flags = (ushort)ZipFormat.ReadUInt16(central, position + 8),
                    Method = (ushort)ZipFormat.ReadUInt16(central, position + 10),
                    Crc32 = ZipFormat.ReadUInt32(central, position + 16),
                    CompressedSize = ZipFormat.ReadUInt32(central, position + 20),
                    UncompressedSize = ZipFormat.ReadUInt32(central, position + 24),
                    ExternalAttributes = ZipFormat.ReadUInt32(central, position + 38),
                    LocalHeaderOffset = ZipFormat.ReadUInt32(central, position + 42)
                };

                var nameLength = ZipFormat.ReadUInt16(central, position + 28);
                var extraLength = ZipFormat.ReadUInt16(central, position + 30);
                var commentLength = ZipFormat.ReadUInt16(central, position + 32);

                if (position + 46 + nameLength + extraLength + commentLength > central.Length)
                    throw new InvalidDataException($"Central directory entry {index} overruns buffer.");

                entry.Name = DecodeName(central, position + 46, nameLength, entry.Flags);

                if (entry.Method is not (ZipFormat.MethodStored or ZipFormat.MethodDeflate))
                    throw new InvalidDataException(
                        $"Entry \"{entry.Name}\" uses unsupported compression method {entry.Method}.");

                entries.Add(entry);
                position += 46 + nameLength + extraLength + commentLength;
            }

            return entries;
        }

        /// <summary>
        ///     Streams one entry's decompressed bytes to <paramref name="output" /> in
        ///     bounded chunks. Verifies CRC32 and sizes. Returns bytes written.
        /// </summary>
        public long Extract(ZipEntry entry, Stream output, IProgress<long>? progress = null)
        {
            var header = ReadBytesAt(entry.LocalHeaderOffset, 30);
            if (ZipFormat.ReadUInt32(header, 0) != ZipFormat.LocalHeaderSignature)
                throw new InvalidDataException($"Bad local header for \"{entry.Name}\".");

            var nameLength = ZipFormat.ReadUInt16(header, 26);
            var extraLength = ZipFormat.ReadUInt16(header, 28);

            var dataOffset = entry.LocalHeaderOffset + 30 + nameLength + extraLength;
            if (dataOffset + entry.CompressedSize > _length)
                throw new InvalidDataException($"Entry \"{entry.Name}\" data extends past end of file.");

            _stream.Seek(dataOffset, SeekOrigin.Begin);

            var crc = new Crc32();
            long written = 0;

            switch (entry.Method)
            {
                case ZipFormat.MethodStored:
                {
                    var chunk = new byte[64 * 1024];
                    long remaining = entry.CompressedSize;
                    while (remaining > 0)
                    {
                        var take = (int)Math.Min(remaining, chunk.Length);
                        var read = ReadExactly(_stream, chunk, 0, take);
                        if (read < take)
                            throw new InvalidDataException($"Entry \"{entry.Name}\" is truncated.");
                        output.Write(chunk, 0, take);
                        crc.Update(chunk, 0, take);
                        written += take;
                        remaining -= take;
                        progress?.Report(written);
                    }

                    break;
                }

                case ZipFormat.MethodDeflate:
                {
                    // Wrap the archive stream region in a bounded read stream, then inflate.
                    using var region = new BoundedReadOnlyStream(_stream, dataOffset, entry.CompressedSize);
                    using var inflater = new System.IO.Compression.DeflateStream(
                        region, System.IO.Compression.CompressionMode.Decompress);
                    var chunk = new byte[64 * 1024];
                    int read;
                    while ((read = inflater.Read(chunk, 0, chunk.Length)) > 0)
                    {
                        if (written + read > entry.UncompressedSize)
                            throw new InvalidDataException(
                                $"Entry \"{entry.Name}\" decompresses beyond its declared size (expansion bomb).");
                        output.Write(chunk, 0, read);
                        crc.Update(chunk, 0, read);
                        written += read;
                        progress?.Report(written);
                    }

                    if (written != entry.UncompressedSize)
                        throw new InvalidDataException(
                            $"Entry \"{entry.Name}\" decompressed to {written} bytes, expected {entry.UncompressedSize}.");

                    break;
                }

                default:
                    throw new InvalidDataException($"Unsupported method for \"{entry.Name}\".");
            }

            if (crc.Value != entry.Crc32)
                throw new InvalidDataException(
                    $"Entry \"{entry.Name}\" failed CRC check (got 0x{crc.Value:X8}, expected 0x{entry.Crc32:X8}).");

            return written;
        }

        private byte[] ReadBytesAt(long offset, int count)
        {
            if (offset < 0 || offset + count > _length)
                throw new InvalidDataException("Attempted read outside archive bounds.");

            var result = new byte[count];
            _stream.Seek(offset, SeekOrigin.Begin);
            ReadExactly(_stream, result, 0, count);
            return result;
        }

        private static int ReadExactly(Stream stream, byte[] buffer, int offset, int count)
        {
            var total = 0;
            while (total < count)
            {
                var read = stream.Read(buffer, offset + total, count - total);
                if (read <= 0)
                    break;
                total += read;
            }

            return total;
        }

        private static string DecodeName(byte[] buffer, int offset, int length, ushort flags)
        {
            // Bit 11 = UTF-8; otherwise CP437 (approximated with Latin-1 superset).
            if ((flags & 0x0800) != 0)
                return Encoding.UTF8.GetString(buffer, offset, length);

            // netstandard2.1 has no Encoding.Latin1; ISO-8859-1 (codepage 28591) is
            // built into the Mono/Unity profile as a static-safe fallback.
            var iso8859 = Encoding.GetEncoding(28591);
            return iso8859.GetString(buffer, offset, length);
        }

        public void Dispose() { }
    }

    /// <summary>Read-only view of one archive region; the underlying stream is shared.</summary>
    internal sealed class BoundedReadOnlyStream : Stream
    {
        private readonly Stream _inner;
        private readonly long _start;
        private long _remaining;

        public BoundedReadOnlyStream(Stream inner, long start, long length)
        {
            _inner = inner;
            _start = start;
            _remaining = length;
            inner.Seek(start, SeekOrigin.Begin);
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => _start + _remaining;

        public override long Position
        {
            get => _start + (Length - _start - _remaining);
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_remaining <= 0)
                return 0;
            var take = (int)Math.Min(count, _remaining);
            var read = _inner.Read(buffer, offset, take);
            _remaining -= read;
            return read;
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>Standard CRC-32 (IEEE 802.3), used for ZIP entry verification.</summary>
    internal struct Crc32
    {
        private static readonly uint[] Table = BuildTable();

        public uint Value;

        private static uint[] BuildTable()
        {
            var table = new uint[256];
            for (var i = 0; i < 256; i++)
            {
                var c = (uint)i;
                for (var k = 0; k < 8; k++)
                    c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                table[i] = c;
            }

            return table;
        }

        public void Update(byte[] data, int offset, int count)
        {
            var crc = Value ^ 0xFFFFFFFFu;
            for (var i = 0; i < count; i++)
                crc = Table[(crc ^ data[offset + i]) & 0xFF] ^ (crc >> 8);
            Value = crc ^ 0xFFFFFFFFu;
        }
    }
}
