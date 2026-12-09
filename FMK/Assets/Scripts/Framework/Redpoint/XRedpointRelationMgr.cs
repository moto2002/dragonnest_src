using System.Collections.Generic;

namespace NewFramework.Redpoint
{
    /// <summary>
    /// 红点父子关系（原版 XRedpointRelationMgr）。
    ///
    /// 数据结构沿用原版的「稀疏 int 数组 + 0 结尾」：
    ///   每个系统最多 BASE_ARRAY_LENGTH 个子/父节点，满了翻倍扩容；
    ///   删除时把末尾非 0 元素搬过来，避免 List 的额外对象与遍历开销。
    ///   关系数量通常很少（幂等 UI 层级），这套结构对 GC 更友好。
    /// </summary>
    public abstract class XRedpointRelationMgr : XRedpointDirtyMgr, IRedpointRelationMgr
    {
        public const int BASE_ARRAY_LENGTH = 4;

        /// <summary>系统 id = 0 视为空节点（与原版一致）。</summary>
        public const int NULL_ID = 0;

        /// <summary>child → 它的所有 parent。</summary>
        protected readonly Dictionary<int, int[]> mChildParentRelationDic = new Dictionary<int, int[]>();

        /// <summary>parent → 它的所有 child。</summary>
        protected readonly Dictionary<int, int[]> mParentChildRelationDic = new Dictionary<int, int[]>();

        // ============================================================
        //  增删关系
        // ============================================================

        public void AddRelation(int child, int parent, bool bImmUpdateUI = false)
        {
            if (child == NULL_ID || parent == NULL_ID) return;

            AddToMap(mChildParentRelationDic, child, parent);
            AddToMap(mParentChildRelationDic, parent, child);

            // 新 child 可能让 parent 变亮
            RecalculateRedPointSelfState(parent, bImmUpdateUI);
        }

        public void AddRelations(int child, int[] parents, bool bImmUpdateUI = false)
        {
            if (child == NULL_ID || parents == null || parents.Length == 0) return;

            for (int i = 0; i < parents.Length; i++)
            {
                int parent = parents[i];
                if (parent == NULL_ID) continue;
                AddToMap(mChildParentRelationDic, child, parent);
                AddToMap(mParentChildRelationDic, parent, child);
                RecalculateRedPointSelfState(parent, bImmUpdateUI);
            }
        }

        public void RemoveRelation(int child, int parent, bool bImmUpdateUI = false)
        {
            if (child == NULL_ID || parent == NULL_ID) return;

            RemoveFromMap(mChildParentRelationDic, child, parent);
            RemoveFromMap(mParentChildRelationDic, parent, child);

            // child 被移除后 parent 可能变暗
            RecalculateRedPointSelfState(parent, bImmUpdateUI);
        }

        public void RemoveRelations(int child, int[] parents, bool bImmUpdateUI = false)
        {
            if (child == NULL_ID || parents == null || parents.Length == 0) return;

            for (int i = 0; i < parents.Length; i++)
            {
                int parent = parents[i];
                if (parent == NULL_ID) continue;
                RemoveFromMap(mChildParentRelationDic, child, parent);
                RemoveFromMap(mParentChildRelationDic, parent, child);
                RecalculateRedPointSelfState(parent, bImmUpdateUI);
            }
        }

        public void RemoveAllRelations(int child, bool bImmUpdateUI = false)
        {
            if (child == NULL_ID) return;
            if (!mChildParentRelationDic.TryGetValue(child, out int[] parents)) return;

            // 先快照 parents，再逐个删（数组会被就地修改）
            for (int i = 0; i < parents.Length; i++)
            {
                int parent = parents[i];
                if (parent == NULL_ID) continue;

                RemoveFromMap(mParentChildRelationDic, parent, child);
                RecalculateRedPointSelfState(parent, bImmUpdateUI);
            }
            mChildParentRelationDic.Remove(child);
        }

        public void ClearAllRelations(bool bImmUpdateUI = false)
        {
            foreach (int parent in mParentChildRelationDic.Keys)
            {
                mDirtySysList.Add(parent);
                mSysRedpointStateDic[parent] = false;
            }

            mChildParentRelationDic.Clear();
            mParentChildRelationDic.Clear();

            if (bImmUpdateUI) RefreshAllSysRedpoints();
        }

        // ============================================================
        //  稀疏数组工具
        // ============================================================

        private static void AddToMap(Dictionary<int, int[]> map, int key, int value)
        {
            if (map.TryGetValue(key, out int[] array))
            {
                if (InsertValue(ref array, value)) map[key] = array;
            }
            else
            {
                array = new int[BASE_ARRAY_LENGTH];
                array[0] = value;
                map[key] = array;
            }
        }

        private static void RemoveFromMap(Dictionary<int, int[]> map, int key, int value)
        {
            if (!map.TryGetValue(key, out int[] array)) return;

            DeleteValue(array, value);
            if (array[0] == NULL_ID) map.Remove(key);
        }

        /// <summary>写入 value；返回 true 表示数组已扩容，调用方需要回写字典。</summary>
        private static bool InsertValue(ref int[] array, int value)
        {
            for (int i = 0; i < array.Length; i++)
            {
                if (array[i] == NULL_ID || array[i] == value)
                {
                    array[i] = value;
                    return false;
                }
            }

            var expanded = new int[array.Length << 1];
            array.CopyTo(expanded, 0);
            expanded[array.Length] = value;
            array = expanded;
            return true;
        }

        /// <summary>删除 value：末尾非 0 元素递补，保持前段连续。</summary>
        private static void DeleteValue(int[] array, int value)
        {
            for (int i = 0; i < array.Length; i++)
            {
                if (array[i] != value) continue;

                int last = NULL_ID;
                for (int j = array.Length - 1; j > i; j--)
                {
                    if (array[j] != NULL_ID)
                    {
                        last = array[j];
                        array[j] = NULL_ID;
                        break;
                    }
                }
                array[i] = last;
                return;
            }
        }
    }
}
