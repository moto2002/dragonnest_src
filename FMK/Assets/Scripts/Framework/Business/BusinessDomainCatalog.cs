using System.Collections.Generic;

namespace NewFramework.Business
{
    /// <summary>
    /// 业务域枚举（P9-6.1）。与 <see cref="BusinessDomainCatalog"/> 中的元数据一一对应。
    /// </summary>
    public enum BusinessDomain
    {
        Guild = 0,
        Auction,
        Chat,
        Activity,
        Task,
        Pet,
        Fashion,
        Cards,
        Cooking,
        Fishing,
        Garden,
        Drop,
        Rank,
        Team,
        Economy,
        Social,
        Player,
    }

    /// <summary>单个业务域的元数据（清单口径，详见 docs/business-domain-map.md）。</summary>
    public sealed class BusinessDomainInfo
    {
        public BusinessDomain Domain;
        public string Name;
        public string InterfaceName;
        public string TableName;
        public int SourceClassCount;
        public int Priority;
    }

    /// <summary>
    /// 业务域目录（P9-6.1）：17 个业务域 + 待移植类数。
    ///
    /// 对应原版 XUtliPoolLib 非表类 331 个（已移植 56 个，待分级 275 个）；
    /// 其中业务域 145 个、基础设施 130 个，明细见 docs/business-domain-map.md。
    /// </summary>
    public static class BusinessDomainCatalog
    {
        public const int TotalSourceClasses = 275;
        public const int BusinessSourceClasses = 145;
        public const int InfrastructureSourceClasses = 130;

        private static readonly BusinessDomainInfo[] Infos =
        {
            New(BusinessDomain.Guild,    "公会",             "IGuildService",      "GuildBuffTable",          13, 1),
            New(BusinessDomain.Auction,  "拍卖",             "IAuctionService",    "AuctionDiscountTable",     1, 2),
            New(BusinessDomain.Chat,     "聊天",             "IChatService",       "ChatTable",                5, 1),
            New(BusinessDomain.Activity, "活动",             "IActivityService",   "ActivityTable",           11, 1),
            New(BusinessDomain.Task,     "任务",             "ITaskDomainService", "RandomTaskTable",          3, 0),
            New(BusinessDomain.Pet,      "宠物/伙伴/坐骑",   "IPetService",        "PetInfoTable",             9, 1),
            New(BusinessDomain.Fashion,  "时装/纹章",        "IFashionService",    "FashionSuitTable",         5, 1),
            New(BusinessDomain.Cards,    "卡片/精灵",        "ICardService",       "CardStoreTable",           8, 1),
            New(BusinessDomain.Cooking,  "烹饪",             "ICookingService",    "BusinessDemoTable",        3, 2),
            New(BusinessDomain.Fishing,  "钓鱼",             "IFishingService",    "BusinessDemoTable",        1, 2),
            New(BusinessDomain.Garden,   "花园/种植",        "IGardenService",     "FlowerTable",              5, 2),
            New(BusinessDomain.Drop,     "掉落/奖励",        "IDropService",       "SystemRewardTable",        6, 1),
            New(BusinessDomain.Rank,     "排行/首通",        "IRankService",       "TeamTowerRewardTable",     2, 1),
            New(BusinessDomain.Team,     "组队/副本",        "ITeamService",       "ExpeditionTable",          9, 1),
            New(BusinessDomain.Economy,  "商店/充值",        "IEconomyService",    "PayListTable",             8, 0),
            New(BusinessDomain.Social,   "好友/社交",        "ISocialService",     "FriendTable",              4, 1),
            New(BusinessDomain.Player,   "角色/养成/战斗数据", "IPlayerService",   "PkProfessionTable",       52, 0),
        };

        public static IReadOnlyList<BusinessDomainInfo> All => Infos;

        public static BusinessDomainInfo Get(BusinessDomain domain)
        {
            for (int i = 0; i < Infos.Length; i++)
            {
                if (Infos[i].Domain == domain) return Infos[i];
            }
            return null;
        }

        private static BusinessDomainInfo New(BusinessDomain domain, string name, string interfaceName,
                                              string tableName, int count, int priority)
        {
            return new BusinessDomainInfo
            {
                Domain = domain,
                Name = name,
                InterfaceName = interfaceName,
                TableName = tableName,
                SourceClassCount = count,
                Priority = priority,
            };
        }
    }
}
