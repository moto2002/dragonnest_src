using System.Collections.Generic;
using NewFramework.Table.Config;

namespace NewFramework.Business
{
    /// <summary>
    /// 业务域空实现基类（P9-6.1）：只保存“表行 → 条目视图”的结果，
    /// 不做校验、不发起网络、不落盘。
    /// </summary>
    public abstract class BusinessDomainServiceBase : IBusinessDomainService
    {
        protected readonly List<BusinessEntryView> EntryList = new List<BusinessEntryView>();

        public abstract BusinessDomain Domain { get; }

        public int Count => EntryList.Count;

        public IReadOnlyList<BusinessEntryView> Entries => EntryList;

        public void Clear() => EntryList.Clear();

        protected void Add(int id, string title, string subtitle = null, string iconKey = null)
        {
            EntryList.Add(BusinessEntryView.Create(id, title, subtitle, iconKey));
        }
    }

    // ============================================================
    //  17 个业务域空实现
    // ============================================================

    public sealed class GuildServiceStub : BusinessDomainServiceBase, IGuildService
    {
        public override BusinessDomain Domain => BusinessDomain.Guild;

        public void Load(GuildBuffTable table)
        {
            Clear();
            if (table == null) return;
            for (int i = 0; i < table.Table.Count; i++)
            {
                GuildBuffTable.RowData row = table.Table[i];
                Add((int)row.id, row.name, "公会 Buff · 类型 " + row.type);
            }
        }
    }

    public sealed class AuctionServiceStub : BusinessDomainServiceBase, IAuctionService
    {
        public override BusinessDomain Domain => BusinessDomain.Auction;

        public void Load(AuctionDiscountTable table)
        {
            Clear();
            if (table == null) return;
            for (int i = 0; i < table.Table.Count; i++)
            {
                AuctionDiscountTable.RowData row = table.Table[i];
                Add((int)row.Type, "拍卖分类 " + row.Type,
                    "组 " + row.Group + " · 折扣 " + row.Discount.ToString("0.##"));
            }
        }
    }

    public sealed class ChatServiceStub : BusinessDomainServiceBase, IChatService
    {
        public override BusinessDomain Domain => BusinessDomain.Chat;

        public void Load(ChatTable table)
        {
            Clear();
            if (table == null) return;
            for (int i = 0; i < table.Table.Count; i++)
            {
                ChatTable.RowData row = table.Table[i];
                string title = string.IsNullOrEmpty(row.name) ? "频道 " + row.id : row.name;
                Add((int)row.id, title, "CD " + row.cd + "s", row.miniSpr);
            }
        }
    }

    public sealed class ActivityServiceStub : BusinessDomainServiceBase, IActivityService
    {
        public override BusinessDomain Domain => BusinessDomain.Activity;

        public void Load(ActivityTable table)
        {
            Clear();
            if (table == null) return;
            for (int i = 0; i < table.Table.Count; i++)
            {
                ActivityTable.RowData row = table.Table[i];
                Add((int)row.id, row.name, row.description, row.icon);
            }
        }
    }

    public sealed class TaskDomainServiceStub : BusinessDomainServiceBase, ITaskDomainService
    {
        public override BusinessDomain Domain => BusinessDomain.Task;

        public void Load(RandomTaskTable table)
        {
            Clear();
            if (table == null) return;
            for (int i = 0; i < table.Table.Count; i++)
            {
                RandomTaskTable.RowData row = table.Table[i];
                Add(row.TaskID, row.TaskTitle, row.TaskDescription);
            }
        }
    }

    public sealed class PetServiceStub : BusinessDomainServiceBase, IPetService
    {
        public override BusinessDomain Domain => BusinessDomain.Pet;

        public void Load(PetInfoTable table)
        {
            Clear();
            if (table == null) return;
            for (int i = 0; i < table.Table.Count; i++)
            {
                PetInfoTable.RowData row = table.Table[i];
                Add((int)row.id, row.name, "品质 " + row.quality, row.icon);
            }
        }
    }

    public sealed class FashionServiceStub : BusinessDomainServiceBase, IFashionService
    {
        public override BusinessDomain Domain => BusinessDomain.Fashion;

        public void Load(FashionSuitTable table)
        {
            Clear();
            if (table == null) return;
            for (int i = 0; i < table.Table.Count; i++)
            {
                FashionSuitTable.RowData row = table.Table[i];
                Add(row.SuitID, row.SuitName, "品质 " + row.SuitQuality);
            }
        }
    }

    public sealed class CardServiceStub : BusinessDomainServiceBase, ICardService
    {
        public override BusinessDomain Domain => BusinessDomain.Cards;

        public void Load(CardStoreTable table)
        {
            Clear();
            if (table == null) return;
            for (int i = 0; i < table.Table.Count; i++)
            {
                CardStoreTable.RowData row = table.Table[i];
                Add((int)row.store, row.words, "概率 " + row.probability);
            }
        }
    }

    public sealed class CookingServiceStub : BusinessDomainServiceBase, ICookingService
    {
        public override BusinessDomain Domain => BusinessDomain.Cooking;

        public void Load(BusinessDemoTable table)
        {
            Clear();
            if (table == null) return;
            for (int i = 0; i < table.Table.Count; i++)
            {
                BusinessDemoTable.RowData row = table.Table[i];
                Add(row.id, row.name, row.desc);
            }
        }
    }

    public sealed class FishingServiceStub : BusinessDomainServiceBase, IFishingService
    {
        public override BusinessDomain Domain => BusinessDomain.Fishing;

        public void Load(BusinessDemoTable table)
        {
            Clear();
            if (table == null) return;
            for (int i = 0; i < table.Table.Count; i++)
            {
                BusinessDemoTable.RowData row = table.Table[i];
                Add(row.id, row.name, row.desc);
            }
        }
    }

    public sealed class GardenServiceStub : BusinessDomainServiceBase, IGardenService
    {
        public override BusinessDomain Domain => BusinessDomain.Garden;

        public void Load(FlowerTable table)
        {
            Clear();
            if (table == null) return;
            for (int i = 0; i < table.Table.Count; i++)
            {
                FlowerTable.RowData row = table.Table[i];
                Add(i + 1, "花园产物 ×" + row.count, "FlowerTable");
            }
        }
    }

    public sealed class DropServiceStub : BusinessDomainServiceBase, IDropService
    {
        public override BusinessDomain Domain => BusinessDomain.Drop;

        public void Load(SystemRewardTable table)
        {
            Clear();
            if (table == null) return;
            for (int i = 0; i < table.Table.Count; i++)
            {
                SystemRewardTable.RowData row = table.Table[i];
                string title = string.IsNullOrEmpty(row.Name) ? row.Remark : row.Name;
                Add((int)row.Type, title, "子类型 " + row.SubType);
            }
        }
    }

    public sealed class RankServiceStub : BusinessDomainServiceBase, IRankService
    {
        public override BusinessDomain Domain => BusinessDomain.Rank;

        public void Load(TeamTowerRewardTable table)
        {
            Clear();
            if (table == null) return;
            for (int i = 0; i < table.Table.Count; i++)
            {
                TeamTowerRewardTable.RowData row = table.Table[i];
                string title = string.IsNullOrEmpty(row.Name) ? "第 " + row.TowerFloor + " 层" : row.Name;
                Add(row.TowerFloor, title, "难度 " + row.TowerHardLevel);
            }
        }
    }

    public sealed class TeamServiceStub : BusinessDomainServiceBase, ITeamService
    {
        public override BusinessDomain Domain => BusinessDomain.Team;

        public void Load(ExpeditionTable table)
        {
            Clear();
            if (table == null) return;
            for (int i = 0; i < table.Table.Count; i++)
            {
                ExpeditionTable.RowData row = table.Table[i];
                Add(row.DNExpeditionID, row.DNExpeditionName, "人数 " + row.PlayerNumber);
            }
        }
    }

    public sealed class EconomyServiceStub : BusinessDomainServiceBase, IEconomyService
    {
        public override BusinessDomain Domain => BusinessDomain.Economy;

        public void Load(PayListTable table)
        {
            Clear();
            if (table == null) return;
            for (int i = 0; i < table.Table.Count; i++)
            {
                PayListTable.RowData row = table.Table[i];
                Add(i + 1, row.Name, "¥" + row.Price + " · " + row.Diamond + " 钻石", row.Icon);
            }
        }
    }

    public sealed class SocialServiceStub : BusinessDomainServiceBase, ISocialService
    {
        public override BusinessDomain Domain => BusinessDomain.Social;

        public void Load(FriendTable table)
        {
            Clear();
            if (table == null) return;
            for (int i = 0; i < table.Table.Count; i++)
            {
                FriendTable.RowData row = table.Table[i];
                Add((int)row.level, row.name, "好感 " + row.degree, row.icon);
            }
        }
    }

    public sealed class PlayerServiceStub : BusinessDomainServiceBase, IPlayerService
    {
        public override BusinessDomain Domain => BusinessDomain.Player;

        public void Load(PkProfessionTable table)
        {
            Clear();
            if (table == null) return;
            for (int i = 0; i < table.Table.Count; i++)
            {
                PkProfessionTable.RowData row = table.Table[i];
                Add(row.Profession, row.Name, "等级 " + row.Level);
            }
        }
    }

    // ============================================================
    //  注册表
    // ============================================================

    /// <summary>
    /// 业务域注册表（P9-6.1）：统一持有 17 个空实现，供 UI/测试按域取用。
    /// </summary>
    public sealed class BusinessDomainRegistry
    {
        private readonly Dictionary<BusinessDomain, IBusinessDomainService> _services =
            new Dictionary<BusinessDomain, IBusinessDomainService>();

        public int Count => _services.Count;

        public int TotalEntries
        {
            get
            {
                int total = 0;
                foreach (IBusinessDomainService service in _services.Values) total += service.Count;
                return total;
            }
        }

        public IEnumerable<IBusinessDomainService> Services => _services.Values;

        public void Register(IBusinessDomainService service)
        {
            if (service == null) return;
            _services[service.Domain] = service;
        }

        public IBusinessDomainService Get(BusinessDomain domain)
        {
            IBusinessDomainService service;
            return _services.TryGetValue(domain, out service) ? service : null;
        }

        public T Get<T>(BusinessDomain domain) where T : class, IBusinessDomainService
        {
            return Get(domain) as T;
        }

        public void ClearAll()
        {
            foreach (IBusinessDomainService service in _services.Values) service.Clear();
        }

        /// <summary>创建默认注册表（17 个空实现全部注册，尚未装载任何表）。</summary>
        public static BusinessDomainRegistry CreateDefault()
        {
            var registry = new BusinessDomainRegistry();
            registry.Register(new GuildServiceStub());
            registry.Register(new AuctionServiceStub());
            registry.Register(new ChatServiceStub());
            registry.Register(new ActivityServiceStub());
            registry.Register(new TaskDomainServiceStub());
            registry.Register(new PetServiceStub());
            registry.Register(new FashionServiceStub());
            registry.Register(new CardServiceStub());
            registry.Register(new CookingServiceStub());
            registry.Register(new FishingServiceStub());
            registry.Register(new GardenServiceStub());
            registry.Register(new DropServiceStub());
            registry.Register(new RankServiceStub());
            registry.Register(new TeamServiceStub());
            registry.Register(new EconomyServiceStub());
            registry.Register(new SocialServiceStub());
            registry.Register(new PlayerServiceStub());
            return registry;
        }
    }
}
