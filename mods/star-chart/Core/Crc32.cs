using System;
using System.Text;

namespace ShapeOfDreamsStarChart.Core
{
    /// <summary>
    /// Deterministic IEEE 802.3 CRC32 implementation (pure C# 5.0, zero external dependencies).
    /// </summary>
    public static class Crc32
    {
        private static readonly uint[] Table = BuildTable();

        private static uint[] BuildTable()
        {
            uint[] table = new uint[256];
            const uint poly = 0xEDB88320u;
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int bit = 0; bit < 8; bit++)
                {
                    if ((c & 1u) != 0u)
                    {
                        c = poly ^ (c >> 1);
                    }
                    else
                    {
                        c >>= 1;
                    }
                }
                table[i] = c;
            }
            return table;
        }

        public static uint Compute(byte[] data, int offset, int count)
        {
            if (data == null || count <= 0) return 0u;
            uint crc = 0xFFFFFFFFu;
            int end = offset + count;
            for (int i = offset; i < end; i++)
            {
                crc = Table[(crc ^ data[i]) & 0xFFu] ^ (crc >> 8);
            }
            return crc ^ 0xFFFFFFFFu;
        }

        public static uint Compute(string prefixAscii, byte[] payload)
        {
            uint crc = 0xFFFFFFFFu;
            if (!string.IsNullOrEmpty(prefixAscii))
            {
                byte[] prefixBytes = Encoding.ASCII.GetBytes(prefixAscii);
                for (int i = 0; i < prefixBytes.Length; i++)
                {
                    crc = Table[(crc ^ prefixBytes[i]) & 0xFFu] ^ (crc >> 8);
                }
            }
            if (payload != null)
            {
                for (int i = 0; i < payload.Length; i++)
                {
                    crc = Table[(crc ^ payload[i]) & 0xFFu] ^ (crc >> 8);
                }
            }
            return crc ^ 0xFFFFFFFFu;
        }

        public static string FormatHex8(uint value)
        {
            return value.ToString("X8");
        }
    }
}
