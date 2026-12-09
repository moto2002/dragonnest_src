using System.Collections.Generic;
using NewFramework.Table.Config;

namespace NewFramework.Business
{
    /// <summary>
    /// 业务域服务公共契约（P9-6.1）。
    ///
    /// 接口优先：每个业务域只暴露“表 → 条目视图”的只读能力，
    /// 写操作与网络协议留到 P9-6.2 的端到端域再补。
    /// </summary>
    public interface IBusinessDomainService
    {
        BusinessDomain Domain { get; }

        int Count { get; }

        IReadOnlyList<BusinessEntryView> Entries { get; }

        void Clear();
    }

    // ============================================================
    //  17 个业务域接口（对应 docs/business-domain-map.md 第 2 节）
    // ============================================================

    /// <summary>公会域：矿战/工资/权限/签到等（原版 Guild*）。</summary>
    public interface IGuildService : IBusinessDomainService
    {
        void Load(GuildBuffTable table);
    }

    /// <summary>拍卖域：分类与折扣（原版 AuctionTypeList）。</summary>
    public interface IAuctionService : IBusinessDomainService
    {
        void Load(AuctionDiscountTable table);
    }

    /// <summary>聊天域：频道/敏感词/广播（原版 ChatOpen/ForbidWord/IBroardcast）。</summary>
    public interface IChatService : IBusinessDomainService
    {
        void Load(ChatTable table);
    }

    /// <summary>活动域：日常/回归/节日/超级活动（原版 Activity*/Argenta*）。</summary>
    public interface IActivityService : IBusinessDomainService
    {
        void Load(ActivityTable table);
    }

    /// <summary>任务域：每日/师徒/新任务表（原版 DailyTask/TaskTableNew）。</summary>
    public interface ITaskDomainService : IBusinessDomainService
    {
        void Load(RandomTaskTable table);
    }

    /// <summary>宠物/伙伴/坐骑域（原版 Pet*/PartnerWelfare/Horse）。</summary>
    public interface IPetService : IBusinessDomainService
    {
        void Load(PetInfoTable table);
    }

    /// <summary>时装/纹章域（原版 FashionList/EmblemBasic）。</summary>
    public interface IFashionService : IBusinessDomainService
    {
        void Load(FashionSuitTable table);
    }

    /// <summary>卡片/精灵域（原版 CardsList/SpriteLevel）。</summary>
    public interface ICardService : IBusinessDomainService
    {
        void Load(CardStoreTable table);
    }

    /// <summary>烹饪域（原版 CookingFoodInfo/CookingLevel/DragonExpList）。</summary>
    public interface ICookingService : IBusinessDomainService
    {
        void Load(BusinessDemoTable table);
    }

    /// <summary>钓鱼域（原版 FishInfo）。</summary>
    public interface IFishingService : IBusinessDomainService
    {
        void Load(BusinessDemoTable table);
    }

    /// <summary>花园/种植域（原版 GardenBanquetCfg/PlantSeed/FlowerRain）。</summary>
    public interface IGardenService : IBusinessDomainService
    {
        void Load(FlowerTable table);
    }

    /// <summary>掉落/奖励域（原版 DropList/FirstPassReward/PandoraHeart）。</summary>
    public interface IDropService : IBusinessDomainService
    {
        void Load(SystemRewardTable table);
    }

    /// <summary>排行/首通域（原版 GuildCampRank/FightDesignation）。</summary>
    public interface IRankService : IBusinessDomainService
    {
        void Load(TeamTowerRewardTable table);
    }

    /// <summary>组队/副本域（原版 NestWeekList/LeagueBattleReward/TerritoryBattle）。</summary>
    public interface ITeamService : IBusinessDomainService
    {
        void Load(ExpeditionTable table);
    }

    /// <summary>商店/充值域（原版 PayFirst/PayMarketingInfo/IBShop）。</summary>
    public interface IEconomyService : IBusinessDomainService
    {
        void Load(PayListTable table);
    }

    /// <summary>好友/社交域（原版 FriendInfo/WXGroupInfo/PushSetting）。</summary>
    public interface ISocialService : IBusinessDomainService
    {
        void Load(FriendTable table);
    }

    /// <summary>角色/养成/战斗数据域（原版 Career/EquipList/XSkill*）。</summary>
    public interface IPlayerService : IBusinessDomainService
    {
        void Load(PkProfessionTable table);
    }
}
