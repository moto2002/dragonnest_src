using System;
using System.Collections.Generic;
using UnityEngine;
using NewFramework.AssetBundle;
using NewFramework.Audio;
using NewFramework.Core;
using NewFramework.Pool;
using NewFramework.Table.Config;

namespace NewFramework.Npc
{
    /// <summary>
    /// NPC 服务（原版 NPC 管理器 + XNpcInfo 数据驱动的框架化实现）：
    ///   1. 加载 NpcInfoTable，按 NPCID 查询；
    ///   2. 场景内生成 / 回收 NPC 实体（模板按 npcId 注册，用 GameObjectPool 复用）；
    ///   3. 交互：播放在表里配置的语音，并把 NPC 行数据抛给业务（Content/FunctionList 由 UI 层消费）。
    ///
    /// 表字段语义（原版 XNpcInfo）：
    ///   Position/Rotation 场景坐标；RequiredTaskID/DisappearTask 任务条件；
    ///   Content 对话文本；Voice 语音；FunctionList 功能按钮；OnlyHead/LinkSystem 表现开关。
    /// </summary>
    public sealed class NpcService : Singleton<NpcService>
    {
        private readonly Dictionary<uint, NpcInfoTable.RowData> _rows = new Dictionary<uint, NpcInfoTable.RowData>();
        private readonly Dictionary<uint, GameObject> _templates = new Dictionary<uint, GameObject>();
        private readonly Dictionary<uint, GameObjectPool> _pools = new Dictionary<uint, GameObjectPool>();
        private readonly Dictionary<uint, GameObject> _spawned = new Dictionary<uint, GameObject>();

        /// <summary>玩家与 NPC 交互（UI 层据此打开对话/功能面板）。</summary>
        public event Action<NpcInfoTable.RowData> OnNpcInteract;
        public event Action<NpcInfoTable.RowData> OnNpcSpawned;
        public event Action<uint> OnNpcDespawned;

        public int NpcCount => _rows.Count;
        public int SpawnedCount => _spawned.Count;

        // ============================================================
        //  数据
        // ============================================================

        public bool Load(NpcInfoTable table)
        {
            _rows.Clear();
            if (table?.Table == null) return false;

            for (int i = 0; i < table.Table.Count; i++)
            {
                NpcInfoTable.RowData row = table.Table[i];
                if (row != null) _rows[row.ID] = row;
            }
            return _rows.Count > 0;
        }

        public void SetRow(NpcInfoTable.RowData row)
        {
            if (row != null) _rows[row.ID] = row;
        }

        public NpcInfoTable.RowData Get(uint npcId)
        {
            return _rows.TryGetValue(npcId, out NpcInfoTable.RowData row) ? row : null;
        }

        public string GetDialog(uint npcId, int index)
        {
            NpcInfoTable.RowData row = Get(npcId);
            if (row?.Content == null || index < 0 || index >= row.Content.Length) return null;
            return row.Content[index];
        }

        // ============================================================
        //  场景实体
        // ============================================================

        /// <summary>注册 NPC 模板（通常按 PresentID 由资源层注入）。</summary>
        public void RegisterTemplate(uint npcId, GameObject prefab)
        {
            if (prefab == null) return;

            if (_pools.TryGetValue(npcId, out GameObjectPool old))
            {
                old.Dispose();
                _pools.Remove(npcId);
            }
            _templates[npcId] = prefab;
        }

        /// <summary>在表配置位置生成 NPC。已生成则直接返回旧实例。</summary>
        public GameObject Spawn(uint npcId, Transform parent = null)
        {
            if (_spawned.TryGetValue(npcId, out GameObject existing) && existing != null) return existing;

            NpcInfoTable.RowData row = Get(npcId);
            if (row == null)
            {
                XDebug.singleton.AddWarningLog("[NpcService] 表中不存在 NPC: ", npcId.ToString());
                return null;
            }

            if (!_templates.TryGetValue(npcId, out GameObject prefab) || prefab == null)
            {
                prefab = XResourceLoaderMgr.GetData<GameObject>(row.Name);
                if (prefab == null)
                {
                    XDebug.singleton.AddWarningLog("[NpcService] 未注册 NPC 模板: ", npcId.ToString(), " ", row.Name);
                    return null;
                }
                _templates[npcId] = prefab;
            }

            if (!_pools.TryGetValue(npcId, out GameObjectPool pool))
            {
                pool = new GameObjectPool(prefab, null, 0, autoExpand: true);
                _pools[npcId] = pool;
            }

            GameObject go = pool.Get(parent);
            if (go == null) return null;

            go.transform.position = ToVector3(row.Position, Vector3.zero);
            go.transform.rotation = Quaternion.Euler(ToVector3(row.Rotation, Vector3.zero));

            _spawned[npcId] = go;
            OnNpcSpawned?.Invoke(row);
            return go;
        }

        public void Despawn(uint npcId)
        {
            if (!_spawned.TryGetValue(npcId, out GameObject go)) return;

            _spawned.Remove(npcId);
            if (_pools.TryGetValue(npcId, out GameObjectPool pool)) pool.Release(go);
            else if (go != null) UnityEngine.Object.Destroy(go);

            OnNpcDespawned?.Invoke(npcId);
        }

        public void DespawnAll()
        {
            var ids = new List<uint>(_spawned.Keys);
            for (int i = 0; i < ids.Count; i++) Despawn(ids[i]);
            _spawned.Clear();
        }

        public bool IsSpawned(uint npcId)
            => _spawned.TryGetValue(npcId, out GameObject go) && go != null;

        // ============================================================
        //  交互
        // ============================================================

        /// <summary>与 NPC 交互：播放配置语音（若有），并通知业务层。</summary>
        public void Interact(uint npcId)
        {
            NpcInfoTable.RowData row = Get(npcId);
            if (row == null) return;

            if (row.Voice != null && row.Voice.Length > 0 && !string.IsNullOrEmpty(row.Voice[0]))
                AudioService.singleton.PlayOneShot2D(row.Voice[0]);

            OnNpcInteract?.Invoke(row);
        }

        // ============================================================
        //  清理
        // ============================================================

        public void Shutdown()
        {
            DespawnAll();

            foreach (var kv in _pools) kv.Value.Dispose();
            _pools.Clear();
            _templates.Clear();
            _rows.Clear();
        }

        private static Vector3 ToVector3(float[] values, Vector3 fallback)
        {
            if (values == null || values.Length < 3) return fallback;
            return new Vector3(values[0], values[1], values[2]);
        }
    }
}
