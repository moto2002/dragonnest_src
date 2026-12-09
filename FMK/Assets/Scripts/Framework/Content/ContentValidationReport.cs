using System.Collections.Generic;
using NewFramework.Combat;

namespace NewFramework.Content
{
    /// <summary>
    /// 内容校验报告：收集错误与警告，供编辑器窗口与单测断言。
    /// 错误会阻断导入/保存；警告仅提示（如缺少行为树绑定）。
    /// </summary>
    public sealed class ContentValidationReport
    {
        public readonly List<string> Errors = new List<string>();
        public readonly List<string> Warnings = new List<string>();

        public bool HasErrors { get { return Errors.Count > 0; } }

        public void Error(string message)
        {
            if (!string.IsNullOrEmpty(message)) Errors.Add(message);
        }

        public void Warn(string message)
        {
            if (!string.IsNullOrEmpty(message)) Warnings.Add(message);
        }

        public override string ToString()
        {
            return "[Content] errors=" + Errors.Count + " warnings=" + Warnings.Count
                   + (Errors.Count > 0 ? "\n  ERR: " + string.Join("\n  ERR: ", Errors.ToArray()) : string.Empty)
                   + (Warnings.Count > 0 ? "\n  WARN: " + string.Join("\n  WARN: ", Warnings.ToArray()) : string.Empty);
        }
    }
}
