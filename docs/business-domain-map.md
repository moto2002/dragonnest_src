# 业务域分级清单（P9-6.1）

> 返回索引：[p9-tasks.md](p9-tasks.md)
> 基线：`src/XUtliPoolLib` 非表类 331（不含 `*Table.cs` 与 `CVSReader`）。
> 口径：按文件名比对 `FMK/Assets/Scripts` + `NewFramework/`，已移植 56 个（含改名/拆分），待分级 **275** 个。
> 分级原则：**接口优先**。业务域按“表 → 运行时对象 → UI”链路归属；纯框架/平台/工具类归入“基础设施（非业务）”。
> 与 gap-analysis 的 284 差异：gap-analysis 按 332-48 估算；本清单按当前文件逐个比对，口径更细，结论不变。

## 1. 总览

| # | 域 | 英文 | 待移植类 | 公开接口 | 代表表 | 优先级 |
|---|---|---|---|---|---|---|
| 1 | 公会 | Guild | 13 | `IGuildService` | `GuildBuffTable` | P1 |
| 2 | 拍卖 | Auction | 1 | `IAuctionService` | `AuctionDiscountTable` | P2 |
| 3 | 聊天 | Chat | 5 | `IChatService` | `ChatTable` | P1 |
| 4 | 活动 | Activity | 11 | `IActivityService` | `ActivityTable` | P1 |
| 5 | 任务 | Task | 3 | `ITaskDomainService` | `RandomTaskTable` | P0 |
| 6 | 宠物/伙伴/坐骑 | Pet | 9 | `IPetService` | `PetInfoTable` | P1 |
| 7 | 时装/纹章 | Fashion | 5 | `IFashionService` | `FashionSuitTable` | P1 |
| 8 | 卡片/精灵 | Cards | 8 | `ICardService` | `CardStoreTable` | P1 |
| 9 | 烹饪 | Cooking | 3 | `ICookingService` | `BusinessDemoTable`* | P2 |
| 10 | 钓鱼 | Fishing | 1 | `IFishingService` | `BusinessDemoTable`* | P2 |
| 11 | 花园/种植 | Garden | 5 | `IGardenService` | `FlowerTable` | P2 |
| 12 | 掉落/奖励 | Drop | 6 | `IDropService` | `SystemRewardTable` | P1 |
| 13 | 排行/首通 | Rank | 2 | `IRankService` | `TeamTowerRewardTable` | P1 |
| 14 | 组队/副本 | Team | 9 | `ITeamService` | `ExpeditionTable` | P1 |
| 15 | 商店/充值 | Economy | 8 | `IEconomyService` | `PayListTable` | P0 |
| 16 | 好友/社交 | Social | 4 | `ISocialService` | `FriendTable` | P1 |
| 17 | 角色/养成/战斗数据 | Player | 52 | `IPlayerService` | `PkProfessionTable` | P0 |
| — | **业务域合计** | — | **145** | 17 个 | — | — |
| — | 基础设施（非业务） | Infra | 130 | 不新增 | — | P3 |
| — | **总计** | — | **275** | — | — | — |

优先级：P0 = 支撑现有闭环（任务/商店/角色）；P1 = 有表、可独立接 UI 的系统；P2 = 长尾或依赖外部资源；P3 = 框架/平台层，不属业务。
\* 烹饪/钓鱼原始类继承旧版 `CVSReader`，尚未生成泛型表；骨架先用演示表跑通链路，真实表接入后替换 `Load` 参数即可。

## 2. 分域清单

### 2.1 公会 Guild（13）
- 接口/空实现：`IGuildService` / `GuildServiceStub`
- 代表表：`GuildBuffTable`；同域另有 `GuildConfig/GuildSalary/GuildSkill/GuildCheckin/GuildBoss*` 等 17 张表。
- 待移植类：`GuildAuctReward`、`GuildCamp`、`GuildCampRank`、`Guildintroduce`、`GuildMineralBattle`、`GuildMineralBattleReward`、`GuildMineralBufflist`、`GuildMineralStorage`、`GuildPkRankReward`、`GuildRelaxGameList`、`GuildSalaryDesc`、`GuildTransfer`、`IGuildGroup`
- 说明：矿战/工资/权限/排名分散在表与 UI 层，先建接口与只读视图；写操作留到端到端任务。

### 2.2 拍卖 Auction（1）
- 接口/空实现：`IAuctionService` / `AuctionServiceStub`
- 代表表：`AuctionDiscountTable`
- 待移植类：`AuctionTypeList`
- 说明：拍卖大部分是服务器协议，客户端只保留分类/折扣视图；P9-6.2 候选之一。

### 2.3 聊天 Chat（5）
- 接口/空实现：`IChatService` / `ChatServiceStub`
- 代表表：`ChatTable`
- 待移植类：`ChatApollo`、`ChatOpen`、`ForbidWord`、`IApolloManager`、`IBroardcast`
- 说明：Apollo 语音接入仍暂缓；本域先覆盖频道配置/敏感词/广播接口。

### 2.4 活动 Activity（11）
- 接口/空实现：`IActivityService` / `ActivityServiceStub`
- 代表表：`ActivityTable`（另有 `ActivityList/ActivityChest`）
- 待移植类：`ArgentaDaily`、`ArgentaTask`、`BackflowActivity`、`DanceConfig`、`FestScene`、`MultiActivityList`、`OperatingActivity`、`PVPActivityList`、`SuperActivity`、`SuperActivityTask`、`SuperActivityTime`
- 说明：日常/回归/节日/超级活动共用一套时间与任务槽位，接口先统一为只读列表。

### 2.5 任务 Task（3）
- 接口/空实现：`ITaskDomainService` / `TaskDomainServiceStub`
- 代表表：`RandomTaskTable`（另有 `MentorTaskTable`）
- 待移植类：`DailyTask`、`DailyTaskReward`、`TaskTableNew`
- 说明：现有 `TaskService` 已覆盖登录/通关/击杀闭环；本域只补表结构入口，P9-6.2 再把 `TaskService` 迁到本接口。

### 2.6 宠物/伙伴/坐骑 Pet（9）
- 接口/空实现：`IPetService` / `PetServiceStub`
- 代表表：`PetInfoTable`（另有 `PetLevel/PetFood/PetItem/PetPassiveSkill`、`PartnerTable`）
- 待移植类：`HeroBattleExperienceHero`、`HeroBattleMapCenter`、`HeroBattleMatch`、`HeroBattleTips`、`HeroBattleWeekReward`、`Horse`、`PartnerWelfare`、`PetBubble`、`PetSkillBook`
- 说明：英雄战场（HeroBattle）与伙伴福利同属养成线，先归此域，后续可拆子域。

### 2.7 时装/纹章 Fashion（5）
- 接口/空实现：`IFashionService` / `FashionServiceStub`
- 代表表：`FashionSuitTable`（另有 `FashionCompose/FashionEffect/FashionRank`）
- 待移植类：`AttributeEmblem`、`EmblemBasic`、`FashionComposeSet`、`FashionList`、`SkillEmblem`
- 说明：时装套装与纹章属性共用“外观 + 属性加成”结构。

### 2.8 卡片/精灵 Cards（8）
- 接口/空实现：`ICardService` / `CardServiceStub`
- 代表表：`CardStoreTable`（另有 `CardRewardTable`）
- 待移植类：`CardsFireProperty`、`CardsGroup`、`CardsGroupList`、`CardsList`、`ChestList`、`SpriteEvolution`、`SpriteLevel`、`SpriteSkill`
- 说明：卡组/精灵养成视为同一卡片域；抽卡概率由服务器下发，客户端只做展示。

### 2.9 烹饪 Cooking（3）
- 接口/空实现：`ICookingService` / `CookingServiceStub`
- 代表表：`BusinessDemoTable`（真实表待接入）
- 待移植类：`CookingFoodInfo`、`CookingLevel`、`DragonExpList`
- 说明：原始类为旧版 `CVSReader`，需后续生成泛型表；当前仅打通表→对象→UI。

### 2.10 钓鱼 Fishing（1）
- 接口/空实现：`IFishingService` / `FishingServiceStub`
- 代表表：`BusinessDemoTable`（真实表待接入）
- 待移植类：`FishInfo`
- 说明：鱼种/鱼竿/图鉴在真实表中，骨架阶段只保留只读条目。

### 2.11 花园/种植 Garden（5）
- 接口/空实现：`IGardenService` / `GardenServiceStub`
- 代表表：`FlowerTable`（另有 `FlowerSendNotice/FlowerRankReward`）
- 待移植类：`FlowerRain`、`GardenBanquetCfg`、`GardenFishConfig`、`PlantSeed`、`PlantSprite`
- 说明：花园含种植、宴会、鱼塘、花雨，后续按子玩法拆分。

### 2.12 掉落/奖励 Drop（6）
- 接口/空实现：`IDropService` / `DropServiceStub`
- 代表表：`SystemRewardTable`（另有 `WorldBossReward/BossRush*`）
- 待移植类：`DropList`、`FirstPassReward`、`FlowerWeekRankReward`、`PandoraHeart`、`PandoraHeartReward`、`PokerTournamentReward`
- 说明：掉落实质是“奖励组 ID → 物品列表”，接口保持纯数据查询。

### 2.13 排行/首通 Rank（2）
- 接口/空实现：`IRankService` / `RankServiceStub`
- 代表表：`TeamTowerRewardTable`（另有 `PkRank/StageRank/FashionRank`）
- 待移植类：`FightDesignation`、`RecommendFightNum`
- 说明：榜单数据来自服务器，客户端只缓存与展示；首通奖励归入 Drop 域。

### 2.14 组队/副本 Team（9）
- 接口/空实现：`ITeamService` / `TeamServiceStub`
- 代表表：`ExpeditionTable`（另有 `NestList/NestType/TeamTowerReward`）
- 待移植类：`DragonNestType`、`IXDragonExpedition`、`LeagueBattleReward`、`LeagueRankReward`、`NestStarReward`、`NestWeekList`、`SkyArenaReward`、`SpectateLevelRewardConfig`、`TerritoryBattle`
- 说明：巢穴/远征/联赛/天空竞技场共用组队与结算流程。

### 2.15 商店/充值 Economy（8）
- 接口/空实现：`IEconomyService` / `EconomyServiceStub`
- 代表表：`PayListTable`（另有 `ShopTable/ShopType/BuyGold/BuyFatigue`）
- 待移植类：`BuyDragonCoin`、`IBShop`、`ItemList`、`ItemUseButtonList`、`PayFirst`、`PayMarketingInfo`、`PDatabase`、`PUtil`
- 说明：现有 `ShopService` 已覆盖钻石购买；本域先补支付/首充/营销视图。

### 2.16 好友/社交 Social（4）
- 接口/空实现：`ISocialService` / `SocialServiceStub`
- 代表表：`FriendTable`（另有 `FriendSysConfig`）
- 待移植类：`FriendInfo`、`PushSetting`、`WXGroupInfo`、`WXGroupResult`
- 说明：微信组队/推送设置依赖平台能力，接口先行、实现留空。

### 2.17 角色/养成/战斗数据 Player（52）
- 接口/空实现：`IPlayerService` / `PlayerServiceStub`
- 代表表：`PkProfessionTable`（另有 `Profession/PlayerLevel/Title/Designation`）
- 待移植类：`Career`、`CharacterAttributesList`、`DefaultEquip`、`EnchantEquip`、`EnhanceAttribute`、`EnhanceMaster`、`EquipList`、`ForgeAttributes`、`FpGoToLevelUp`、`FpStrengthNew`、`PhotographEffectCfg`、`PInfo`、`PlayerInfo`、`PreloadAnimationList`、`RandomAttributes`、`RandomName`、`RenameList`、`RiskMapFile`、`SkillCombo`、`SkillFxType`、`SkillList`、`XActorDataClip`、`XBaseData`、`XBeHitPhase`、`XBeHitState`、`XBeHitState_Animation`、`XCastChain`、`XChapter`、`XChargeData`、`XChargeDirection`、`XClipType`、`XCombinedData`、`XCurrentGrid`、`XEntityPresentation`、`XEntityStatistics`、`XGrid`、`XHitData`、`XJAData`、`XLogicalData`、`XLongAttackResultData`、`XManipulationData`、`XMobUnitData`、`XQTEData`、`XResultAffectDirection`、`XResultBulletType`、`XResultData`、`XScriptData`、`XSkillScriptGen`、`XSlashDataClip`、`XStrickenResponse`、`XSubTitleDataClip`、`XWarningData`
- 说明：角色属性、装备养成与战斗指令/剪辑数据量大，先建只读入口；战斗运行时已由 P9-4.x 覆盖。

## 3. 基础设施（非业务，130）

> 不新增业务接口；这些类由 P9-1/P9-2/P9-3/P9-5 已覆盖或明确不迁移。按用途归类（不严格互斥）。

- **资源 / 热更 / 加载（19）**：`AccessCallback`、`AndroidAssetBundleLoader`、`AssetBundleData`、`AssetBundleExportType`、`AssetBundleLoadProgress`、`AsyncXNGUILoad`、`BeforeUnityUnLoadResource`、`HotfixMode`、`IDelayLoad`、`IHotfixManager`、`IResourceHelp`、`IOSAssetBundleLoader`、`LoadAsyncTask`、`LoadCallBack`、`LoadFrom`、`LoadInfo`、`LoadState`、`MobileAssetBundleLoader`、`XTableAsyncLoader`
- **Lua / 脚本（10）**：`DelLuaError`、`DelLuaRespond`、`ILuaEngine`、`ILuaExtion`、`ILuaFunction`、`ILuaGameInfo`、`ILuaNetSender`、`ILuaNetwork`、`ILuaUIManager`、`XLuaLong`
- **UI / 红点 / 平台接口（45）**：`IAssociatedCamera`、`IColliderRenderLinker`、`IEnvSetting`、`IFMOD_Listener`、`IGameSysMgr`、`ILoopItemObject`、`ILoopScrollView`、`IMeshTexData`、`IModalDlg`、`INumberEnum`、`ITssSdk`、`ITssSdkSend`、`IUiUtility`、`IWeaponTail`、`IX3DAvatarMgr`、`IXBuglyMgr`、`IXCamera`、`IXControlPartcle`、`IXCurve`、`IXDummy`、`IXGameSirControl`、`IXGameUI`、`IXHUDDescription`、`IXIFlyMgr`、`IXNGUI`、`IXNGUICallback`、`IXNGUIClickEventHandler`、`IXNormalItemDrawer`、`IXOperationRecord`、`IXPandoraMgr`、`IXPlayerAction`、`IXRedpointDirtyMgr`、`IXRedpointExMgr`、`IXRedpointForbidMgr`、`IXRedpointMgr`、`IXRedpointRelationMgr`、`IXSceneOperation`、`IXTutorial`、`IXTweenFadeIn`、`IXVideo`、`OperationRecord`、`SetRedpointUIHandler`、`SystemAnnounce`、`XUIPool`
- **池 / 数据 / 序列化 / 工具（34）**：`CommonObjectPool`、`DelegateHandler`、`DictionaryPool`、`HashPool`、`ListPool`、`LoopItemData`、`QueuePool`、`Seq2`、`Seq2ListRef`、`Seq2Ref`、`Seq3ListRef`、`Seq3Ref`、`Seq4ListRef`、`Seq4Ref`、`SeqList`、`Sequence`、`TableMap`、`TableScriptMap`、`UniqueString`、`XDataWrapper`、`XElapseTimer`、`XFastEnumIntEqualityComparer`、`XFileLog`、`XInterpolate`、`XInvalidSkillException`、`XOptions`、`XStringDefine`、`XStringFormatHelper`、`XTimerMgr`、`_2`、`_3`、`_4`、`_5`、`_6`
- **表现 / 剪辑 / 特效 / 音频（22）**：`ActionAudio`、`CameraMotionSpace`、`CameraMotionType`、`ECreateHideType`、`EDelayProcessType`、`EPartType`、`OnFxDestroyed`、`OnLoadedCallback`、`XAnimationClip`、`XAudioData`、`XAudioDataClip`、`XCameraEffectData`、`XCameraMotionData`、`XCameraPostEffectData`、`XCutSceneClip`、`XCutSceneData`、`XFx`、`XFxData`、`XFxDataClip`、`XFxMgr`、`XGameSirKeyCode`、`XNpcInfo`、`XSceneFx`

## 4. 代码骨架（接口优先）

目录：`FMK/Assets/Scripts/Framework/Business/`

| 文件 | 职责 |
|---|---|
| `BusinessEntryView.cs` | 域条目视图模型：`Id/Title/Subtitle/IconKey`，UI 与领域对象解耦 |
| `BusinessDomainCatalog.cs` | 17 个业务域枚举与元数据（中文名/接口名/代表表/类数/优先级） |
| `IBusinessDomainService.cs` | 公共契约 + 17 个 `IXxxService` 接口（每域一个 `Load(表)`） |
| `BusinessDomainServices.cs` | 17 个空实现（只做“表行 → `BusinessEntryView`”映射）+ 注册表 |
| `BusinessDemoTable.cs` | 烹饪/钓鱼的演示表（泛型 `CVSReader<RowData>`，真实表接入后替换） |
| `BusinessDomainMapView.cs` | 运行时 UGUI 列表：按域渲染条目，验证“对象 → UI” |
| `BusinessDomainTest.cs` | Play 自测：17 域各构造 1 行表 → 装载 → 视图渲染断言 |

约束：
1. 新增接口不改动 `TaskService/ShopService/BagService/AchievementService` 现有签名；P9-6.2 再迁移。
2. 空实现只读不写，不发起网络请求、不落盘，避免影响现有 Play 流程。
3. 表对象直接使用 `NewFramework.Table.Config` 生成表，构造方式 `new XxxTable().Table.Add(new XxxTable.RowData{...})`。

## 5. 端到端验证

- 测试入口：`NewFramework.Business.BusinessDomainTest.RunAll()`（Unity MCP `execute_code`，`compiler=codedom`）。
- 覆盖：17 个域各 1 张表 → 1 个 `BusinessEntryView` → `BusinessDomainMapView` 渲染 17 行域标题 + 17 行条目。
- 断言：域唯一、每域 `Count == 1`、`Title` 非空、`Id >= 0`、注册表 17 项、视图行数与条目数一致。
- 回归：`CoreCombatTest`、`EnemyCombatTest`、`XSkillStateMachineTest`、`XBuffCombatTest`、`CombatTableTest` 全 PASS；Unity 编译 0 error；Play 主流程不受影响。

### 验证记录

- 编译：`refresh_unity(force/all/request)` 后 `read_console(error)` → 0 error；反射确认 `BusinessDomainCatalog` 已加载（17 域）。
- 测试：`BusinessDomainTest.RunAll()` → **PASS 26/26**（含 17 域各 1 行表装载、注册表 17 条、视图 17 域行 + 17 条目）。
- 回归：`CoreCombatTest` 50/50、`EnemyCombatTest` 29/29、`XSkillStateMachineTest` 41/41、`XBuffCombatTest` 57/57、`CombatTableTest` 44/44，全 PASS。
- Play：测试面板独立创建/销毁，未触碰现有 UI；主流程日志 0 error；已退出 Play。

## 6. P9-6.2 建议

1. **任务域**：把现有 `TaskService` 迁到 `ITaskDomainService`，任务定义改读 `RandomTaskTable/MentorTaskTable`，保留现有领取与持久化。
2. **商店/拍卖域**：`ShopService` 接 `IEconomyService`，拍卖选 `IAuctionService`（只读分类 + 折扣），打通“表 → 服务 → UI → 持久化 → 重登一致”。
3. 异常路径统一：非法参数、货币不足、重复领取三类提示复用现有 `TaskService.Claim` 文案风格。
