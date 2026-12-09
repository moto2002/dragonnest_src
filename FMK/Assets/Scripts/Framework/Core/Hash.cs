using System;
using System.Collections.Generic;
using System.Text;

namespace NewFramework.Core
{
    /// <summary>
    /// 原工程 XCommon.XHash 的现代化实现：
    ///   num = (num << 5) + num + c  →  线性累计 + 5 位左移 + 自身相加
    /// 雪崩率高、无冲突处理。InterfaceRegistry / AssetBundleManager 都用它计算 hash key。
    /// 命名冲突由 Debug.Assert 检测。
    ///
    /// 新增原版没有的：反查表（hash→string）+ StringBuilder 重载 + byte[] 重载。
    /// 反查表给 AssetBundleManager 的依赖链做 bundle hash→name 反查用。
    /// </summary>
    public static class HashUtil
    {
        /// <summary>5 位左移常量。原工程 XCommon 内部常量 _idx = 5。</summary>
        private const int Shift = 5;

        // hash → string 反查表（懒初始化）
        private static readonly Dictionary<uint, string> _reverse = new Dictionary<uint, string>();

        // ============================================================
        //  Hash 计算
        // ============================================================

        public static uint Hash(string str)
        {
            if (string.IsNullOrEmpty(str)) return 0;
            uint num = 0;
            for (int i = 0; i < str.Length; i++)
                num = (num << Shift) + num + (uint)str[i];
            return num;
        }

        /// <summary>忽略大小写版本，接口注册时若类名大小写不一致可用。</summary>
        public static uint HashLower(string str)
        {
            if (string.IsNullOrEmpty(str)) return 0;
            uint num = 0;
            for (int i = 0; i < str.Length; i++)
            {
                char c = str[i];
                if (c >= 'A' && c <= 'Z') c = (char)(c - 'A' + 'a');
                num = (num << Shift) + num + (uint)c;
            }
            return num;
        }

        /// <summary>StringBuilder 重载（原版 XCommon 有）。</summary>
        public static uint Hash(StringBuilder sb)
        {
            if (sb == null || sb.Length == 0) return 0;
            uint num = 0;
            for (int i = 0; i < sb.Length; i++)
                num = (num << Shift) + num + (uint)sb[i];
            return num;
        }

        /// <summary>byte[] 重载（原版 XCommon 有）。</summary>
        public static uint Hash(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return 0;
            uint num = 0;
            for (int i = 0; i < bytes.Length; i++)
                num = (num << Shift) + num + bytes[i];
            return num;
        }

        // ============================================================
        //  反查表（原工程没有，我们加的）
        // ============================================================

        /// <summary>
        /// 注册 hash→string 反查映射。AssetBundleManager 初始化时会为每个 bundle 名字调一次。
        /// 同 hash 被多个不同字符串注册 → 后注册的会覆盖（这是 hash 碰撞在设计上允许的）。
        /// </summary>
        public static void SetString(uint hash, string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            _reverse[hash] = name;
        }

        /// <summary>按 hash 反查原始字符串。找不到返回 null。</summary>
        public static string GetString(uint hash)
        {
            _reverse.TryGetValue(hash, out var s);
            return s;
        }

        /// <summary>批量注册（方便一次性初始化多个）。</summary>
        public static void SetStringRange(IEnumerable<KeyValuePair<uint, string>> pairs)
        {
            if (pairs == null) return;
            foreach (var kv in pairs)
                SetString(kv.Key, kv.Value);
        }

        public static void ClearReverse() => _reverse.Clear();
    }
}
