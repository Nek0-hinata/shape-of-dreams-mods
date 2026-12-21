using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;

namespace ShapeOfDreamsSaveManager.Core
{
    public static class ArchiveCodec
    {
        public const string ArchiveExtension = ".dtz";
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        private static readonly JsonSerializerSettings CompactJson = new JsonSerializerSettings
        {
            Formatting = Formatting.None,
            NullValueHandling = NullValueHandling.Ignore
        };

        private static readonly JsonSerializerSettings IndentedJson = new JsonSerializerSettings
        {
            Formatting = Formatting.Indented,
            NullValueHandling = NullValueHandling.Ignore
        };

        public static string SerializeCompact(object value)
        {
            return JsonConvert.SerializeObject(value, CompactJson);
        }

        public static string SerializeIndented(object value)
        {
            return JsonConvert.SerializeObject(value, IndentedJson);
        }

        public static void WriteAtomicText(string path, string utf8Text)
        {
            WriteAtomic(path, Utf8NoBom.GetBytes(utf8Text ?? ""));
        }

        public static void WriteAtomic(string path, byte[] bytes)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("Destination path is required.", "path");
            if (bytes == null) throw new ArgumentNullException("bytes");

            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            string staged = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (FileStream stream = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }

                if (File.Exists(path))
                {
                    File.Replace(staged, path, null);
                }
                else
                {
                    File.Move(staged, path);
                }
            }
            finally
            {
                try
                {
                    if (File.Exists(staged)) File.Delete(staged);
                }
                catch
                {
                }
            }
        }

        public static byte[] CompressUtf8(string text)
        {
            byte[] raw = Utf8NoBom.GetBytes(text ?? "");
            return CompressBytes(raw);
        }

        public static byte[] CompressBytes(byte[] raw)
        {
            using (MemoryStream output = new MemoryStream())
            {
                using (GZipStream gzip = new GZipStream(output, CompressionLevel.Optimal, true))
                {
                    gzip.Write(raw, 0, raw.Length);
                }
                return output.ToArray();
            }
        }

        public static string DecompressUtf8(byte[] gzBytes)
        {
            if (gzBytes == null || gzBytes.Length == 0)
            {
                throw new InvalidDataException("Archive payload is empty.");
            }
            using (MemoryStream input = new MemoryStream(gzBytes))
            using (GZipStream gzip = new GZipStream(input, CompressionMode.Decompress))
            using (StreamReader reader = new StreamReader(gzip, Utf8NoBom))
            {
                return reader.ReadToEnd();
            }
        }

        public static string ComputeSha256Hex(byte[] bytes)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(bytes);
                return BitConverter.ToString(hash).Replace("-", "");
            }
        }

        public static string ComputeFileSha256Hex(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
            {
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
            }
        }

        public static void WriteArchive(
            string path,
            ArchiveEnvelope envelope,
            out string sha256,
            out long uncompressedBytes,
            out long compressedBytes)
        {
            if (envelope == null || string.IsNullOrEmpty(envelope.ContinueDataJson))
            {
                throw new InvalidDataException("Archive envelope has no ContinueDataJson.");
            }

            string json = JsonConvert.SerializeObject(envelope, CompactJson);
            byte[] raw = Utf8NoBom.GetBytes(json);
            byte[] compressed = CompressBytes(raw);
            sha256 = ComputeSha256Hex(compressed);
            uncompressedBytes = raw.LongLength;
            compressedBytes = compressed.LongLength;

            if (envelope.Record != null)
            {
                envelope.Record.PayloadSha256 = sha256;
                envelope.Record.UncompressedBytes = uncompressedBytes;
                envelope.Record.CompressedBytes = compressedBytes;
            }

            WriteAtomic(path, compressed);
        }

        public static ArchiveEnvelope ReadArchive(string path, string expectedSha256)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                throw new FileNotFoundException("Archive file not found.", path);
            }

            byte[] compressed = File.ReadAllBytes(path);
            if (!string.IsNullOrEmpty(expectedSha256))
            {
                string actual = ComputeSha256Hex(compressed);
                if (!string.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("Archive SHA-256 mismatch.");
                }
            }

            string json = DecompressUtf8(compressed);
            ArchiveEnvelope envelope = JsonConvert.DeserializeObject<ArchiveEnvelope>(json);
            if (envelope == null || string.IsNullOrEmpty(envelope.ContinueDataJson))
            {
                throw new InvalidDataException("Archive payload is missing continueData.");
            }

            if (envelope.Record == null)
            {
                envelope.Record = new SlotRecord();
            }
            if (string.IsNullOrEmpty(envelope.Record.PayloadSha256))
            {
                envelope.Record.PayloadSha256 = ComputeSha256Hex(compressed);
            }
            envelope.Record.CompressedBytes = compressed.LongLength;
            return envelope;
        }

        public static void ValidateSafeFileName(string name)
        {
            if (string.IsNullOrEmpty(name) ||
                !string.Equals(Path.GetFileName(name), name, StringComparison.Ordinal) ||
                name.IndexOfAny(new[] { '/', '\\', ':' }) >= 0 ||
                name.IndexOf("..", StringComparison.Ordinal) >= 0)
            {
                throw new InvalidDataException("Unsafe filename: " + (name ?? ""));
            }
        }
    }
}
