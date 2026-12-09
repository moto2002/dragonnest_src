using System.Collections.Generic;

namespace NewFramework.Table.Config
{
    /// <summary>
    /// NPC 静态配置（原版 XUtliPoolLib.XNpcInfo）。
    ///
    /// 注意：原版列头带 "NPC" 前缀（NPCID/NPCName/NPCIcon/NPCPortrait/NPCScene/NPCPosition/NPCRotation），
    /// 与字段名不同，因此用 [Column] 别名映射；其余列头与字段同名。
    /// </summary>
    public sealed class NpcInfoTable : CVSReader<NpcInfoTable.RowData>
    {
        public class RowData
        {
            [Column("NPCID")] public uint ID;
            [Column("NPCName")] public string Name;

            public uint PresentID;

            [Column("NPCIcon")] public string Icon;
            [Column("NPCPortrait")] public string Portrait;
            [Column("NPCScene")] public uint SceneID;
            [Column("NPCPosition")] public float[] Position;
            [Column("NPCRotation")] public float[] Rotation;

            public uint RequiredTaskID;
            public string[] Content;
            public int[] FunctionList;
            public uint Gazing;
            public string[] Voice;
            public string[] ShowUp;
            public bool OnlyHead;
            public int LinkSystem;
            public uint NPCType;
            public uint DisappearTask;
        }

        private Dictionary<uint, RowData> _index;

        /// <summary>按 NPCID 查询（首次调用建立索引）。</summary>
        public RowData GetByID(uint id)
        {
            if (_index == null)
            {
                _index = new Dictionary<uint, RowData>(Table.Count);
                for (int i = 0; i < Table.Count; i++) _index[Table[i].ID] = Table[i];
            }
            return _index.TryGetValue(id, out RowData row) ? row : null;
        }

        /// <summary>重新解析后需要清索引（ReadFile 内部会调用 OnClear，这里同步清空）。</summary>
        protected override void OnClear()
        {
            base.OnClear();
            _index = null;
        }
    }
}
