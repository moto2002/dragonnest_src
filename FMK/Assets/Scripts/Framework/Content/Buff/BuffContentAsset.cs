using System.Collections.Generic;
using UnityEngine;

namespace NewFramework.Content
{
    /// <summary>
    /// Buff 清单内容资产（P0）：bufflist 表导入结果，供校验基座与后续 Buff 编辑器索引使用。
    /// </summary>
    [CreateAssetMenu(menuName = "DN/Content/Buff Manifest", fileName = "BuffManifest")]
    public sealed class BuffContentAsset : ScriptableObject
    {
        public List<BuffManifestEntry> Buffs = new List<BuffManifestEntry>();
    }
}
