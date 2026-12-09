using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace NewFramework.Core
{
    /// <summary>存档文件中的单条键值（JsonUtility 序列化载体）。</summary>
    [Serializable]
    internal sealed class XSaveEntry
    {
        public string k;
        public string v;
    }

    /// <summary>存档文件根结构。</summary>
    [Serializable]
    internal sealed class XSaveFileData
    {
        public int version = 1;
        public List<XSaveEntry> entries = new List<XSaveEntry>();
    }

    /// <summary>
    /// 键值型本地存档（纯数据层，不依赖单例）。
    ///
    /// 职责：
    ///   - string / int / float / bool 类型读写；
    ///   - 标记 dirty，显式 <see cref="Save"/> 落盘（临时文件 + 替换，降低半写风险）；
    ///   - <see cref="Load"/> 读回，文件缺失/损坏时安全降级为空数据。
    ///
    /// 与 <see cref="XSaveService"/> 的关系：本类是可直接 new 的存储单元（便于测试多文件/临时路径），
    /// 业务通常用单例服务即可。
    /// </summary>
    public sealed class XSaveStore
    {
        private readonly Dictionary<string, string> _data =
            new Dictionary<string, string>(StringComparer.Ordinal);

        private string _filePath;
        private bool _dirty;

        /// <summary>落盘路径（Init 后有效）。</summary>
        public string FilePath { get { return _filePath; } }

        /// <summary>内存中是否有尚未落盘的修改。</summary>
        public bool Dirty { get { return _dirty; } }

        /// <summary>键值条目数。</summary>
        public int Count { get { return _data.Count; } }

        /// <summary>P8-7：全部键值快照（查看器/调试用；只读枚举，键序按字母排，不影响状态）。</summary>
        public List<KeyValuePair<string, string>> Snapshot()
        {
            var list = new List<KeyValuePair<string, string>>(_data.Count);
            foreach (var kv in _data) list.Add(kv);
            list.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            return list;
        }

        /// <summary>绑定文件并立即读入（文件不存在则从空开始）。</summary>
        public void Init(string filePath)
        {
            _filePath = filePath;
            Load();
        }

        /// <summary>从磁盘读入并覆盖内存数据。</summary>
        public bool Load()
        {
            _data.Clear();
            _dirty = false;

            if (string.IsNullOrEmpty(_filePath) || !File.Exists(_filePath)) return false;

            try
            {
                string json = File.ReadAllText(_filePath, Encoding.UTF8);
                var file = JsonUtility.FromJson<XSaveFileData>(json);
                if (file != null && file.entries != null)
                {
                    for (int i = 0; i < file.entries.Count; i++)
                    {
                        var e = file.entries[i];
                        if (e == null || string.IsNullOrEmpty(e.k)) continue;
                        _data[e.k] = e.v;
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                GameDebug.singleton.Error("[XSaveStore] Load 失败: ", ex.Message);
                return false;
            }
        }

        /// <summary>把内存数据落盘（临时文件 + 替换）。成功返回 true。</summary>
        public bool Save()
        {
            if (string.IsNullOrEmpty(_filePath))
            {
                GameDebug.singleton.Error("[XSaveStore] Save 失败：未绑定文件路径");
                return false;
            }

            try
            {
                string dir = Path.GetDirectoryName(_filePath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                var file = new XSaveFileData();
                foreach (var kv in _data)
                {
                    file.entries.Add(new XSaveEntry { k = kv.Key, v = kv.Value });
                }

                string json = JsonUtility.ToJson(file);
                string tmp = _filePath + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));

                // 先写临时文件再替换，避免写入中断留下半截文件
                if (File.Exists(_filePath)) File.Delete(_filePath);
                File.Move(tmp, _filePath);

                _dirty = false;
                return true;
            }
            catch (Exception ex)
            {
                GameDebug.singleton.Error("[XSaveStore] Save 失败: ", ex.Message);
                return false;
            }
        }

        /// <summary>是否包含键。</summary>
        public bool Has(string key)
        {
            return !string.IsNullOrEmpty(key) && _data.ContainsKey(key);
        }

        public string GetString(string key, string defaultValue = null)
        {
            if (string.IsNullOrEmpty(key)) return defaultValue;
            string value;
            return _data.TryGetValue(key, out value) ? value : defaultValue;
        }

        public void SetString(string key, string value)
        {
            if (string.IsNullOrEmpty(key)) return;

            if (value == null)
            {
                if (_data.Remove(key)) _dirty = true;
                return;
            }

            string old;
            if (!_data.TryGetValue(key, out old) || !string.Equals(old, value, StringComparison.Ordinal))
            {
                _data[key] = value;
                _dirty = true;
            }
        }

        public int GetInt(string key, int defaultValue = 0)
        {
            string text = GetString(key, null);
            int value;
            return !string.IsNullOrEmpty(text) &&
                   int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
                ? value
                : defaultValue;
        }

        public void SetInt(string key, int value)
        {
            SetString(key, value.ToString(CultureInfo.InvariantCulture));
        }

        public float GetFloat(string key, float defaultValue = 0f)
        {
            string text = GetString(key, null);
            float value;
            return !string.IsNullOrEmpty(text) &&
                   float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                ? value
                : defaultValue;
        }

        public void SetFloat(string key, float value)
        {
            SetString(key, value.ToString("R", CultureInfo.InvariantCulture));
        }

        public bool GetBool(string key, bool defaultValue = false)
        {
            string text = GetString(key, null);
            if (string.IsNullOrEmpty(text)) return defaultValue;
            return text == "1" || string.Equals(text, "true", StringComparison.OrdinalIgnoreCase);
        }

        public void SetBool(string key, bool value)
        {
            SetString(key, value ? "1" : "0");
        }

        /// <summary>删除键；存在并删除返回 true。</summary>
        public bool Delete(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            bool removed = _data.Remove(key);
            if (removed) _dirty = true;
            return removed;
        }

        /// <summary>清空全部键（标记 dirty，需 Save 才落盘）。</summary>
        public void Clear()
        {
            if (_data.Count == 0) return;
            _data.Clear();
            _dirty = true;
        }

        /// <summary>当前全部键（调试 / 测试用）。</summary>
        public string[] Keys()
        {
            var keys = new string[_data.Count];
            _data.Keys.CopyTo(keys, 0);
            return keys;
        }
    }
}
