using System;
using System.IO;
using System.Security.Cryptography;

namespace NewFramework.AssetBundle
{
    /// <summary>
    /// bundle 加密/校验（原版资源包保护的最小实现）。
    ///
    /// 容器格式（小端）：
    ///   [0..4)   magic "XBC" + 版本 0x01
    ///   [4..8)   int32 明文长度
    ///   [8..24)  MD5(明文) 16 字节
    ///   [24..28) CRC32(明文) 4 字节
    ///   [28..)   密文 = 明文逐字节 XOR 0x99
    ///
    /// 加载侧先校验 magic/长度/MD5/CRC，任一失败即拒绝加载（篡改包负例）。
    /// </summary>
    public static class XBundleCipher
    {
        public const byte XorKey = 0x99;

        /// <summary> magic 4 字节 + 长度 4 + MD5 16 + CRC 4。 </summary>
        public const int HeaderSize = 28;

        /// <summary>明文长度上限（防御畸形包头导致超大分配）。</summary>
        public const int MaxPlainLength = 512 * 1024 * 1024;

        private static readonly byte[] Magic = { (byte)'X', (byte)'B', (byte)'C', 0x01 };

        private static uint[] _crcTable;

        /// <summary>判断字节流是否为本格式加密包（只看 magic）。</summary>
        public static bool IsEncrypted(byte[] data)
        {
            if (data == null || data.Length < HeaderSize) return false;
            for (int i = 0; i < Magic.Length; i++)
            {
                if (data[i] != Magic[i]) return false;
            }
            return true;
        }

        /// <summary>加密明文，返回可直接落盘的完整包。</summary>
        public static byte[] Encrypt(byte[] plain)
        {
            if (plain == null) throw new ArgumentNullException(nameof(plain));

            byte[] result = new byte[HeaderSize + plain.Length];

            Buffer.BlockCopy(Magic, 0, result, 0, Magic.Length);
            WriteInt32(result, 4, plain.Length);

            byte[] md5;
            using (var h = MD5.Create()) md5 = h.ComputeHash(plain);
            Buffer.BlockCopy(md5, 0, result, 8, 16);

            WriteUInt32(result, 24, Crc32(plain, 0, plain.Length));

            for (int i = 0; i < plain.Length; i++)
                result[HeaderSize + i] = (byte)(plain[i] ^ XorKey);

            return result;
        }

        /// <summary>解密并校验；失败时 plain=null、error=原因。</summary>
        public static bool TryDecrypt(byte[] encrypted, out byte[] plain, out string error)
        {
            plain = null;
            error = null;

            if (encrypted == null || encrypted.Length == 0)
            {
                error = "数据为空";
                return false;
            }
            if (encrypted.Length < HeaderSize || !IsEncrypted(encrypted))
            {
                error = "不是加密包（magic 不匹配）";
                return false;
            }

            int length = ReadInt32(encrypted, 4);
            if (length < 0 || length > MaxPlainLength)
            {
                error = "长度字段非法: " + length;
                return false;
            }
            if (encrypted.Length != HeaderSize + length)
            {
                error = "包被截断: 期望 " + (HeaderSize + length) + " 字节，实际 " + encrypted.Length + " 字节";
                return false;
            }

            byte[] decrypted = new byte[length];
            for (int i = 0; i < length; i++)
                decrypted[i] = (byte)(encrypted[HeaderSize + i] ^ XorKey);

            byte[] md5;
            using (var h = MD5.Create()) md5 = h.ComputeHash(decrypted);
            for (int i = 0; i < 16; i++)
            {
                if (md5[i] != encrypted[8 + i])
                {
                    error = "MD5 校验失败（包被篡改）";
                    return false;
                }
            }

            uint expectedCrc = ReadUInt32(encrypted, 24);
            uint actualCrc = Crc32(decrypted, 0, decrypted.Length);
            if (expectedCrc != actualCrc)
            {
                error = "CRC 校验失败（包被篡改）";
                return false;
            }

            plain = decrypted;
            return true;
        }

        /// <summary>从文件读并解密；IO 异常也走 error 返回，不抛出。</summary>
        public static bool TryDecryptFile(string path, out byte[] plain, out string error)
        {
            plain = null;
            error = null;

            if (string.IsNullOrEmpty(path))
            {
                error = "路径为空";
                return false;
            }

            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(path);
            }
            catch (Exception ex)
            {
                error = "读取失败: " + ex.Message;
                return false;
            }

            return TryDecrypt(bytes, out plain, out error);
        }

        // ============================================================
        //  工具
        // ============================================================

        private static uint Crc32(byte[] data, int offset, int count)
        {
            uint[] table = _crcTable;
            if (table == null)
            {
                table = BuildCrcTable();
                _crcTable = table;
            }

            uint crc = 0xFFFFFFFFu;
            for (int i = 0; i < count; i++)
                crc = (crc >> 8) ^ table[(crc ^ data[offset + i]) & 0xFF];

            return crc ^ 0xFFFFFFFFu;
        }

        private static uint[] BuildCrcTable()
        {
            var table = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int k = 0; k < 8; k++)
                    c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                table[i] = c;
            }
            return table;
        }

        private static void WriteInt32(byte[] buffer, int offset, int value)
        {
            buffer[offset] = (byte)value;
            buffer[offset + 1] = (byte)(value >> 8);
            buffer[offset + 2] = (byte)(value >> 16);
            buffer[offset + 3] = (byte)(value >> 24);
        }

        private static void WriteUInt32(byte[] buffer, int offset, uint value)
        {
            buffer[offset] = (byte)value;
            buffer[offset + 1] = (byte)(value >> 8);
            buffer[offset + 2] = (byte)(value >> 16);
            buffer[offset + 3] = (byte)(value >> 24);
        }

        private static int ReadInt32(byte[] buffer, int offset)
        {
            return buffer[offset]
                 | (buffer[offset + 1] << 8)
                 | (buffer[offset + 2] << 16)
                 | (buffer[offset + 3] << 24);
        }

        private static uint ReadUInt32(byte[] buffer, int offset)
        {
            return (uint)(buffer[offset]
                 | (buffer[offset + 1] << 8)
                 | (buffer[offset + 2] << 16)
                 | (buffer[offset + 3] << 24));
        }
    }
}
