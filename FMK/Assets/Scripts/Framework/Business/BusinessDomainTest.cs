using System.Collections.Generic;
using NewFramework.Core;
using NewFramework.Table.Config;
using NewFramework.UI;
using UnityEngine;

namespace NewFramework.Business
{
    /// <summary>
    /// P9-6.1 自测：17 个业务域各构造 1 张表 → 装载为条目视图 → 运行时 UI 渲染。
    ///
    /// 由 Unity MCP execute_code 调用：NewFramework.Business.BusinessDomainTest.RunAll()
    /// </summary>
    public static class BusinessDomainTest
    {
        public static string RunAll()
        {
            int pass = 0;
            int fail = 0;
            var failures = new List<string>();

            void Check(bool ok, string name)
            {
                if (ok)
                {
                    pass++;
                    return;
                }
                fail++;
                failures.Add(name);
            }

            // ---------- 目录口径 ----------
            Check(BusinessDomainCatalog.All.Count == 17, "目录域数量=17");

            int sum = 0;
            for (int i = 0; i < BusinessDomainCatalog.All.Count; i++)
                sum += BusinessDomainCatalog.All[i].SourceClassCount;

            Check(sum == BusinessDomainCatalog.BusinessSourceClasses, "业务域类数=145");
            Check(sum + BusinessDomainCatalog.InfrastructureSourceClasses ==
                  BusinessDomainCatalog.TotalSourceClasses, "总类数=275");

            // ---------- 17 域：表 → 对象 ----------
            BusinessDomainRegistry registry = BusinessDomainRegistry.CreateDefault();
            Check(registry.Count == 17, "注册表=17");

            registry.Get<IGuildService>(BusinessDomain.Guild).Load(BuildGuild());
            registry.Get<IAuctionService>(BusinessDomain.Auction).Load(BuildAuction());
            registry.Get<IChatService>(BusinessDomain.Chat).Load(BuildChat());
            registry.Get<IActivityService>(BusinessDomain.Activity).Load(BuildActivity());
            registry.Get<ITaskDomainService>(BusinessDomain.Task).Load(BuildTask());
            registry.Get<IPetService>(BusinessDomain.Pet).Load(BuildPet());
            registry.Get<IFashionService>(BusinessDomain.Fashion).Load(BuildFashion());
            registry.Get<ICardService>(BusinessDomain.Cards).Load(BuildCard());
            registry.Get<ICookingService>(BusinessDomain.Cooking).Load(BuildDemo(1, "香煎鱼排", "恢复生命"));
            registry.Get<IFishingService>(BusinessDomain.Fishing).Load(BuildDemo(1, "银鳞鱼", "常见鱼种"));
            registry.Get<IGardenService>(BusinessDomain.Garden).Load(BuildGarden());
            registry.Get<IDropService>(BusinessDomain.Drop).Load(BuildDrop());
            registry.Get<IRankService>(BusinessDomain.Rank).Load(BuildRank());
            registry.Get<ITeamService>(BusinessDomain.Team).Load(BuildTeam());
            registry.Get<IEconomyService>(BusinessDomain.Economy).Load(BuildEconomy());
            registry.Get<ISocialService>(BusinessDomain.Social).Load(BuildSocial());
            registry.Get<IPlayerService>(BusinessDomain.Player).Load(BuildPlayer());

            Check(HasEntry(registry.Get(BusinessDomain.Guild)), "Guild 表→对象");
            Check(HasEntry(registry.Get(BusinessDomain.Auction)), "Auction 表→对象");
            Check(HasEntry(registry.Get(BusinessDomain.Chat)), "Chat 表→对象");
            Check(HasEntry(registry.Get(BusinessDomain.Activity)), "Activity 表→对象");
            Check(HasEntry(registry.Get(BusinessDomain.Task)), "Task 表→对象");
            Check(HasEntry(registry.Get(BusinessDomain.Pet)), "Pet 表→对象");
            Check(HasEntry(registry.Get(BusinessDomain.Fashion)), "Fashion 表→对象");
            Check(HasEntry(registry.Get(BusinessDomain.Cards)), "Cards 表→对象");
            Check(HasEntry(registry.Get(BusinessDomain.Cooking)), "Cooking 表→对象");
            Check(HasEntry(registry.Get(BusinessDomain.Fishing)), "Fishing 表→对象");
            Check(HasEntry(registry.Get(BusinessDomain.Garden)), "Garden 表→对象");
            Check(HasEntry(registry.Get(BusinessDomain.Drop)), "Drop 表→对象");
            Check(HasEntry(registry.Get(BusinessDomain.Rank)), "Rank 表→对象");
            Check(HasEntry(registry.Get(BusinessDomain.Team)), "Team 表→对象");
            Check(HasEntry(registry.Get(BusinessDomain.Economy)), "Economy 表→对象");
            Check(HasEntry(registry.Get(BusinessDomain.Social)), "Social 表→对象");
            Check(HasEntry(registry.Get(BusinessDomain.Player)), "Player 表→对象");

            Check(registry.TotalEntries == 17, "注册表条目=17");

            // ---------- 对象 → UI ----------
            Transform layer = UIMgr.singleton.GetLayer(UILayer.Window);
            BusinessDomainMapView view = layer != null ? BusinessDomainMapView.Build(registry, layer) : null;

            Check(view != null, "视图创建");
            Check(view != null && view.DomainRowCount == 17, "视图域行=17");
            Check(view != null && view.EntryRowCount == 17, "视图条目=17");

            if (view != null)
            {
                view.Close();
                Check(view.IsClosed, "视图销毁");
            }

            string summary = (fail == 0 ? "PASS " : "FAIL ") + pass + "/" + (pass + fail);
            XDebug.singleton.AddLog("[P9-6.1] 业务域分级测试 ", summary);

            for (int i = 0; i < failures.Count; i++)
                XDebug.singleton.AddWarningLog("[P9-6.1] FAIL: ", failures[i]);

            return "[P9-6.1] 业务域分级测试 " + summary;
        }

        private static bool HasEntry(IBusinessDomainService service)
        {
            return service != null
                   && service.Count == 1
                   && service.Entries[0].Id >= 0
                   && !string.IsNullOrEmpty(service.Entries[0].Title);
        }

        // ============================================================
        //  构造各域 1 行表（与真实 CSV 走同一个 CVSReader<TRow> 容器）
        // ============================================================

        private static GuildBuffTable BuildGuild()
        {
            var table = new GuildBuffTable();
            table.Table.Add(new GuildBuffTable.RowData { id = 1, name = "公会攻击强化", type = 1 });
            return table;
        }

        private static AuctionDiscountTable BuildAuction()
        {
            var table = new AuctionDiscountTable();
            table.Table.Add(new AuctionDiscountTable.RowData { Type = 1, Group = 2, Discount = 0.9f });
            return table;
        }

        private static ChatTable BuildChat()
        {
            var table = new ChatTable();
            table.Table.Add(new ChatTable.RowData { id = 1, name = "世界", cd = 1 });
            return table;
        }

        private static ActivityTable BuildActivity()
        {
            var table = new ActivityTable();
            table.Table.Add(new ActivityTable.RowData
            {
                id = 1,
                name = "每日登录",
                description = "登录领取奖励",
                icon = "icon_activity",
            });
            return table;
        }

        private static RandomTaskTable BuildTask()
        {
            var table = new RandomTaskTable();
            table.Table.Add(new RandomTaskTable.RowData
            {
                TaskID = 1,
                TaskTitle = "击败史莱姆",
                TaskDescription = "击杀 5 只史莱姆",
            });
            return table;
        }

        private static PetInfoTable BuildPet()
        {
            var table = new PetInfoTable();
            table.Table.Add(new PetInfoTable.RowData { id = 1, name = "小精灵", quality = 3, icon = "icon_pet" });
            return table;
        }

        private static FashionSuitTable BuildFashion()
        {
            var table = new FashionSuitTable();
            table.Table.Add(new FashionSuitTable.RowData { SuitID = 1, SuitName = "春日套装", SuitQuality = 2 });
            return table;
        }

        private static CardStoreTable BuildCard()
        {
            var table = new CardStoreTable();
            table.Table.Add(new CardStoreTable.RowData { store = 1, probability = 50, words = "卡牌商店" });
            return table;
        }

        private static BusinessDemoTable BuildDemo(int id, string name, string desc)
        {
            var table = new BusinessDemoTable();
            table.Table.Add(new BusinessDemoTable.RowData { id = id, name = name, desc = desc });
            return table;
        }

        private static FlowerTable BuildGarden()
        {
            var table = new FlowerTable();
            table.Table.Add(new FlowerTable.RowData { count = 5 });
            return table;
        }

        private static SystemRewardTable BuildDrop()
        {
            var table = new SystemRewardTable();
            table.Table.Add(new SystemRewardTable.RowData { Type = 1, Name = "通关奖励", SubType = 1, Remark = "金币" });
            return table;
        }

        private static TeamTowerRewardTable BuildRank()
        {
            var table = new TeamTowerRewardTable();
            table.Table.Add(new TeamTowerRewardTable.RowData { TowerHardLevel = 1, TowerFloor = 10, Name = "试炼塔排行" });
            return table;
        }

        private static ExpeditionTable BuildTeam()
        {
            var table = new ExpeditionTable();
            table.Table.Add(new ExpeditionTable.RowData
            {
                DNExpeditionID = 1,
                DNExpeditionName = "远征队",
                PlayerNumber = 4,
            });
            return table;
        }

        private static PayListTable BuildEconomy()
        {
            var table = new PayListTable();
            table.Table.Add(new PayListTable.RowData
            {
                ParamID = "pay_1",
                Price = 6,
                Diamond = 60,
                Name = "首充礼包",
                Icon = "icon_pay",
            });
            return table;
        }

        private static FriendTable BuildSocial()
        {
            var table = new FriendTable();
            table.Table.Add(new FriendTable.RowData { level = 1, name = "好友A", degree = 10, icon = "icon_friend" });
            return table;
        }

        private static PkProfessionTable BuildPlayer()
        {
            var table = new PkProfessionTable();
            table.Table.Add(new PkProfessionTable.RowData { Profession = 1, Name = "战士", Level = 1 });
            return table;
        }
    }
}
