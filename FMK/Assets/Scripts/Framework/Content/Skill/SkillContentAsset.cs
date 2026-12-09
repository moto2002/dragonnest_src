using System.Collections.Generic;
using UnityEngine;

namespace NewFramework.Content
{
    /// <summary>
    /// 技能清单内容资产（P0）：skillpackage 导入结果，供校验基座与后续技能编辑器索引使用。
    /// </summary>
    [CreateAssetMenu(menuName = "DN/Content/Skill Manifest", fileName = "SkillManifest")]
    public sealed class SkillContentAsset : ScriptableObject
    {
        public List<SkillManifestEntry> Skills = new List<SkillManifestEntry>();
    }
}
