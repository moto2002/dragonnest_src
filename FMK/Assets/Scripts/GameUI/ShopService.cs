using System;
using System.Collections.Generic;
using NewFramework.Core;
using NewFramework.Table.Config;
using GameLogin;

namespace GameUI
{
    /// <summary>商店购买结果。</summary>
    public enum ShopBuyResult
    {
        Success = 0,
        InvalidIndex,
        InsufficientDiamond,
        BagFull,
        Failed,
    }

    /// <summary>一件商店商品。</summary>
    public sealed class ShopItem
    {
        public int Id;
        public string Name;
        public int Price;
        public int Count;
    }

    /// <summary>
    /// 商店数据服务（业务层示例）：
    ///   校验商品 → 校验背包容量 → 校验钻石 → 扣费 → 放入背包；
    ///   放入失败自动退款，保证不会出现“扣钱没到货”。
    ///
    /// 货币读写通过 <see cref="DiamondSource"/> / <see cref="SpendDiamond"/> / <see cref="RefundDiamond"/>
    /// 三个委托完成，默认落到 LoginService + PlayerSession；将来改服务器校验时只替换委托。
    /// </summary>
    public sealed class ShopService : Singleton<ShopService>
    {
        public Func<int> DiamondSource;
        public Func<int, bool> SpendDiamond;
        public Func<int, bool> RefundDiamond;

        private readonly List<ShopItem> _items = new List<ShopItem>();

        public IReadOnlyList<ShopItem> Items => _items;

        public ShopService()
        {
            DiamondSource = () => LoginService.singleton.Player.Diamond;
            SpendDiamond = amount => TryChangeDiamond(-amount);
            RefundDiamond = amount => TryChangeDiamond(amount);
            ResetCatalog();
        }

        /// <summary>恢复内置演示商品目录（测试/无表环境使用）。</summary>
        public void ResetCatalog()
        {
            _items.Clear();
            _items.Add(new ShopItem { Id = 1001, Name = "生命药水", Price = 50, Count = 1 });
            _items.Add(new ShopItem { Id = 1002, Name = "强化石", Price = 120, Count = 1 });
            _items.Add(new ShopItem { Id = 1003, Name = "幸运券", Price = 300, Count = 1 });
        }

        /// <summary>
        /// 用 ShopTable 行重建商品目录（P9-6.2 表驱动）。
        /// 空表/全行无效时返回 false 并保留当前目录。
        /// 价格取 Price 首组 (currencyId, value) 的 value；数量取 Benefit.V1（&lt;=0 按 1）；
        /// 名称用 ItemId 生成占位（原版名称在 StringTable，本阶段不引入）。
        /// </summary>
        public bool LoadTable(IList<ShopTable.RowData> rows)
        {
            if (rows == null || rows.Count == 0) return false;

            var loaded = new List<ShopItem>();
            for (int i = 0; i < rows.Count; i++)
            {
                ShopTable.RowData row = rows[i];
                if (row == null) continue;

                int itemId = (int)row.ItemId;
                if (itemId <= 0) continue;

                int price = row.Price.Count > 0 ? (int)row.Price[0, 1] : 0;
                int count = row.Benefit.V1 > 0 ? (int)row.Benefit.V1 : 1;

                loaded.Add(new ShopItem
                {
                    Id = itemId,
                    Name = "物品" + itemId,
                    Price = price,
                    Count = count,
                });
            }

            if (loaded.Count == 0) return false;

            _items.Clear();
            _items.AddRange(loaded);
            return true;
        }

        /// <summary>按 1 基下标取商品（越界返回 null）。</summary>
        public ShopItem Get(int index)
        {
            int i = index - 1;
            return i >= 0 && i < _items.Count ? _items[i] : null;
        }

        /// <summary>购买（详情版）：返回结果码 + 中文提示。</summary>
        public ShopBuyResult Buy(int index, out string message)
        {
            ShopItem item = Get(index);
            if (item == null)
            {
                message = "商品不存在";
                return ShopBuyResult.InvalidIndex;
            }

            if (!BagService.singleton.CanAdd(item.Id, item.Count))
            {
                message = "背包已满，无法购买";
                return ShopBuyResult.BagFull;
            }

            int diamond = DiamondSource != null ? DiamondSource() : 0;
            if (diamond < item.Price)
            {
                message = "钻石不足（需要 " + item.Price + "）";
                return ShopBuyResult.InsufficientDiamond;
            }

            if (SpendDiamond == null || !SpendDiamond(item.Price))
            {
                message = "扣费失败";
                return ShopBuyResult.Failed;
            }

            if (!BagService.singleton.Add(item.Id, item.Name, item.Count))
            {
                RefundDiamond?.Invoke(item.Price);
                message = "放入背包失败，已退款";
                return ShopBuyResult.Failed;
            }

            AchievementService.singleton.ReportProgress(AchievementEvents.ShopBuy, 1);

            message = "购买成功: " + item.Name + " x" + item.Count + "，消耗 " + item.Price + " 钻";
            return ShopBuyResult.Success;
        }

        /// <summary>购买（Lua/UI 便捷版）：只返回提示文案。</summary>
        public string Buy(int index)
        {
            Buy(index, out string message);
            return message;
        }

        private static bool TryChangeDiamond(int delta)
        {
            LoginService login = LoginService.singleton;
            int before = login.Player.Diamond;
            login.AddDiamond(delta);
            return login.Player.Diamond == before + delta;
        }
    }
}
