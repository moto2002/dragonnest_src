using System.Collections.Generic;
using UnityEngine;

namespace NewFramework.Content
{
    /// <summary>
    /// 敌人家族内容资产（P0）：把原本硬编码在 C# 里的家族表快照为可编辑资产。
    /// 策划可在 Inspector 直接编辑；运行时/编辑器通过 ContentCatalog 消费。
    /// </summary>
    [CreateAssetMenu(menuName = "DN/Content/Enemy Families", fileName = "EnemyFamilies")]
    public sealed class EnemyFamilyContentAsset : ScriptableObject
    {
        /// <summary>按副本编成槽位顺序排列的家族定义。</summary>
        public List<XEnemyFamilyDef> Families = new List<XEnemyFamilyDef>();
    }
}
