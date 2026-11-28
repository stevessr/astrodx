using System;
using System.IO;
using System.Security.Cryptography;

namespace AstroDX.Runtime.Content
{
    /// <summary>The single reviewed CC0 bundle; see repository DebugContent/LICENSES.md.</summary>
    public static class DebugBundle
    {
        public const string PackageName = "AstroDX-Debug-CC0.adx";
        public const string StagedFolderName = "Debug";
        public const string Sha256 = "1d8207d8d18d74e2d233921178374d9c193186124b3106c7ceb3933a76c4ddf4";
        public const int Length = 14957425;

        public static bool Matches(string path)
        {
            if (!File.Exists(path)) return false;
            using var input = File.OpenRead(path);
            if (input.Length != Length) return false;
            using var hash = SHA256.Create();
            return MatchesDigest(hash.ComputeHash(input));
        }

        public static bool Matches(byte[] bytes)
        {
            if (bytes == null || bytes.Length != Length) return false;
            using var hash = SHA256.Create();
            return MatchesDigest(hash.ComputeHash(bytes));
        }

        private static bool MatchesDigest(byte[] digest)
        {
            const string hex = "0123456789abcdef";
            for (int i = 0; i < digest.Length; i++)
                if (hex[digest[i] >> 4] != Sha256[i * 2]
                    || hex[digest[i] & 15] != Sha256[i * 2 + 1]) return false;
            return true;
        }
    }
}
