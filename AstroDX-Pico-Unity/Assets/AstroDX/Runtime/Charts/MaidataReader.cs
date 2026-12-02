using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using SimaiSharp;
using SimaiSharp.Internal.Errors;
using SimaiSharp.Structures;

namespace AstroDX.Runtime
{
    /// <summary>
    ///     Reads a user song folder (a <c>maidata.txt</c> plus its local audio file) into the runtime model.
    ///     <para>
    ///         Everything comes from the user's own extracted files: metadata from <c>maidata.txt</c> key/value
    ///         sections, charts from the official SimaiSharp deserializer, audio and cover from the folder next
    ///         to the maidata file. Nothing is downloaded, generated or substituted; a folder that cannot be read
    ///         raises <see cref="MaidataException" /> with the exact path (and, for chart errors, the simai
    ///         line/character position) instead of returning placeholder content.
    ///     </para>
    ///     <para>
    ///         Format reference: the simai notation pages (maidata keys <c>title</c>, <c>artist</c>, <c>des</c>,
    ///         <c>first</c>, <c>lv_N</c>, <c>inote_N</c> and their per-difficulty overrides).
    ///     </para>
    /// </summary>
    public static class MaidataReader
    {
        public const string MaidataFileName = "maidata.txt";

        /// <summary>Audio file names looked up first, in priority order.</summary>
        private static readonly string[] TrackFileNames = { "track.mp3", "track.ogg", "track.wav" };

        /// <summary>Extensions accepted for the deterministic fallback audio lookup.</summary>
        private static readonly string[] AudioExtensions = { ".mp3", ".ogg", ".wav" };

        /// <summary>Cover file names looked up first, in priority order.</summary>
        private static readonly string[] CoverFileNames = { "bg.jpg", "bg.png", "bg.jpeg" };

        private static readonly string[] DifficultyNames =
        {
            string.Empty, "EASY", "BASIC", "ADVANCED", "EXPERT", "MASTER", "Re:MASTER", "ORIGINAL"
        };

        /// <summary>
        ///     Loads the metadata and every non-empty chart section of a song folder.
        /// </summary>
        /// <param name="directory">The folder that holds <c>maidata.txt</c> and the track audio.</param>
        /// <exception cref="MaidataException">
        ///     The folder, the maidata file, a chart section, the metadata values or the audio track are missing
        ///     or invalid. The message names the folder and the exact problem.
        /// </exception>
        public static SongRecord ReadSong(string directory)
        {
            string root = NormalizeDirectory(directory);
            if (!Directory.Exists(root))
                throw new MaidataException(root + ": the song folder does not exist.");

            string maidataPath = Path.Combine(root, MaidataFileName);
            if (!File.Exists(maidataPath))
                throw new MaidataException(root + ": " + MaidataFileName + " is missing.");

            Dictionary<string, string> values = ReadKeyValues(maidataPath);

            var difficulties = new List<DifficultyRecord>(7);
            foreach (KeyValuePair<string, string> pair in values)
            {
                if (!TryParseChartKey(pair.Key, out int index))
                    continue;
                if (string.IsNullOrWhiteSpace(pair.Value))
                    continue;

                difficulties.Add(new DifficultyRecord
                {
                    Index = index,
                    Name = GetDifficultyName(index),
                    Level = Value(values, "lv_" + IndexText(index)),
                    Designer = Unescape(FirstNonEmpty(Value(values, "des_" + IndexText(index)), Value(values, "des"))),
                    Simai = pair.Value,
                    FirstOffset = ResolveFirstOffset(values, root, index)
                });
            }

            if (difficulties.Count == 0)
                throw new MaidataException(root + ": " + MaidataFileName + " has no non-empty inote_N chart section.");

            difficulties.Sort((left, right) => left.Index.CompareTo(right.Index));

            string audio = FindAudio(root);
            if (audio == null)
                throw new MaidataException(
                    root + ": no track audio file was found. Expected one of " + string.Join(", ", TrackFileNames) +
                    ", " + string.Join("/", AudioExtensions) + " files (or another audio file) directly inside the song folder.");

            return new SongRecord
            {
                Id = ComputeSongId(root),
                Directory = root,
                Title = Unescape(Value(values, "title")),
                Artist = Unescape(Value(values, "artist")),
                AudioPath = audio,
                CoverPath = FindCover(root) ?? string.Empty,
                SourceName = ReadSourceName(root),
                Difficulties = difficulties.ToArray()
            };
        }

        /// <summary>
        ///     Reads one difficulty of a song into a playable, time ordered chart.
        /// </summary>
        /// <exception cref="MaidataException">
        ///     The chart text is missing, cannot be parsed by the simai deserializer (the message carries the
        ///     line and character of the syntax error) or maps onto invalid runtime values.
        /// </exception>
        public static RhythmChart ReadChart(SongRecord song, DifficultyRecord difficulty)
        {
            if (song == null)
                throw new ArgumentNullException(nameof(song));
            if (difficulty == null)
                throw new ArgumentNullException(nameof(difficulty));
            if (string.IsNullOrWhiteSpace(difficulty.Simai))
                throw new MaidataException(Describe(song, difficulty) + " has no chart text.");

            MaiChart parsed = Deserialize(song, difficulty);
            NoteDefinition[] notes = SimaiChartMapper.Expand(parsed);

            double endTime = parsed.FinishTiming ?? 0.0;
            if (double.IsNaN(endTime) || double.IsInfinity(endTime))
                throw new MaidataException(Describe(song, difficulty) +
                                           " reaches a non-finite finish time; check its BPM and subdivision values.");

            for (int i = 0; i < notes.Length; i++)
            {
                double noteEnd = notes[i].EndTime;
                if (noteEnd > endTime)
                    endTime = noteEnd;
            }

            return new RhythmChart
            {
                Title = song.Title ?? string.Empty,
                Difficulty = difficulty.Name ?? string.Empty,
                Level = difficulty.Level ?? string.Empty,
                FirstOffset = difficulty.FirstOffset,
                Notes = notes,
                EndTime = endTime
            };
        }

        private static MaiChart Deserialize(SongRecord song, DifficultyRecord difficulty)
        {
            try
            {
                return SimaiConvert.Deserialize(difficulty.Simai);
            }
            catch (SimaiException exception)
            {
                // SimaiSharp reports the position of the offending token; keep it visible for chart authors.
                var error = new MaidataException(
                    Describe(song, difficulty) + " has a simai syntax error at line " +
                    exception.line.ToString(CultureInfo.InvariantCulture) + ", character " +
                    exception.character.ToString(CultureInfo.InvariantCulture) + " (" + exception.GetType().Name + ").",
                    exception)
                {
                    Line = exception.line,
                    Character = exception.character
                };
                throw error;
            }
            catch (Exception exception) when (!(exception is MaidataException))
            {
                throw new MaidataException(
                    Describe(song, difficulty) + " could not be parsed: " + exception.Message, exception);
            }
        }

        private static string Describe(SongRecord song, DifficultyRecord difficulty)
        {
            string directory = string.IsNullOrEmpty(song.Directory) ? "(unknown folder)" : song.Directory;
            string name = string.IsNullOrEmpty(difficulty.Name) ? "difficulty" : difficulty.Name;
            return "inote_" + IndexText(difficulty.Index) + " (" + name + ") of '" + directory + "'";
        }

        /// <summary>
        ///     Reads the maidata key/value sections once through the vendored <see cref="SimaiFile" /> reader, which
        ///     also detects the file encoding (UTF-8 with or without a BOM, UTF-16, ...).
        /// </summary>
        private static Dictionary<string, string> ReadKeyValues(string maidataPath)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                using (var file = new SimaiFile(new FileInfo(maidataPath)))
                {
                    foreach (KeyValuePair<string, string> pair in file.ToKeyValuePairs())
                    {
                        if (string.IsNullOrEmpty(pair.Key))
                            continue;

                        // Later sections win, matching the single-value lookup behaviour of the reader.
                        values[pair.Key] = pair.Value;
                    }
                }
            }
            catch (Exception exception) when (!(exception is MaidataException))
            {
                throw new MaidataException(maidataPath + " could not be read: " + exception.Message, exception);
            }

            return values;
        }

        private static bool TryParseChartKey(string key, out int index)
        {
            index = 0;
            const string prefix = "inote_";
            if (key == null || !key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return false;

            string suffix = key.Substring(prefix.Length);
            return int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out index) && index >= 0;
        }

        private static string GetDifficultyName(int index)
        {
            if (index > 0 && index < DifficultyNames.Length)
                return DifficultyNames[index];

            // Custom levels carry their own index; keep it visible instead of hiding the section.
            return "CUSTOM " + index.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        ///     Per-difficulty <c>first_N</c> wins when it carries data, otherwise the shared <c>first</c> applies
        ///     (the documented difficulty-override rule).
        /// </summary>
        private static double ResolveFirstOffset(Dictionary<string, string> values, string root, int index)
        {
            string specific = Value(values, "first_" + IndexText(index));
            if (!string.IsNullOrWhiteSpace(specific))
                return ParseSeconds(specific, root, "first_" + IndexText(index));

            string shared = Value(values, "first");
            return string.IsNullOrWhiteSpace(shared) ? 0.0 : ParseSeconds(shared, root, "first");
        }

        private static double ParseSeconds(string text, string root, string key)
        {
            if (!double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ||
                double.IsNaN(value) || double.IsInfinity(value))
                throw new MaidataException(root + ": &" + key + " is not a valid number of seconds: '" + text.Trim() + "'.");

            return value;
        }

        private static string Value(Dictionary<string, string> values, string key)
        {
            return values.TryGetValue(key, out string value) ? value.Trim() : string.Empty;
        }

        private static string FirstNonEmpty(string specific, string shared)
        {
            return string.IsNullOrEmpty(specific) ? shared : specific;
        }

        private static string IndexText(int index)
        {
            return index.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        ///     The track file: the canonical <c>track.*</c> names first, then the deterministic fallback over the
        ///     audio files that sit directly inside the song folder. Directories that need to be searched are not
        ///     entered, so a nested folder can never inject an unexpected track.
        /// </summary>
        private static string FindAudio(string root)
        {
            for (int i = 0; i < TrackFileNames.Length; i++)
            {
                string candidate = Path.Combine(root, TrackFileNames[i]);
                if (File.Exists(candidate))
                    return candidate;
            }

            string[] files;
            try
            {
                files = Directory.GetFiles(root);
            }
            catch (Exception exception)
            {
                throw new MaidataException(root + " could not be listed: " + exception.Message, exception);
            }

            string best = null;
            bool bestIsTrack = false;
            for (int i = 0; i < files.Length; i++)
            {
                string file = files[i];
                if (!HasAudioExtension(file))
                    continue;

                bool isTrack = IsTrackFile(file);
                if (best == null || (isTrack && !bestIsTrack) ||
                    (isTrack == bestIsTrack &&
                     string.CompareOrdinal(Path.GetFileName(file), Path.GetFileName(best)) < 0))
                {
                    best = file;
                    bestIsTrack = isTrack;
                }
            }

            return best;
        }

        private static bool HasAudioExtension(string path)
        {
            string extension = Path.GetExtension(path);
            for (int i = 0; i < AudioExtensions.Length; i++)
                if (string.Equals(extension, AudioExtensions[i], StringComparison.OrdinalIgnoreCase))
                    return true;

            return false;
        }

        private static bool IsTrackFile(string path)
        {
            return string.Equals(Path.GetFileNameWithoutExtension(path), "track", StringComparison.OrdinalIgnoreCase);
        }

        static string ReadSourceName(string root)
        {
            try
            {
                var marker = new FileInfo(Path.Combine(root, "SOURCE.txt"));
                if (!marker.Exists || marker.Length > 4096) return "";
                using var reader = marker.OpenText();
                for (string line = reader.ReadLine(); line != null; line = reader.ReadLine())
                {
                    if (line.StartsWith("astrodx:inote:", StringComparison.Ordinal)) return "INOTE";
                    if (line.StartsWith("astrodx:awmc:", StringComparison.Ordinal)) return "AWMC";
                    if (line.StartsWith("astrodx:talobot:", StringComparison.Ordinal)) return "TaloBot";
                    if (line.StartsWith("astrodx:mai2:", StringComparison.Ordinal)) return "Mai2 / OneCat";
                    if (Uri.TryCreate(line, UriKind.Absolute, out var url))
                    {
                        if (url.Host is "majdata.net" or "www.majdata.net") return "Majdata.Net";
                        if (url.Host is "adxdls.saop.cc" or "astrodx-charts.saop.cc") return "INOTE";
                        if (url.Host is "download.wmc.pub" or "when.axql.love") return "AWMC";
                        if (url.Host == "adx.talobot.top") return "TaloBot";
                        if (url.Scheme == Uri.UriSchemeHttps || url.Scheme == Uri.UriSchemeHttp) return url.Host;
                    }
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            return "";
        }

        private static string FindCover(string root)
        {
            for (int i = 0; i < CoverFileNames.Length; i++)
            {
                string candidate = Path.Combine(root, CoverFileNames[i]);
                if (File.Exists(candidate))
                    return candidate;
            }

            string[] files;
            try
            {
                files = Directory.GetFiles(root);
            }
            catch (Exception exception)
            {
                throw new MaidataException(root + " could not be listed: " + exception.Message, exception);
            }

            string best = null;
            for (int i = 0; i < files.Length; i++)
            {
                string file = files[i];
                string stem = Path.GetFileNameWithoutExtension(file);
                if (!string.Equals(stem, "bg", StringComparison.OrdinalIgnoreCase))
                    continue;

                string extension = Path.GetExtension(file);
                if (!string.Equals(extension, ".jpg", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(extension, ".jpeg", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (best == null || string.CompareOrdinal(Path.GetFileName(file), Path.GetFileName(best)) < 0)
                    best = file;
            }

            return best;
        }

        private static string NormalizeDirectory(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory))
                throw new MaidataException("A song folder path is required.");

            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(directory);
            }
            catch (Exception exception)
            {
                throw new MaidataException("'" + directory + "' is not a valid song folder path.", exception);
            }

            string root = Path.GetPathRoot(fullPath) ?? string.Empty;
            int end = fullPath.Length;
            while (end > root.Length &&
                   (fullPath[end - 1] == Path.DirectorySeparatorChar || fullPath[end - 1] == Path.AltDirectorySeparatorChar))
                end--;

            return end == fullPath.Length ? fullPath : fullPath.Substring(0, end);
        }

        /// <summary>
        ///     Content-derived song identity: the same folder always maps to the same id, so library settings such
        ///     as play counts survive restarts and rescans.
        /// </summary>
        private static string ComputeSongId(string root)
        {
            using (SHA1 sha1 = SHA1.Create())
            {
                byte[] hash = sha1.ComputeHash(Encoding.UTF8.GetBytes(root));
                var builder = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                    builder.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));

                return builder.ToString();
            }
        }

        /// <summary>
        ///     Restores the characters that a maidata file has to store in escaped form: the notation spec defines
        ///     half-width backslash followed by a full-width <c>＆</c>, <c>＋</c>, <c>％</c> or <c>￥</c>.
        /// </summary>
        private static string Unescape(string value)
        {
            if (string.IsNullOrEmpty(value) || value.IndexOf('\\') < 0)
                return value;

            return value.Replace("\\\uFF06", "&")
                        .Replace("\\\uFF0B", "+")
                        .Replace("\\\uFF05", "%")
                        .Replace("\\\uFFE5", "\\");
        }
    }
}
