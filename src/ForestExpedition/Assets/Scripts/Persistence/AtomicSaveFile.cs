using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace ForestExpedition.Persistence
{
    /// <summary>Checksum-verified local snapshots, flushed before an atomic replacement with a previous-good backup.</summary>
    public sealed class AtomicSaveFile
    {
        private const string Header = "FOREST-SNAPSHOT-1";
        private const int MaximumBytes = 32 * 1024 * 1024;
        private readonly string path;
        public bool Exists => File.Exists(path) || File.Exists(path + ".backup");
        public AtomicSaveFile(string path) { this.path = Path.GetFullPath(path ?? throw new ArgumentNullException(nameof(path))); }

        public void Write(string payload)
        {
            if (payload == null) throw new ArgumentNullException(nameof(payload));
            byte[] bytes = Encoding.UTF8.GetBytes(payload);
            if (bytes.Length > MaximumBytes - 256) throw new IOException("The expedition snapshot exceeds its size budget.");
            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? throw new ArgumentException("A snapshot directory is required."));
            string temporary = path + ".pending";
            try
            {
                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                {
                    byte[] prefix = Encoding.ASCII.GetBytes(Header + "\n" + Digest(bytes) + "\n");
                    stream.Write(prefix, 0, prefix.Length); stream.Write(bytes, 0, bytes.Length); stream.Flush(true);
                }
                // A recovered backup must not be replaced with the damaged primary on the next save.
                if (File.Exists(path)) File.Replace(temporary, path, Read(path, out _, out _) ? path + ".backup" : null, true);
                else File.Move(temporary, path);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        public bool TryRead(out string payload, out bool recoveredBackup, out string error)
        {
            recoveredBackup = false;
            if (Read(path, out payload, out error)) return true;
            string primaryError = error;
            if (Read(path + ".backup", out payload, out string backupError)) { recoveredBackup = true; error = primaryError; return true; }
            error = Exists ? primaryError + "; backup: " + backupError : string.Empty;
            return false;
        }

        private static bool Read(string source, out string payload, out string error)
        {
            payload = string.Empty; error = string.Empty;
            try
            {
                var info = new FileInfo(source);
                if (!info.Exists) { error = "Snapshot missing"; return false; }
                if (info.Length > MaximumBytes) throw new InvalidDataException("Snapshot exceeds its size budget.");
                string text = File.ReadAllText(source, Encoding.UTF8);
                int first = text.IndexOf('\n'), second = first >= 0 ? text.IndexOf('\n', first + 1) : -1;
                if (first < 0 || second < 0 || text.Substring(0, first) != Header) throw new InvalidDataException("Unknown snapshot format.");
                string candidate = text.Substring(second + 1);
                string digest = text.Substring(first + 1, second - first - 1);
                if (!string.Equals(digest, Digest(Encoding.UTF8.GetBytes(candidate)), StringComparison.Ordinal)) throw new InvalidDataException("Snapshot checksum mismatch.");
                payload = candidate; return true;
            }
            catch (Exception exception) when (exception is IOException || exception is InvalidDataException || exception is UnauthorizedAccessException || exception is ArgumentException)
            { error = exception.Message; return false; }
        }

        private static string Digest(byte[] bytes)
        { using (var sha = SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(bytes)); }
    }
}
