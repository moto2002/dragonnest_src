# P9 任务详情 · 业务数据结构

> 返回索引：[p9-tasks.md](p9-tasks.md)

---

## P9-6 业务数据结构

### P9-6.1 284 个业务类分级：接口优先

**验收标准**
1. 按域输出清单：Guild/Auction/Chat/Activity/Task/Pet/Fashion/Cards/Cooking/Fishing/Garden/Drop...
2. 每域先补 `IXxx` 接口 + 空实现，保持编译 0 error。
3. 每域至少 1 个端到端用例（表→对象→UI）。
4. 验收：清单入 `docs/business-domain-map.md`；新增接口不破坏现有编译与 Play 流程。

**实现记录**
1. 分级清单：`docs/business-domain-map.md`。基线 `src/XUtliPoolLib` 非表类 331，按文件名比对已移植 56，待分级 275；按“表 → 对象 → UI”归属，业务域 145（17 域），基础设施 130。
2. 代码骨架（`FMK/Assets/Scripts/Framework/Business/`，命名空间 `NewFramework.Business`）：
   - `BusinessDomainCatalog.cs`：17 域枚举 + 元数据（中文名/接口名/代表表/类数/优先级），常量 `TotalSourceClasses=275`。
   - `IBusinessDomainService.cs`：公共契约 + 17 个 `IXxxService`（每域一个 `Load(表)`）。
   - `BusinessDomainServices.cs`：17 个空实现（仅做“表行 → `BusinessEntryView`”映射）+ `BusinessDomainRegistry`。
   - `BusinessEntryView.cs`：UI 视图模型（Id/Title/Subtitle/IconKey），隔离配置表 RowData。
   - `BusinessDemoTable.cs`：烹饪/钓鱼演示表（原版旧式 `CVSReader` 尚未生成泛型表）。
   - `BusinessDomainMapView.cs`：运行时 UGUI 列表（不依赖 Prefab），按域渲染条目。
   - `BusinessDomainTest.cs`：17 域各 1 行表 → 装载 → 视图渲染断言。
3. 约束：空实现只读，不发起网络、不落盘；未改动 `TaskService/ShopService/BagService/AchievementService` 现有签名。
4. 代表表映射：Guild→`GuildBuffTable`、Auction→`AuctionDiscountTable`、Chat→`ChatTable`、Activity→`ActivityTable`、Task→`RandomTaskTable`、Pet→`PetInfoTable`、Fashion→`FashionSuitTable`、Cards→`CardStoreTable`、Cooking/Fishing→`BusinessDemoTable`、Garden→`FlowerTable`、Drop→`SystemRewardTable`、Rank→`TeamTowerRewardTable`、Team→`ExpeditionTable`、Economy→`PayListTable`、Social→`FriendTable`、Player→`PkProfessionTable`。

**验证结果**
- 编译：`refresh_unity(force/all/request)` 后 `read_console(error)` → 0 error；反射确认 `BusinessDomainCatalog` 已加载（domains=17）。
- 新增测试：`BusinessDomainTest.RunAll()` → `PASS 26/26`（目录 17 域、类数 275、17 域表→对象、注册表 17 条、视图 17 域行 + 17 条目 + 销毁）。
- 回归：`CoreCombatTest` 50/50、`EnemyCombatTest` 29/29、`XSkillStateMachineTest` 41/41、`XBuffCombatTest` 57/57、`CombatTableTest` 44/44，全 PASS。
- Play：测试期间创建/销毁独立 `[BusinessDomainMap]` 面板，未触碰现有 UI；Play 日志 0 error，主流程照常。已执行 `stop` 退出 Play。

**已知取舍**
- 烹饪/钓鱼真实表尚未生成，先用 `BusinessDemoTable` 跑通链路；接真实表时只替换对应 `IXxxService.Load` 参数。
- 排行/拍卖非表类极少，接口先建、数据以服务器榜单为主；写操作留 P9-6.2。
- 基础设施 130 类不新增业务接口，清单按用途分 5 组列在 `business-domain-map.md` 第 3 节。

### P9-6.2 选 2 个业务域端到端打通

**建议域**：任务（已有一半）+ 拍卖/商店（二选一）。
**验收标准**
1. 数据表 → 服务 → UI → 持久化 → 重登一致性。
2. 异常路径：非法参数/不足货币/重复领取 均有明确提示。
3. 验收：Play 重启（停止→Play）后状态一致；日志可追溯。

**实现记录（completed）**

选定域：**任务（Task） + 商店（Shop）**。

1. **数据表 → 服务**
   - [TaskService.cs](../FMK/Assets/Scripts/GameUI/TaskService.cs) 新增 `LoadTable(IList<RandomTaskTable.RowData>)`：`TaskCondition` 1/2/3 → `login`/`dungeon_clear`/`kill`，未知条件跳过；奖励取 `TaskReward` 首组 count，目标取 `TaskParam`（≤0 按 1）；空表/全行无效返回 false 并保留当前目录；装载后统一载入账号领取/进度并上报登录事件。`Reset()` 与表驱动共用 `LoadPersisted()`。
   - [ShopService.cs](../FMK/Assets/Scripts/GameUI/ShopService.cs) 新增 `LoadTable(IList<ShopTable.RowData>)`：价格取 `Price` 首组 value，数量取 `Benefit.V1`（≤0 按 1），`ItemId ≤ 0` 的行跳过；空表返回 false。`ResetCatalog()` 改为公开，供测试/无表环境回退。
2. **服务 → UI**
   - [TaskWindow.cs](../FMK/Assets/Scripts/GameUI/TaskWindow.cs)：OnOpen 绑定 `Item1..3 / Claim1..3 / Tip / CloseButton`，按 `TaskService` 渲染「标题 进度/目标 奖励 N 钻」，按钮文案与可用态随完成/领取状态变化；`ClickClaim(index)` 调用服务并把提示写入 Tip。
   - [ShopWindow.cs](../FMK/Assets/Scripts/GameUI/ShopWindow.cs)：同上渲染「名称 x数量 价格 钻」，`ClickBuy(index)` 走服务并把「购买成功/钻石不足」写入 Tip。
   - Lua 仍可通过 `Game_*` 接口读写同一份数据，C# 绑定不改变原有协议。
3. **持久化 → 重登一致性**
   - 任务领取记录/进度、背包物品按 `PlayerSession.Account` 落 PlayerPrefs；登录后 `TaskService.Reset()`、`BagService.ResetForAccount()` 重建，`ApplyClaimedRewards()` 补记已领取奖励。
   - Play 实测（真实 guest 登录账号）：领取「每日登录」+100、购买生命药水 -50 → 钻石 1050；**停止 Play → 再 Play 自动登录**后：账号一致、`task1.Claimed=true`、`1/1`、背包 `1001x1`、钻石 1100（演示服登录固定 1000 + 已领取 100；商店扣费为客户端演示账，真实项目由服务器记账）。
4. **测试** [BusinessE2ETest.cs](../FMK/Assets/Scripts/GameUI/BusinessE2ETest.cs)：43 项，覆盖表映射/空表回退、UI 渲染与点击、领取与购买、非法下标、钻石不足、重复领取、测试账号落盘后模拟重登、奖励补记；无登录态时临时注入有效测试玩家并在结束后还原。

**验证证据**
- 编译 0 error；
- Play `execute_code`：`[P9-6.2] 业务域端到端测试 PASS 43/43`；回归 `[P9-5.9] 游戏模块测试 PASS 53/53`；
- Play UI 实测：任务条目「每日登录 1/1 奖励 100 钻」，领取按钮 `领取 → 已领取`，Tip「已领取: 每日登录 +100 钻石」；商品「生命药水 x1 50 钻」，购买 Tip「购买成功: 生命药水 x1，消耗 50 钻」，背包 `1001x1`；
- 重启验证如上；运行期间 0 error，已退出 Play；测试账号存档已清理。

**取舍**：任务/商店名称暂用 ID 占位（名称在 StringTable，本阶段不引入）；演示服登录固定发钻 + 客户端补记已领取奖励，商店扣费不入服务端账（真实项目应以服务器回包为准）；UI 采用 C# 直接绑定，保留 Lua 驱动路径。


---


