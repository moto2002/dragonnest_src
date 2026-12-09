using System.IO;
using UnityEngine;

namespace NewFramework.Core
{
    /// <summary>
    /// 本地存档服务（单例，默认落盘 persistentDataPath/user_save.json）。
    ///
    /// 业务通过 <see cref="XUserSettings"/> 或本服务读写键值；
    /// 内存写入只置 dirty，真正落盘由 <see cref="Save"/> 触发，
    /// 并在 <see cref="FlushIfDirty"/>（暂停 / 退出 / GameShell.Dispose）统一冲刷。
    /// </summary>
    public sealed class XSaveService : Singleton<XSaveService>
    {
        /// <summary>默认存档文件名。</summary>
        public const string DefaultFileName = "user_save.json";

        private XSaveStore _store;

        /// <summary>内部存储单元（可读写 typed 键值）。</summary>
        public XSaveStore Store
        {
            get
            {
                EnsureInit();
                return _store;
            }
        }

        /// <summary>实际落盘路径。</summary>
        public string FilePath { get { return Store.FilePath; } }

        /// <summary>是否有未落盘修改。</summary>
        public bool Dirty { get { return Store.Dirty; } }

        /// <summary>键值条目数。</summary>
        public int Count { get { return Store.Count; } }

        /// <summary>
        /// 绑定存档文件名（相对 persistentDataPath）或绝对路径，并读入。
        /// 重复调用会重新绑定（测试/多账号场景可用）。
        /// </summary>
        public void Init(string fileName = DefaultFileName)
        {
            string path = string.IsNullOrEmpty(fileName)
                ? Path.Combine(Application.persistentDataPath, DefaultFileName)
                : (Path.IsPathRooted(fileName) ? fileName : Path.Combine(Application.persistentDataPath, fileName));

            _store = new XSaveStore();
            _store.Init(path);
        }

        private void EnsureInit()
        {
            if (_store == null) Init();
        }

        /// <summary>把内存数据落盘。</summary>
        public bool Save()
        {
            return Store.Save();
        }

        /// <summary>有修改才落盘；无修改直接返回 true。</summary>
        public bool FlushIfDirty()
        {
            EnsureInit();
            return !_store.Dirty || _store.Save();
        }

        /// <summary>从磁盘重新读入。</summary>
        public bool Reload()
        {
            return Store.Load();
        }
    }
}
