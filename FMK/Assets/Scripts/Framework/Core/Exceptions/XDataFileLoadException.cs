using System;

namespace NewFramework.Core
{
    /// <summary>配置表 CSV / XML / JSON 加载失败。</summary>
    [Serializable]
    public class XDataFileLoadException : XException
    {
        public XDataFileLoadException() : base("data file load failed") { }
        public XDataFileLoadException(string message) : base(message) { }
        public XDataFileLoadException(string path, string inner)
            : base($"data file '{path}' load failed: {inner}") { }
    }
}
