using System;

namespace NewFramework.Core
{
    /// <summary>技能在非预期状态（比如冷却中、目标无效）被触发。</summary>
    [Serializable]
    public class XSkillUnexpectedFireException : XException
    {
        public XSkillUnexpectedFireException() : base("skill fired in unexpected state") { }
        public XSkillUnexpectedFireException(string skillName) : base($"skill '{skillName}' fired in unexpected state") { }
    }
}
