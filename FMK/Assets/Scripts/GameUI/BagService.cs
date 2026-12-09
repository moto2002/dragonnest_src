using System;
using System.Collections.Generic;
using UnityEngine;
using NewFramework.Core;
using GameLogin;

namespace GameUI
{
    /// <summary>背包中的一类物品（同 itemId 聚合为一格）。</summary>
    public sealed class BagItem
    {
        public int Id;
        public string Name;
        public int Count;
    }

    /// <summary>
    /// 背包数据服务（业务层示例，账号隔离 + PlayerPrefs 持久化）。
    ///
    /// - 同 itemId 聚合堆叠，单格上限 <see cref="MaxStack"/>；
    /// - 容量按“物品种类”计（<see cref="Capacity"/> 格）；
    /// - 登录成功后调用 ResetForAccount() 载入当前账号；退出登录后账号为空即清空内存；
    /// - UI/Lua 只读 <see cref="Items"/>，增删走 Add/Remove 并订阅 OnChanged。
    /// </summary>
    public sealed class BagService : Singleton<BagService>
    {
        public const int Capacity = 20;
        public const int MaxStack = 99;

        private const string PrefPrefix = "dn.bag.";

        /// <summary>是否读写 PlayerPrefs（自动化测试置 false，避免污染真实存档）。</summary>
        public bool Persist = true;

        private readonly List<BagItem> _items = new List<BagItem>();

        public IReadOnlyList<BagItem> Items => _items;
        public int Count => _items.Count;
        public event Action OnChanged;

        /// <summary>按当前账号重建背包（账号为空则清空）。</summary>
        public void ResetForAccount()
        {
            _items.Clear();
            if (Persist && !string.IsNullOrEmpty(PlayerSession.Account)) Load();
        }

        /// <summary>清空内存物品（不删除已落盘的账号数据）。</summary>
        public void Clear()
        {
            if (_items.Count == 0) return;
            _items.Clear();
            OnChanged?.Invoke();
        }

        /// <summary>按 1 基下标取物品（越界返回 null）。</summary>
        public BagItem Get(int index)
        {
            int i = index - 1;
            return i >= 0 && i < _items.Count ? _items[i] : null;
        }

        public BagItem Find(int itemId)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].Id == itemId) return _items[i];
            }
            return null;
        }

        /// <summary>能否再放入 count 个该物品（考虑堆叠余量与空格位）。</summary>
        public bool CanAdd(int itemId, int count)
        {
            if (count <= 0) return false;

            BagItem existing = Find(itemId);
            if (existing != null) return existing.Count < MaxStack;
            return _items.Count < Capacity;
        }

        /// <summary>放入物品。已满/堆叠已满返回 false。</summary>
        public bool Add(int itemId, string name, int count)
        {
            if (count <= 0) return false;

            BagItem existing = Find(itemId);
            if (existing != null)
            {
                int room = MaxStack - existing.Count;
                if (room <= 0) return false;

                existing.Count += Mathf.Min(room, count);
                if (!string.IsNullOrEmpty(name)) existing.Name = name;
            }
            else
            {
                if (_items.Count >= Capacity) return false;
                _items.Add(new BagItem
                {
                    Id = itemId,
                    Name = name ?? ("物品" + itemId),
                    Count = Mathf.Min(count, MaxStack),
                });
            }

            Save();
            OnChanged?.Invoke();
            return true;
        }

        /// <summary>扣除物品；数量不足返回 false，扣到 0 时移除该格。</summary>
        public bool Remove(int itemId, int count)
        {
            if (count <= 0) return false;

            BagItem existing = Find(itemId);
            if (existing == null || existing.Count < count) return false;

            existing.Count -= count;
            if (existing.Count == 0) _items.Remove(existing);

            Save();
            OnChanged?.Invoke();
            return true;
        }

        // ============================================================
        //  持久化：id|count|escapedName ; id|count|escapedName
        // ============================================================

        private static string PrefKey
        {
            get
            {
                string account = PlayerSession.Account;
                return string.IsNullOrEmpty(account) ? null : PrefPrefix + account;
            }
        }

        private void Save()
        {
            if (!Persist) return;
            string key = PrefKey;
            if (key == null) return;

            var parts = new List<string>(_items.Count);
            for (int i = 0; i < _items.Count; i++)
            {
                BagItem item = _items[i];
                parts.Add(item.Id + "|" + item.Count + "|" + Uri.EscapeDataString(item.Name ?? string.Empty));
            }

            PlayerPrefs.SetString(key, string.Join(";", parts.ToArray()));
            PlayerPrefs.Save();
        }

        private void Load()
        {
            string key = PrefKey;
            if (key == null) return;

            string raw = PlayerPrefs.GetString(key, string.Empty);
            if (string.IsNullOrEmpty(raw)) return;

            string[] rows = raw.Split(';');
            for (int i = 0; i < rows.Length; i++)
            {
                if (string.IsNullOrEmpty(rows[i])) continue;

                string[] cols = rows[i].Split('|');
                if (cols.Length < 3) continue;

                int id;
                int count;
                if (!int.TryParse(cols[0], out id) || !int.TryParse(cols[1], out count)) continue;
                if (id <= 0 || count <= 0) continue;

                _items.Add(new BagItem
                {
                    Id = id,
                    Count = count,
                    Name = Uri.UnescapeDataString(cols[2]),
                });
            }
        }
    }
}
