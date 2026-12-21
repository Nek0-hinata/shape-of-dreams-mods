using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace ShapeOfDreamsSaveManager
{
    // All replacements are staged beside the destination on the same volume.
    internal static class SaveStorage
    {
        internal static void WriteAtomic(string path, string text)
        {
            WriteAtomic(path, new UTF8Encoding(false).GetBytes(text));
        }

        internal static void WriteAtomic(string path, byte[] bytes)
        {
            string staged = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (FileStream stream = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (File.Exists(path)) File.Replace(staged, path, null);
                else File.Move(staged, path);
            }
            finally
            {
                if (File.Exists(staged)) File.Delete(staged);
            }
        }

        internal static string Hash(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
        }

        internal static string ResolveContinue(string directory, string recordedName)
        {
            if (!Directory.Exists(directory)) return "";
            if (!string.IsNullOrEmpty(recordedName))
            {
                if (!string.Equals(Path.GetFileName(recordedName), recordedName, StringComparison.Ordinal) ||
                    recordedName.IndexOfAny(new[] { '/', '\\', ':' }) >= 0)
                    throw new InvalidDataException("Invalid Continue filename.");
                string recorded = Path.Combine(directory, recordedName);
                return File.Exists(recorded) ? recorded : "";
            }
            string[] files = Directory.GetFiles(directory, "r_continue*.json");
            // Legacy slots with multiple profiles require explicit metadata.
            return files.Length == 1 ? files[0] : "";
        }
    }
}
