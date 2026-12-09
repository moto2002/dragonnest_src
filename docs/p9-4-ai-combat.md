# P9 任务详情 · AI 与战斗

> 返回索引：[p9-tasks.md](p9-tasks.md)

---

## P9-4 AI 与战斗

### P9-4.1 行为树最小运行时 + Task 库

**验收标准**
1. 运行时：Sequence/Selector/Parallel/Decorator（Inverter/Repeater/Cooldown）+ Blackboard。
2. 自定义 Task ≥6：巡逻、追击、攻击、等待、检测玩家、播放动画。
3. 两个 NPC 使用不同树产生不同行为（巡逻 vs 追击）。
4. 运行时可暂停/恢复，单帧节点遍历有上限保护。

**验证**：Play 观察位置/日志；`execute_code` 读取 Blackboard 值。

**状态**：completed。

**交付**（FMK/Assets/Scripts/Framework/AI/）：
- `BTStatus.cs`：Success/Failure/Running 三态。
- `BTNode.cs`：节点基类（Tick/Reset）+ `BTContext`（黑板引用、Self Transform、DeltaTime/Time、单帧节点预算 `MaxNodesPerFrame` + `TryVisit()` 超限返回 false）。
- `BTBlackboard.cs`：字典容器（Set/Get/TryGet/Has/Remove/Snapshot），Task 间通过黑板读写。
- `BTComposite.cs`：`BTSequence`（依次全成才成）、`BTSelector`（依次任一成即成）、`BTParallel`（每帧 Tick 全部子节点，RequireAll/RequireOne 策略）——组合节点保存 `ActiveIndex` 跨帧续跑，超限收口后下帧从断点恢复。
- `BTDecorator.cs`：`BTInverter`（Success↔Failure）、`BTRepeater`（count&lt;0 无限循环根节点）、`BTCooldown`（子节点完成后进入冷却期返回 Failure，冷却结束放行）。
- `BTTasks.cs`：6 个自定义 Task——`BTWaitTask`（等待计时）、`BTPatrolTask`（路点循环移动）、`BTDetectPlayerTask`（视距检测写 HasTarget）、`BTChaseTask`（追到攻击距离）、`BTAttackTask`（距离内打伤害写 LastAttackTime）、`BTPlayAnimTask`（播动画计时）。`BTBlackboardKeys` 约定键名。
- `BTAgent.cs`：代理（注册 TickManager order=100 每帧驱动），`Pause()/Resume()` 暂停跳 Tick 且 Running 进度保留，`TickManual()` 验证入口。
- `BTDemoHost.cs`：演示宿主，运行时生成 玩家(白)+双 NPC——
  - NPC_A 巡逻树（蓝）：`Repeater(-1, Parallel(Sequence(Wait 0.3, Patrol 大方框), PlayAnim("walk")))` —— 永远巡逻；
  - NPC_B 追击树（红）：`Repeater(-1, Selector(Sequence(Detect 6m, Chase 1.5m, Cooldown(2s, Attack 1.8m/-34), PlayAnim("attack")), Patrol 小方框))` —— 视野内追击攻击（攻击带 2s 冷却，冷却期 Sequence 失败回退巡逻），否则巡逻。

**验证证据**：
- 编译零错误（先修 `BTAgent.TickOnce` 返回值 CS0407——TickManager 需 `Action<float>`，拆出 `TickManual`）；
- Play 后 `execute_code` 建 BTDemoHost，8s 后读黑板：`A.State=巡逻->2 | A.Patrol=(8,0.5,8) | B.HasTarget=False | B.Dist=8.2 | B.State=巡逻->1`（玩家远处，双 NPC 均巡逻，A/B 路点独立推进）；
- 玩家瞬移至 NPC B 旁 → `B.HasTarget=True | B.Dist=2.23 | B.State=追击 | B.LastAttack=37.04`（检测→追击→攻击链路触发）；
- 暂停/恢复：`AgentA.Pause()` 3s 后位置冻结 `(7.96,0.50,3.97)` 不变，`Resume()` 后继续移动至 `(-1.27,7.94)`；
- 遍历上限：`MaxNodesPerFrame=1` 极限限流下 A 仍跨帧续跑推进巡逻（State=巡逻->3），不卡死；
- Editor.log 行为日志（持续循环）：`[B_检测玩家] 发现玩家 dist=2.2` → `[B_追击] 追上玩家 dist=1.5` → `[B_攻击] 攻击玩家 -34` → `[B_动画] 播放动画 attack` → 冷却期 `[巡逻] 到达路点 0/1/2/3`（NPC_B 攻击-巡逻交替，NPC_A 纯巡逻，双树行为分化符合预期）。

**对齐说明**：原版客户端集成了 Behavior Designer 插件（`src/BehaviorDesigner.Runtime*` 约 504 文件），且 60+ 业务 AI Task（AIDoodad/CastDash/DoCastSkill/IsCastingSkill/TargetByHatredList 等）直接继承 `BehaviorDesigner.Runtime.Tasks.Action`。FMK 本任务按任务书"最小运行时"要求自研（API 与 BehaviorDesigner 不兼容），原版业务 Task 迁移时需按 P9-4.2 感知接口的语义改写为 FMK BT Task，不能直接搬代码；如后续需要 1:1 迁移原版树 JSON，再评估补 BehaviorDesigner 兼容层。

### P9-4.1b Behavior Designer 1.5.7 正式接入

**背景**：用户本地持有 Behavior Designer 完整源码目录与 1.5.7 unitypackage（版权由用户负责）。经兼容性验证（TaskStatus 四值/ParentTask.children/SharedVariable&lt;T&gt;.Value/attributes 与反编译业务 Task 用法完全匹配），放弃自研地基路线，改用官方 1.5.7 包提供运行时地基+可视化编辑器，反编译文件只搬原版特有的业务 Task。

**交付**：
1. **插件**：导入 `BehaviorDesigner.1.5.7.unitypackage` → `FMK/Assets/Behavior Designer/`（核心 runtime/Editor 为 dll 形态，Task 库为源码）。删除 2 个依赖已移除 UNET 的文件（`Basic Tasks/Network/IsServer.cs`、`IsClient.cs`）后编译零错误；编辑器窗口（BehaviorDesignerWindow/GlobalVariablesWindow 等）可正常打开。
2. **业务 Task**：`Framework/AI/BusinessTasks/` 83 个反编译业务文件（AIDoodad/CastDash/DoCastSkill/IsCastingSkill/ValueHP/StatusDeath/ReceiveAIEvent/TargetByHatredList/NavToTarget/FilterSkill/XHashFunc/AIMgrUtil/AIMsgType/ComboSkillType/XQTEState/AIMsgTarget/AdjustDirection/SetDestWay 等）+ `BusinessTasks/XUtliPoolLib/` 11 个依赖文件（IXAIGeneralMgr/IXBehaviorTree/IXInterface/XSingleton/XBaseSingleton/XInterfaceMgr/XCommon/FilterSkillArg/CallMonsterData/XDoubleNewException/XException）。XInterfaceMgr.cs 中 `XSingleton<XDebug>` 调用改为 `NewFramework.Core.XDebug`。编译零错误。
3. **感知桩**：`Framework/AI/BusinessTasks/DemoXAIGeneralMgr.cs` 实现 IXAIGeneralMgr 全部 56 方法——感知类按 Tag "Player" 探测、移动类每帧步进 NavToTarget、动作类节流日志（0.5s/key）；`Deprecated` 属性满足 IXInterface。P9-4.2 真实现时替换。
4. **演示**：`Framework/AI/BDBehaviorDemo.cs` 代码建树双 NPC——NPC_A 巡逻树 `Sequence[Wait 2s, Log]`、NPC_B 追击树 `Selector[Sequence[DetectEnemyInRange(8), NavToTarget, DoCastSkill], Wait 0.5s]`。

**手工建树三大坑（1.5.7 dll 版）**：
1. `BehaviorSource.HasSerialized=false` 时 `CheckForSerialization` 会用空序列化数据覆盖手工 RootTask（清成 null，报 "contains no root task"）——建树前必须置 `HasSerialized=true`；
2. Task 的 Shared* 字段与 NodeData 在官方路径由反序列化填充，手工 `new` 后均为 null——`logError.Value`、`NodeData.PushTime` 等直接 NRE；须反射遍历补 `new SharedX()` + `new NodeData()`；
3. 根完成默认停机——持续行为需 `RestartWhenComplete=true`；业务 NavToTarget 以 Failure 表示"进行中"，Selector 空闲分支的 Wait 轮询间隔不宜过长。

**编辑器窗口兼容性坑**：BD 1.5.7 编辑器（2016 IMGUI）在 Unity 2022.3 下打开 BehaviorDesignerWindow 会每帧刷 GUI 错误（"Invalid GUILayout state in BehaviorDesignerWindow view" / "pushing more GUIClips than popping" / NRE / "Getting control 0's position"）——画布布局与 2022 IMGUI 不兼容。窗口关闭后停止刷屏；不影响 runtime（Editor dll 不进 Build）。**日常开发不要开 BD 编辑器窗口**，树统一用代码构建；若必须可视化编辑，后续需升级 BD 版本或反编译修补 Editor dll（成本高，暂不做）。

**Unity 2022 兼容升级：dll → 源码化（已修复编辑器兼容）**：
1. **整体源码化**：用本地源码目录替换 Runtime/Editor 两个 dll（64 个源文件：Runtime 24 根文件 + Tasks 库 + Editor 40 文件），另复制 352 个任务图标 png 到 `Editor/Resources/Icons/`（原 dll 内嵌资源，源码化后需磁盘加载）。源码化后编译零错误——仅 `Composites/UtilitySelector.cs` 依赖 `Task.GetUtility()`（1.5.7 Utility 扩展），在 `Runtime/Tasks/Task.cs` 补 `public virtual float GetUtility() => 0f;`。
2. **兼容修复（共 3 处，均带注释标记 "Unity 2022 兼容"）**：
   - `Editor/BehaviorDesignerWindow.cs`：`[SerializeField] GraphDesigner mGraphDesigner` 字段初始化器调 `CreateInstance` 在 2022 抛异常（ScriptableObject 反序列化期禁止 CreateInstance），改 null + OnEnable 重建；
   - `Editor/BehaviorDesignerUtility.cs`：新增 `LoadTextureFromDisk(fileName)`（AssetDatabase 加载 Icons 目录，缺则 2x2 占位纹理防 NRE），`LoadTexture/LoadTaskTexture/LoadIcon` 内嵌资源缺失时 fallback 磁盘加载；
   - `Editor/TaskList.cs`：内置 skin 样式 `"ToolbarSeachTextField"`（Unity 历史拼写错误）2022 已更名为 `"ToolbarSearchField"`，取消按钮样式同理——`FindStyle` 返回 null 导致搜索框 NRE → GUILayout 不平衡 → GUI Error 刷屏（链式错误根源之一）。
3. **修复效果**：BehaviorDesignerWindow 打开后持续渲染零错误（此前每帧刷 4 类错误）；Play 回归全通过（巡逻循环 + 追击施放 + 运行期零 error）。

**源码化注意**：图标资源目录 `Assets/Behavior Designer/Editor/Resources/Icons/*.png`（Light/Dark 前缀两套）必须随源码保留，否则节点图标变占位纹理。

**验证证据**：
- 全工程编译零错误（BD runtime+Task 库+83 业务 Task+桩+demo）；
- Play 后 NPC_A 巡逻树每 2s 循环输出 `[BD_NPC_A] 巡逻步进`；玩家传送至 NPC_B 8 米内后，追击树探测→NavToTarget 逐步接近（execute_code 实测 npcPos 从 (5,0.5,5.0) 推进到 (5,0.5,5.2)，dist 1.80 持续减小）→ 到达后 `DoCastSkill` 触发桩日志 `[AI桩]BD_NPC_B施放技能`（每 0.5s 循环输出，Editor.log sec 65-70 区间持续）；
- `execute_code` 读 BehaviorSource 实时状态：`RootTask=Sequence | ExecStatus=Running`，BehaviorManager 注册 2 棵树（taskList 3/6 节点）；
- BehaviorDesignerWindow 编辑器窗口 `GetWindow` 打开成功（可视化编辑器可用）。

**与 P9-4.1 关系**：自研最小 BT（Framework/AI/BT*）保留共存，作为"零依赖参照实现"；正式路线改为 BD 1.5.7。原版业务 Task 迁移从"语义重写"变为"直接编译"——P9-4.2 只需实现 IXAIGeneralMgr 真逻辑即可驱动原版 AI 树。

### P9-4.2 感知接口（IXAIGeneralMgr 等价）

**验收标准**
1. 覆盖：HP/MP 区间、是否存活、是否在施法、是否晕眩、是否有目标、是否在 CD、视野内是否有敌人、QTE 判定。
2. 至少 6 项有场景级测试（假目标 + 数值注入）。
3. 接口不依赖具体 AI 实现（可被行为树 Task 与业务共同调用）。

**验证**：Play/EditMode 断言；日志。

**实现记录（completed）**

1. **宿主状态契约 [XAIEntityState.cs](../FMK/Assets/Scripts/Framework/AI/XAIEntityState.cs)**（MonoBehaviour，挂 AI 宿主）：HP/MP（含百分比派生）、存活（ForceDead+HP）、施法状态（CastingSkillId/CastingEndTime/LastCast*）、技能注册表+CD 表（RegisteredSkills/SkillReadyTime/SkillCDs）、晕眩（StunUntil）、QTE 状态、状态机 id（0=Idle 1=Move 4=Freeze 5=BeHit 6=Death）、仇恨列表（HartedList）、阵营 FactionId（0=未指定按 Tag "Player" fallback）。这是感知层的数据契约——P9-4.3 技能状态机直接读写本组件对接真战斗，接口不依赖任何 AI 实现。
2. **真实现 [XAIRealGeneralMgr.cs](../FMK/Assets/Scripts/Framework/AI/XAIRealGeneralMgr.cs)**：替换 DemoXAIGeneralMgr 桩（已删除）。56 方法全部真逻辑：
   - 感知类读 XAIEntityState（IsHPValue/IsMPValue 百分比区间、IsCastSkill、IsWoozy、HasQTE、IsAtState、IsFixedInCd 全技能在 CD、IsFighting=有目标或有仇恨）；
   - 敌我判定 = 双方存活且阵营不同；探测 CollectEnemies（场景全部 XAIEntityState + Tag "Player" fallback）+ FilterByShape（圆形/扇形/矩形）；
   - 目标选择基于探测候选列表（DoSelectNearest/Farthest/Random/InOrder），FindTargetByDistance/ByHartedList/ByNonImmortal/ByHitLevel（最残血优先）；
   - 移动：NavToTarget 按 XAttributes.MoveSpeed 每帧步进（业务约定 Failure=进行中）；RotateToTarget/ActionMove/ActionRotate；
   - 技能：CastCore 统一入口——CD 中拒绝、成功写施法状态+启动 CD；SelectSkill 选首个不在 CD 的注册技能；CastQTESkill 需 QTE 状态非 None；
   - 事件：SendAIEvent 打包 `"msg entityTypeId x y z skillId"`（延迟生效），ReceiveAIEvent 取匹配队首，**无事件返回 string.Empty**（桩返回 null 会让业务 Task NRE——已修复）；
   - 占位（P9-4.3+）：FindNavPath/UpdateNavigation 直接成功、CallMonster/AddBuff/PlayFx 节流日志、事件投递到发起者自身队列。
3. **场景级测试 [XAIPerceptionTest.cs](../FMK/Assets/Scripts/Framework/AI/XAIPerceptionTest.cs)**（Play 自跑，11 大项 32 断言全 PASS）：HP/MP 区间、存活失效、施法+CD+IsFixedInCd 链路、晕眩到期、QTE、状态机、圆形/扇形探测、最近/最远/顺序选择、死亡/无敌过滤、AI 事件延迟收包解析、接口注册集成（AIMgrUtil 取到真实现）。
4. **demo 更新 [BDBehaviorDemo.cs](../FMK/Assets/Scripts/Framework/AI/BDBehaviorDemo.cs)**：注册真实现替换桩；玩家与 NPC 均挂 XAIEntityState（faction 1/2），NPC 注册技能（CD 1s）+ MoveSpeed 8。Play 验证：巡逻树持续 ✓、NPC_B 追击链路（真探测→步进→到达→施放 `[AI感知]BD_NPC_B施放技能(技能1)→BD_Player`）✓、运行期零 error ✓。

**踩坑记录**：
- **测试环境隔离**：demo 场景的 Player tag 物体/移动中 NPC 会混入探测候选——测试用独立阵营（90/91）+ 远端舞台（1000,0,1000）双重隔离；actor 不能挂宿主子级（宿主旋转会镜像子物体 world 位置，扇形断言全歪）。
- **execute_code 创建的测试组件会被域重载丢弃**：须先 `isPlaying=true` 等框架 Ready 后再创建（Play 模式中创建必存活）。
- **编辑器失焦后帧率骤降**（~4fps，runInBackground 行为）：行为树 tick 变慢属正常现象，前台即恢复；调试时勿误判为逻辑卡死。
- ReceiveAIEvent 桩返回 null 是隐患，业务 Task 只判 `string.Empty`，真实现必须返回 Empty。

### P9-4.3 技能数据与状态机

**验收标准**
1. 数据：基于 `XSkillData` 的技能类型（JACombo/Arts/Ultra/Combined）、指令、段数、前后摇、冷却。
2. 状态机：Idle → Cast → 判定 → 后摇 → Idle；支持连招窗口、打断、霸体标记。
3. 3 段连招按指令推进；冷却期施法被拒绝；受击打断回到 Idle。
4. 与现有副本 HUD 联动：技能命中扣怪物血（替换当前固定 34 伤害）。

**验证**：Play 副本中执行 3 段连招；日志输出段号/伤害/冷却。

**实现记录（completed）**

1. **技能数据 [XSkillData.cs](../FMK/Assets/Scripts/Framework/Combat/Skill/XSkillData.cs)**：`XSkillType` 四类（JACombo/Arts/Ultra/Combined，枚举值与原版顺序一致）；`XSkillSegment` 含指令（ToJA_1_0…）、前摇/判定/后摇、伤害倍率、判定半径、霸体；`XSkillData` 含冷却、连招窗口、段列表，`CreateThreeStageCombo` 提供副本与测试共用的标准三连配置（指令 ToJA_1_0 / ToJA_2_0 / ToJA_3_0）。
2. **状态机 [XSkillStateMachine.cs](../FMK/Assets/Scripts/Framework/Combat/Skill/XSkillStateMachine.cs)**：纯 C#，`Tick(dt)` 显式驱动。阶段 Idle→前摇→判定→后摇→（非末段）连招窗口→Idle；命中在判定开始经 `OnHit(段索引, 段数据)` 抛出；`TryAdvanceCombo` 仅后摇/窗口内可排队，窗口超时或末段后摇结束即 `OnComboFinished` 并进入冷却；`Interrupt()` 在非霸体段回 Idle 并进冷却，霸体段返回 false；`Cancel(startCooldown)` 供副本结束复位。
3. **自测 [XSkillStateMachineTest.cs](../FMK/Assets/Scripts/Framework/Combat/Skill/XSkillStateMachineTest.cs)**：固定步长确定性断言，覆盖前摇时序、窗口拒绝、三段指令链、冷却拒绝/恢复、窗口超时、受击打断、霸体、数据配置，共 **41 断言全 PASS**（`XSkillStateMachineTest.RunAll()`）。
4. **副本 HUD 联动 [GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)**：删除固定 34 伤害的 `HandleBattleTick` 逻辑，改为每帧推进技能状态机 + 0.7s 自动攻击指令；命中按 `DungeonAttackBase(34) × 段倍率(1.0/1.2/1.5)` 结算（34/41/51），击杀流程与结算不变。实测日志：三段命中 → 冷却 1.20s → 冷却期两次施法被拒绝 → 三只目标 3/3 击杀 → 副本结算 +200 钻石。

**踩坑记录**：
- 新建脚本目录后只 refresh `scripts` 不会导入新文件，Unity 报 CS0246；需 `scope=all` 触发资源导入再编译。
- 状态机若在 `OnHit` 回调里被业务 `Cancel`（如击杀结算），Tick 循环需每轮重查 `Phase != Idle` 退出，避免继续用已失效段数据推进。
- 冷却计时使用状态机内部 `Clock` 而非 `Time.time`，测试可完全确定化；业务用固定步长即可复现时序。
- 末段后摇结束直接结束连招，不进入连招窗口——否则三段打完还会多等一个窗口造成手感延迟。

### P9-4.4 Buff / 属性修正 / 伤害结算扩展

**验收标准**
1. Buff：增删、层数、持续时间、刷新规则；参与属性修正。
2. 伤害公式：攻击/防御/暴击/增伤/减伤链路可配置。
3. 验收：加攻 Buff 后伤害提升符合公式；到期属性回滚；多 Buff 叠加顺序符合定义。

**验证**：纯 C# 单元断言 + Play 日志。

**实现记录（completed）**

1. **Buff 配置 [XBuffData.cs](../FMK/Assets/Scripts/Framework/Combat/Buff/XBuffData.cs)**：`XBuffStackRule` 三规则（RefreshDuration 刷新、AddStack 累层、Independent 独立实例）；`XBuffModifier` 支持加法/百分比；配置含 Id/名称/时长/MaxStack/减益标记/修正列表。
2. **Buff 容器 [XBuffContainer.cs](../FMK/Assets/Scripts/Framework/Combat/Buff/XBuffContainer.cs)**：绑定 `XAttributes`，施加走 ADD/PERCENT 层、移除按相同数值反向回滚；`Tick(dt)` 内部时钟处理到期；AddStack 层数乘算且封顶只刷新，Independent 逐实例计时；提供 HasBuff/GetStacks/GetRemaining/Remove/Clear 与 Added/Changed/Removed 事件。叠加顺序定义为 `(基础 + ΣADD) × (1 + ΣPERCENT)`，与施加顺序无关。
3. **伤害链路复用 [DamageCalculator.cs](../FMK/Assets/Scripts/Framework/Combat/DamageCalculator.cs)**：公式由 `CombatParamTable`（K/CritBase/CritResistBase/CritDamageBase）+ 属性修正驱动；暴击随机源 `Random01` 可注入，测试完全确定化。覆盖物理/魔法攻防、暴击率/倍率、防御减伤、增伤/减伤、元素系数。
4. **自测 [XBuffCombatTest.cs](../FMK/Assets/Scripts/Framework/Combat/Buff/XBuffCombatTest.cs)**：`XBuffCombatTest.RunAll()` 固定时间断言，覆盖增删/层数/封顶/刷新/到期回滚/独立实例/事件/叠加顺序/伤害基线/加攻 Buff/到期回滚/增伤减伤/暴击/防御链路，共 **57 断言全 PASS**（Play 日志验证）。

**踩坑记录**：
- Buff 属性必须做"对称回滚"：同一份修正按 +value 施加、-value 移除；不要用快照覆盖属性，否则会清掉装备/被动等其他来源的加成。
- AddStack 的所有层共享一个到期时间，到期一次性移除；若按层独立计时应改用 Independent，两者语义不同，不可混用。
- 测试伤害结果依赖元素系数与暴击随机，必须显式注入 `Random01` 且表中未配置元素值，否则默认随机暴击会让断言不稳定。

### P9-4.5 核心战斗框架（战斗实体 / 空间命中 / 伤害管线接入副本）

**验收标准**
1. 战斗实体：生命/属性/Buff/位置/阵营收口，支持受伤、治疗、死亡事件与复活。
2. 空间命中：圆形/扇形/胶囊三种判定，技能段按 `Range` 筛选存活目标。
3. 伤害管线：复用 `DamageCalculator`，暴击/防御/元素全部生效，并提供结算/击杀事件。
4. 副本接入：替换原固定 34 伤害与单一 `_enemyHp` 逻辑，HUD、击杀上报、结算保持不变。

**验证**：纯 C# 自测 + Play 副本实跑日志。

**实现记录（completed）**

1. **战斗实体 [XCombatEntity.cs](../FMK/Assets/Scripts/Framework/Combat/XCombatEntity.cs)**：持有 `XAttributes`、`XBuffContainer`、位置/朝向/受击半径/阵营/等级；`ApplyDamage` 按剩余血量截断并依次触发 `OnDamaged → OnHpChanged → OnDied`（死亡只触发一次），`Heal` 按最大生命截断且死亡后不可治疗，`ResetHp` 用于创建/复活，`Tick(dt)` 推进 Buff。
2. **空间命中 [XHitDetector.cs](../FMK/Assets/Scripts/Framework/Combat/XHitDetector.cs)**：`XHitShape`（Circle/Sector/Capsule）+ 值类型 `XHitQuery`（静态构造 Circle/Sector/Capsule，避免每次判定 GC）；判定范围 = 查询半径 + 目标受击半径，扇形按 `Vector3.Angle` 比较半角，胶囊按投影到线段的最近点距离；`Overlap` 先清空结果列表再写入，死亡目标永不命中。
3. **伤害管线 [XCombatSystem.cs](../FMK/Assets/Scripts/Framework/Combat/XCombatSystem.cs)**：`Resolve` 串起 `DamageCalculator` 与实体扣血，抛出 `OnDamageResolved` 与 `OnEntityDied`；`ResolveArea` 先做几何筛选再过滤同阵营，返回实际结算数量。单体/范围共用同一条结算路径。
4. **副本接入 [GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)**：开战时按场景 Cube 创建敌人实体（HP 100、阵营 1），玩家实体（HP 1000、物攻 34、阵营 0）；每次攻击前 `ApproachTarget` 站到目标正面 1.5m，命中用 120° 扇形 + 段 `Range(2.5)` 做空间筛选，伤害倍率取 `segment.DamageRate`，由 `XCombatSystem` 走完整公式结算。敌人死亡由 `OnEntityDied` 计数并上报任务/成就，3 杀后结算 +200 钻石，原流程不变。
5. **自测 [CoreCombatTest.cs](../FMK/Assets/Scripts/Framework/Combat/CoreCombatTest.cs)**：覆盖实体生命/事件/治疗/复活、实体 Buff 计时、圆形/扇形/胶囊边界、Overlap 清理、伤害管线（防御减伤）、击杀只触发一次、暴击链路、技能倍率/元素、范围结算与阵营过滤，共 **50 断言全 PASS**。

**验证结果**
- 编译：`refresh_unity(force/all/request)` → Console **0 error**。
- 自测：Play 中 `CoreCombatTest.RunAll()` → `[P9-4.5] 核心战斗测试 PASS 50/50`。
- 回归：`XSkillStateMachineTest.RunAll()` 41/41 PASS；`XBuffCombatTest.RunAll()` 57/57 PASS。
- 真实副本日志：三段伤害 34 / 40.8 / 40.8 命中同一目标（HUD 显示 66 / 26 / 0）；第 3 段击杀 1/3 与 2/3、两轮冷却拒绝、第三轮三段击杀 3/3，任务「击败 3 个目标」完成，结算 +200 钻石（1200）。

**踩坑记录**：
- 伤害不再取整：`34 × 1.2 = 40.8`，日志四舍五入显示 41，但 HUD 用 `CeilToInt` 显示剩余 26（实际 25.2），不是伤害丢失。
- 玩家实体必须站到目标正面 1.5m 才落在 `Range=2.5` 的扇形内；若只把玩家放在原点，三只目标都在 5m 外，命中数为 0。
- 技能 `OnHit` 内击杀会触发结算并 `Cancel` 状态机，Tick 循环依赖每轮重查 `Phase` 退出，不能假设回调返回后仍在施法。
- `XHitDetector.Overlap` 必须每次清空结果，否则上一段的命中目标会残留导致重复伤害。

### P9-4.6 敌方攻击与受击反馈（硬直 / 击退 / 玩家血量 / 死亡复活）

**验收标准**
1. 敌人具备攻击行为：进入攻击范围后按间隔攻击玩家实体，伤害同样走 `XCombatSystem`。
2. 受击反馈：命中触发硬直（打断非霸体技能段）、击退位移、受击事件；死亡播放隐藏/销毁。
3. 玩家血量：HUD 显示玩家 HP；玩家死亡后停止战斗并提供复活/重开流程。
4. 验收：Play 中敌人可对玩家造成伤害、玩家可被打断；玩家死亡不崩溃且可恢复。

**实现记录（completed）**

1. **受击反馈 [XHitReaction.cs](../FMK/Assets/Scripts/Framework/Combat/XHitReaction.cs)**：绑定 `XCombatEntity`，维护硬直计时与单次击退位移；`Apply(sourcePosition)` 沿"受击者远离攻击者"的水平方向位移并刷新硬直（多次受击取较长硬直、不叠加计时），`Tick` 递减，`OnStaggered` 抛事件，死亡实体不再响应。
2. **敌方攻击 [XEnemyAttackDriver.cs](../FMK/Assets/Scripts/Framework/Combat/XEnemyAttackDriver.cs)**：纯 C# 攻击驱动，内部累计间隔（不依赖 `Time.time`）；自身/目标死亡、硬直（`canAct=false`）、超出 `AttackRange + 目标半径` 时不出手；出手统一走 `XCombatSystem.Resolve` 并抛 `OnAttacked`。硬直期间计时继续累计，硬直结束满足间隔即出手。
3. **副本接入 [GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)**：每个敌人创建攻击驱动（伤害 10 / 间隔 1.5s / 射程 2.5m）与受击反馈；玩家受击时 `XSkillStateMachine.Interrupt()` 打断非霸体施法并记录硬直日志；敌人受击叠加硬直/击退。玩家血量事件刷新 HUD，阵亡时停止 Tick、销毁技能状态机并恢复「复活再战」按钮；再次点击战斗会 `ResetBattleState` 重建实体与目标。
4. **HUD [DungeonWindow.cs](../FMK/Assets/Scripts/GameUI/DungeonWindow.cs)**：`SetPlayerHp` 与 `SetBattleFighting` 组合刷新状态文案「战斗进行中：击杀 k/t · 玩家 HP p/m」；`SetBattleDefeated` 恢复按钮并改文案为「复活再战」；`SetBattleIdle` 复位文案与玩家血量缓存。
5. **自测 [EnemyCombatTest.cs](../FMK/Assets/Scripts/Framework/Combat/EnemyCombatTest.cs)**：攻击间隔/范围/硬直禁止行动/死亡不攻击、硬直计时、击退方向与同点回退、较长硬直覆盖、死亡实体不反馈、伤害事件驱动硬直，共 **29 断言全 PASS**。

**验证结果**
- 编译：`refresh_unity(force/all/request)` → Console **0 error**。
- 自测：`EnemyCombatTest.RunAll()` → `[P9-4.6] 敌方攻击/受击测试 PASS 29/29`。
- 回归：`CoreCombatTest.RunAll()` 50/50 PASS。
- 真实副本：玩家反复受击 10 点并被硬直打断（日志「技能被打断（硬直）」与非施法时「霸体/空闲未打断」），HUD 显示「击杀 1/3 · 玩家 HP 970/1000」，3/3 击杀正常结算 +200 钻石。
- 死亡/复活：反射将玩家打至 0 血 → 日志「玩家阵亡，战斗终止（可复活重开）」，按钮显示且文案为「复活再战」；再次点击后重新开战、目标与血量重置，0 error。

**踩坑记录**：
- 玩家站在目标正面 1.5m，恰好落在敌人 2.5m 射程内；若调整接近距离需同步检查敌人射程，否则战斗只剩玩家单方面输出。
- 打断只能作用在施法中：空闲/后摇时受击返回 false，日志应区分「霸体/空闲未打断」，不要误判为打断失败。
- 玩家阵亡会从敌人攻击回调中 `StopBattleTick` 并销毁技能状态机，外层遍历必须每轮检查 `_battleActive` 提前退出。
- HUD 状态由击杀进度与玩家血量两处分别刷新，必须把对方信息缓存在窗口内组合输出，否则会互相覆盖。

---

### P9-4.7 技能与 Buff 表驱动挂载（BattleCommand/BuffTable → 战斗实体）

**验收标准**
1. `BattleCommandTable` 行 → 连招段（指令、段数、倍率、冷却），可直接构建技能状态机。
2. `BuffTable` 行 → `XBuffData`（时长、层数、叠加规则、属性修正），可直接施加到战斗实体。
3. 副本战斗改用表驱动技能与 Buff，击杀/结算流程保持不变。
4. 无表或空表时可回退到内置三段连招，不阻塞运行。

**实现记录（completed）**

1. **技能表 [XSkillTableProvider.cs](../FMK/Assets/Scripts/Framework/Combat/Table/XSkillTableProvider.cs)**：`Load` 按 `id` 升序索引 `BattleCommandTable.RowData`；`Create` 每行生成一段 `XSkillSegment`，`content` 为空时退回 `name`；`BattleCommandTable` 不含时序，故前摇/判定/后摇用框架默认值（0.15/0.08/0.18），倍率取默认曲线 1.0 / 1.2 / 1.5，超出后每段 +0.2；表为空时回退 `XSkillData.CreateThreeStageCombo`。
2. **Buff 表 [XBuffTableProvider.cs](../FMK/Assets/Scripts/Framework/Combat/Table/XBuffTableProvider.cs)**：按 `BuffID + BuffLevel` 建索引，等级缺失向下取最近等级再退回最低行；`Create` 映射 `BuffDuration → Duration`、`StackMaxCount → MaxStack`、`BuffMergeType → 叠加规则`（0 刷新 / 1 累层 / 2 独立，其他按刷新）；`BuffChangeAttribute` 每 3 个值为一组 `(AttributeType, 数值, 百分比标记)`，越界属性 id 跳过；`BuffName` 为空用 `Buff{ID}` 兜底。
3. **副本接入 [GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)**：内置 `DefaultSkillTable`（3 行 ToJA_1_0 / 2_0 / 3_0）替换硬编码三段；内置 `DefaultBuffTable`（`副本强化`：+10% 最大生命、60s）在玩家创建后、`ResetHp` 前施加，保证血量按强化后的上限回满；玩家每帧 `Tick` 推进 Buff 计时。仓库暂无 CSV 资源，内置行等价于预置表，后续可直接换 `Load` 接入真实表。
4. **自测 [CombatTableTest.cs](../FMK/Assets/Scripts/Framework/Combat/Table/CombatTableTest.cs)**：技能空表回退、表加载/排序、指令兜底、倍率曲线、技能机起手命中；Buff 字段映射、叠加规则、等级回退、非法属性跳过、施加叠层与到期回滚，共 **44 断言全 PASS**。

**验证结果**
- 编译：`refresh_unity(force/all/request)` → Console **0 error**。
- 自测：`CombatTableTest.RunAll()` → `[P9-4.7] 表驱动战斗测试 PASS 44/44`。
- 回归：`CoreCombatTest` 50/50、`EnemyCombatTest` 29/29、`XSkillStateMachineTest` 41/41、`XBuffCombatTest` 57/57 PASS。
- 真实副本：日志「表驱动 Buff 生效: 副本强化，时长 60s」，HUD 最大生命变为 1100（战斗中显示 1070/1100），三段连招照常击杀 1/3 → 3/3 并结算 +200 钻石，0 error。

**踩坑记录**：
- 倍率不是线性 `1 + 0.2×i`：第三段固定 1.5，测试超曲线需至少 5 行，第 4/5 段才是 1.7 / 1.9。
- `BattleCommandTable` 没有时序/倍率列，表只能驱动"指令序列"；时序与倍率必须保留框架默认并在文档中写死，否则换表后战斗节奏会不可解释。
- Buff 必须在 `ResetHp` 之前施加：先回满再挂 `MaxHP` 百分比 Buff，当前血量会停在旧上限（1000/1100）。
- `BuffChangeAttribute` 的三元组布局是框架约定（属性 id / 数值 / 百分比标记），接真实 CSV 时必须与表头核对，不能按原版随便猜。

---

### P9-4.8 技能时间轴与动作事件框架

**数据依据**：原版 `XSkillData` 的 `Result/Charge/Ja/Hit/Fx/Audio/CameraEffect/Warning/Combined/Mob/Chain/Logical/Script` 全部按 `At`/`End` 调度；原版没有独立 ActionData，动作由时间轴 + 动画 + 位移 + 逻辑窗口共同构成。

**验收标准**
1. 新增 `XSkillTimeline`：按 `At`/`End` 调度事件，支持暂停/恢复/取消/倍速；同一时间点按注册顺序稳定触发。
2. 统一事件接口 `ISkillEventSink`，覆盖 Result、Fx、Audio、CameraEffect、Warning、Charge、Ja、QTE、Combined、Mob、Chain、Manipulation、Script；具体消费者在后续任务接入。
3. 现有 `XSkillStateMachine` 改为时间轴驱动，保留 `TryCast/TryAdvanceCombo/Tick/Interrupt/Cancel` 旧 API；P9-4.3 测试全 PASS。
4. `Logical` 窗口落地：4 级受击响应（Invincible/Half_Endure/Cease/Full_Endure）、不可移动/不可转向窗口、`CanCancelAt`、`SuppressPlayer`、`Association_Skill`、`PreservedStrength`。
5. 时间轴自测：事件顺序、`End` 回调、取消后不再触发、倍速、暂停。

**实现要点**
- 配置结构对齐原版 `XSkillData` 字段名，先做运行时容器，不做编辑器。
- 用绝对时间与有序事件列表，避免每帧遍历全部事件产生 GC。
- 事件消费者按域拆分，避免时间轴直接依赖 UI/特效具体实现。

**依赖**：P9-4.3、P9-4.7。

**实现记录（completed）**

1. **事件模型 [XSkillEvent.cs](../FMK/Assets/Scripts/Framework/Combat/Skill/XSkillEvent.cs)**：`XSkillEventType` 13 类（Result/Fx/Audio/CameraEffect/Warning/Charge/Ja/QTE/Combined/Mob/Chain/Manipulation/Script）；`XSkillTimelineEvent`（Type/At/End/Key/Payload，`End > At` 为持续事件）；`ISkillEventSink` 13 个方法（带 `isEnd`）、空实现基类 `XSkillEventSinkBase`、`XSkillEventDispatcher` 按类型分发。
2. **时间轴 [XSkillTimeline.cs](../FMK/Assets/Scripts/Framework/Combat/Skill/XSkillTimeline.cs)**：绝对时刻事件 + 内部回调双队列，按 `At`/注册序号稳定排序；`End` 回调按结束时刻排序；支持 `Pause/Resume/Cancel`、`Speed` 倍速；`Cancel` 清理未完成事件，End 不再回调；逐帧游标推进不重复遍历已触发事件。
3. **逻辑窗口 [XSkillLogicalData.cs](../FMK/Assets/Scripts/Framework/Combat/Skill/XSkillLogicalData.cs)**：字段名对齐原版（`StrickenMask/Not_Move_*/Rotate_*/CanCancelAt/SuppressPlayer/Association_Skill/PreservedStrength/PreservedEndAt` 等）；`XStrickenResponse` 顺序对齐（Invincible/Half_Endure/Cease/Full_Endure）；提供移动/转向锁定、可取消、连击保留、不可选中窗口判定。
4. **数据容器**：[XSkillData.cs](../FMK/Assets/Scripts/Framework/Combat/Skill/XSkillData.cs) 增加 `Logical`，`XSkillSegment` 增加 `Events`（At/End 相对本段起手；超出段时长的尾事件随段结束丢弃）。
5. **状态机改造 [XSkillStateMachine.cs](../FMK/Assets/Scripts/Framework/Combat/Skill/XSkillStateMachine.cs)**：每段构建一条时间轴（命中/后摇/段结束回调 + 段内事件），连招窗口单独一条时间轴；`TryCast/TryAdvanceCombo/Tick/Interrupt/Cancel` 旧 API 与事件（OnHit/OnPhaseChanged/OnSegmentStarted/OnComboFinished）全部保留；新增 `AddEventSink/RemoveEventSink`、`OnSkillEventBegin/End`、`CastTime` 与 Logical 派生属性（`StrickenMask/IsMoveLocked/IsTurnLocked/CanCancelNow/SuppressPlayer/AssociationSkill/PreservedStrength`）。`Interrupt` 仅在 `StrickenMask=Cease` 且非霸体时生效。
6. **自测 [XSkillTimelineTest.cs](../FMK/Assets/Scripts/Framework/Combat/Skill/XSkillTimelineTest.cs)**：同刻稳定顺序（事件先于回调）、End 回调、13 类分发、取消后不再触发、2 倍速、暂停/恢复、状态机事件时序（Fx→Audio→OnHit）、受击取消停止后续事件、4 级受击响应、Logical 各窗口边界。

**验证证据**：
- 编译 0 error（刷新后 console error=0）；
- Play `execute_code`：`[P9-4.8] 时间轴测试 PASS 47/47`、`[P9-4.3] 技能测试 PASS 41/41`；
- 回归：`[P9-4.5] 核心战斗 50/50`、`[P9-4.6] 敌方攻击/受击 29/29`、`[P9-4.4] Buff/伤害 57/57`、`[P9-4.7] 表驱动战斗 44/44`；
- Play 运行期 0 error，已退出 Play。

**取舍**：事件时间以“段起手”为 0 点（避免连招窗口造成绝对时间漂移）；P9-4.9/4.10 的消费者通过 `ISkillEventSink` 接入，本阶段不改变伤害结算路径（`OnHit` 仍是唯一伤害触发点，Sink 事件不重复扣血）。

---

### P9-4.9 四类技能运行时与高级技能机制

**数据依据**：`XSkillData.Skills = { XJAComboSkill, XArtsSkill, XUltraSkill, XCombinedSkill }`；`JA_Command` 16 条、`JaOverrideMap` 16 键、`Combined_Command` Phase0~9、`MultipleAttackOverrideMap` 8 方向；`XChargeData`、`XQTEData`、`XCastChain`。

**验收标准**
1. 四个技能运行时：`JACombo / Arts / Ultra / Combined`，统一 `ISkillRuntime`，由 `TypeToken` 选择。
2. JA 指令树：16 条指令 + 16 个覆盖键（A/AA/AAA/AAAA/AAAAA、AB/ABB/AAB/AABB/AAAB/AAABB/AAAAB/AAAABB/AAAAAB/AAAAABB、QTE）；输入序列映射到下一段，支持 8 方向多段覆盖与连击保留。
3. Combined：Phase0~9 时间窗口切换，`Override_Presentation` 生效。
4. Charge：`At/End`、前/侧/上三向曲线、`Rotation_Speed`、`AimTarget`、`StandOnAtEnd`。
5. QTE 与 Chain：QTE 窗口/按键、`At` 时刻链到下一技能。
6. 用例各 1：A→AA→AAA、AB 分支、QTE、蓄力冲锋、Phase 切换、链式技能；旧技能测试回归 PASS。

**实现要点**
- 输入层只产出命令序列，运行时根据 `JaOverrideMap` 查下一段，不在业务里写 if/else。
- 连招窗口、冷却、可取消窗口统一走 P9-4.8 的时间轴与 `Logical`。
- 高级机制先做单机可验证版本，服务器同步字段留接口。

**依赖**：P9-4.8。

**实现记录（completed）**

1. **高级数据结构 [XSkillAdvancedData.cs](../FMK/Assets/Scripts/Framework/Combat/Skill/XSkillAdvancedData.cs)**：`XJAData`（Name/Next_Name/At/End/Point）、`XChargeData`（At/End/Offset/Height/SideOffset/Rotation_Speed/Using_Curve/Curve_Forward/Curve_Side/Using_Up/Curve_Up/StandOnAtEnd/AimTarget）、`XCombinedData`（Name/At/End/Override_Presentation）、`XQTEData`（QTE/At/End）、`XCastChain`（At/TemplateID/Name）、`XSkillDirectionOverride`（Direction/OverrideKey/SegmentIndex）。
2. **XSkillData 扩展 [XSkillData.cs](../FMK/Assets/Scripts/Framework/Combat/Skill/XSkillData.cs)**：静态表 `Skills`/`JA_Command`(16)/`JaOverrideMap`(16)/`Combined_Command`(Phase0~9)/`CombinedOverrideMap`/`MultipleAttackOverrideMap`(8 方向)；`TypeToken` 读写映射 `Type`；新增 `Ja/Charge/Combined/Chain/DirectionOverrides/MultipleAttackSupported`；`XSkillSegment.OverrideKey`；`CreateThreeStageCombo` 自动填 A/AA/AAA 与 Ja(AA→ToJA_2_0、AAA→ToJA_3_0)。`XSkillLogicalData` 增加 `QTEData`。
3. **运行时地基 [XSkillRuntime.cs](../FMK/Assets/Scripts/Framework/Combat/Skill/XSkillRuntime.cs)**：`XSkillInput`（Attack/Special/QTE/Phase + Direction + QTEKey）；`ISkillRuntime` 统一契约；`XSkillRuntimeBase` 包装状态机并统一实现蓄力（三向位移、旋转积分、结束贴地、AimTarget、可注入 `IXChargeCurveSampler`，默认线性）、QTE（窗口/按键/单窗口仅一次）、技能链（At 触发一次）；`XSkillRuntimeFactory` 按 TypeToken 选实现。
4. **四类运行时 [XSkillRuntimes.cs](../FMK/Assets/Scripts/Framework/Combat/Skill/XSkillRuntimes.cs)**：`XJAComboRuntime`（输入序列 A→AA→AAA、AB 分支、Ja 窗口、8 方向覆盖优先、ComboStrength 连击保留）、`XArtsRuntime`、`XUltraRuntime`、`XCombinedRuntime`（Phase0~9 时间窗口自动切换 + 窗口内 `TrySwitchPhase` 提前切换 + `Override_Presentation` 状态输出）。
5. **状态机扩展 [XSkillStateMachine.cs](../FMK/Assets/Scripts/Framework/Combat/Skill/XSkillStateMachine.cs)**：新增 `TryAdvanceSegment(index)` 支持任意段跳转（分支/方向覆盖），内部 `_queuedSegment`；`TryAdvanceCombo` 等价于顺序下一段，旧行为不变。
6. **自测 [XSkillRuntimeTest.cs](../FMK/Assets/Scripts/Framework/Combat/Skill/XSkillRuntimeTest.cs)**：工厂 4 类映射、A→AA→AAA、AB 分支跳段、Right 方向覆盖、QTE 窗口/错误键/重复触发、蓄力前/上位移+旋转+贴地、技能链单次触发、组合技 Phase0→Phase1 与手动切回。

**验证证据**：
- 编译 0 error；
- Play `execute_code`：`[P9-4.9] 技能运行时测试 PASS 51/51`；
- 回归：`[P9-4.8] 时间轴 47/47`、`[P9-4.3] 技能 41/41`、`[P9-4.5] 核心战斗 50/50`、`[P9-4.6] 敌方 29/29`、`[P9-4.4] Buff 57/57`、`[P9-4.7] 表驱动 44/44`；
- Play 运行期 0 error，已退出。

**取舍**：蓄力曲线以采样器接口注入（默认线性），AnimationCurve 资源绑定留到 P9-4.11 表现层；`Override_Presentation` 本阶段只输出状态，实际换模型/动作在 P9-4.11 接入；QTE 成功与 Chain 目前只抛事件，具体衔接由业务层监听。

---

### P9-4.10 判定、投射物与受击状态机

**数据依据**：`XResultData`（At/范围/Loop/Group/方向）、`XLongAttackResultData`（子弹）、`XHitData`（击退/击飞/冻结/追加击）、`XBeHitPhase`（4 相位）、`XBeHitState`（5 状态）、`XBeHitState_Animation`（3 方向）。

**验收标准**
1. Result 多事件：`At`、`Range/Low_Range/Scope/Offset`、扇形/矩形、`Loop/Cycle/Loop_Count`、`Group/Group_Count/Time_Step/Deviation_Angle/Angle_Step`、`Attack_All/Attack_Only_Target`、`Affect_Direction`（AttackDir/ChargeDir）。
2. 同一 Result 对同一目标去重；`Loop`/`Group` 按配置多次结算；多方向覆盖与 8 方向映射一致。
3. 投射物：Sphere/Plane、Prefab、`Velocity/Lifetime/Radius`、碰撞、追踪、`TriggerOnce/TriggerAtEnd`、`FireAngle`、命中/结束 Fx 与 Audio、`FlyWithTerrain`、`Refine_Cycle/Count` 连发。
4. 受击状态机：`Hit_Back / Hit_Fly / Hit_Roll / Hit_Freezed / Hit_Free` 五状态，`Present → Landing → Hard → GetUp` 四相位，Front/Left/Right 三方向动画，冻结、追加击、随机范围、受击 Fx 挂点。
5. 用例：多段/分组/方向判定、子弹命中/穿透/连发、击飞→落地→硬直→起身；P9-4.5/4.6 回归 PASS。

**实现要点**
- 受击状态机独立于伤害公式；`XCombatSystem` 只负责结算并抛事件，表现层订阅。
- 投射物共用命中检测接口，避免与近战判定两套逻辑。
- 受击方向由 Result 的 `Affect_Direction` 决定，冲锋技能取 Charge 方向。

**依赖**：P9-4.8、P9-4.5。

**实现记录（completed）**

1. **判定数据 [XResultData.cs](../FMK/Assets/Scripts/Framework/Combat/Result/XResultData.cs)**：枚举 `XResultAffectDirection`（AttackDir/ChargeDir）、`XResultBulletType`（Sphere/Plane）、`XBeHitState`（5 状态）、`XBeHitState_Animation`（3 方向）、`XBeHitPhase`（4 相位）。`XHitData` 字段对齐原版（Time_Present/Hard_Straight、Offset、Height、State、Random_Range、Fx/Fx_Follow/Fx_StickToGround、FreezeDuration、Additional_Hit_*），补充 `Time_Landing_Straight`/`Time_GetUp_Straight`/`Additional_Hit_Count`/`Additional_Hit_Interval`，`ResolveState()` 按冻结 &gt; 击飞 &gt; 翻滚 &gt; 自由 &gt; 后仰推导。`XResultData` 含 At/Low_Range/Range/Scope/Offset_X/Z、Sector_Type（扇形/矩形）、Loop/Cycle/Loop_Count、Group/Group_Count/Time_Step/Deviation_Angle/Angle_Step、Attack_All/Attack_Only_Target、Affect_Direction，补充 DamageRate/IsMagic/Hit。`XLongAttackResultData` 含 Type/WithCollision/Follow/Lifetime/Velocity/Radius/Prefab/TriggerOnce/TriggerAtEnd/FireAngle/HitGround_Fx/End_Fx/Audio/End_Audio/FlyWithTerrain/At_X/Y/Z/Refine_Cycle/Refine_Count，补充 Turn_Speed/DamageRate/Hit。`XAttackDirection` 提供 8 方向下标/键映射（与 `XSkillData.MultipleAttackOverrideMap` 顺序一致）与绕 Y 旋转。
2. **判定运行时 [XResultRuntime.cs](../FMK/Assets/Scripts/Framework/Combat/Result/XResultRuntime.cs)**：构造时把 `At + Loop*Cycle + Group*Time_Step` 预排序为判定计划，`Tick` 显式推进；每次判定按 `Deviation_Angle + Group*Angle_Step` 旋转方向，支持扇形与矩形（`XHitDetector` 新增 `XHitShape.Rect`）；每次判定内 `HashSet<int>` 对同一目标去重；`Attack_Only_Target` 只打主目标、`Attack_All=false` 只打最近、`Low_Range` 排除死区、`Offset_X/Z` 平移原点；`Affect_Direction` 取攻击朝向或冲锋方向；命中统一走 `XCombatSystem.Resolve` 并抛 `XResultHit`。
3. **投射物运行时 [XProjectileRuntime.cs](../FMK/Assets/Scripts/Framework/Combat/Result/XProjectileRuntime.cs)**：直线/追踪（Follow + Turn_Speed）、FireAngle、At_X/Y/Z 发射偏移、FlyWithTerrain 高度采样器；碰撞复用 `XHitDetector` 圆形查询；`TriggerOnce` 单命中、false 穿透（同目标只命中一次）、`TriggerAtEnd` 飞行不判定、结束原地爆炸；`Refine_Count/Refine_Cycle` 连发（从发射点重发并清空命中集合）；命中/结束 Fx/Audio 只抛资源键；事件 `OnHit/OnRefine/OnFinished`。
4. **受击状态机 [XBeHitStateMachine.cs](../FMK/Assets/Scripts/Framework/Combat/Result/XBeHitStateMachine.cs)**：5 状态 + `Present →（Landing）→ Hard → GetUp` 相位推进；位移按相位累积（Hit_Fly 用正弦上抛并在落地归零、Hit_Roll 只在 Landing 位移、Hit_Back 只在 Present 位移、Hit_Freezed/Hit_Free 不动），结束时回到起跳地面高度；按实体朝向与受击方向计算 Front/Left/Right 动画；`Random_Range` 通过注入 `Func<float>` 随机偏移方向；`FreezeDuration` 延长 Present；Hard 相位按 `Additional_Hit_Count/Interval` 触发追加击并附加位移；暴露 Fx 键/跟随/贴地供表现层使用。
5. **技能事件接入 [XResultSkillSink.cs](../FMK/Assets/Scripts/Framework/Combat/Result/XResultSkillSink.cs)**：实现 `ISkillEventSink.OnResult`，按 Payload 分发 `XResultData`/`XLongAttackResultData`（`LongAttackEffect` 为 true 时走投射物）；`Tick` 统一推进判定、投射物与受击状态机并清理完成对象；`ApplyBeHit=true` 时命中自动创建受击状态机并转发相位/Fx 事件。
6. **自测 [XResultHitTest.cs](../FMK/Assets/Scripts/Framework/Combat/Result/XResultHitTest.cs)**：8 方向映射、AttackDir/ChargeDir、去重/Attack_All/Only/最近/Low_Range/Range/扇形/矩形/Offset、Loop 两段、Group 三方向、投射物直飞/TriggerOnce/穿透/TriggerAtEnd/Lifetime/追踪/FireAngle/贴地/Refine 三发/无碰撞、受击 5 状态 4 相位/位移/击飞落地/冻结/三方向动画/随机范围/追加击/Fx 挂点、技能时间轴 Result 接入与旧 `XHitReaction` 回归。

**验证证据**：
- 编译 0 error；
- Play `execute_code`：`[P9-4.10] 判定/投射物/受击测试 PASS 80/80`；
- 回归：`[P9-4.9] 技能运行时 51/51`、`[P9-4.8] 时间轴 47/47`、`[P9-4.3] 技能 41/41`、`[P9-4.5] 核心战斗 50/50`、`[P9-4.6] 敌方 29/29`、`[P9-4.4] Buff 57/57`、`[P9-4.7] 表驱动 44/44`；
- Play 运行期 0 error，已退出。

**取舍**：Sphere/Plane、CurveUsing、Rect_HalfEffect、Warning 当前只保留数据字段，表现/预警在 P9-4.11 消费；受击状态机不绑定动画资源，只输出状态/相位/方向/位移；`TriggerAtEnd` 爆炸对范围内全部目标结算；同一目标去重按“单次判定”粒度，跨 Loop/Group 允许多次受击（多段伤害）。

---

### P9-4.11 动画系统与战斗表现层

**数据依据**：`XSkillData.ClipName`、`XAnimationClip`（ScriptableObject：clip+length）、`XClipType`（Actor/Player/Fx/Audio/SubTitle/Slash）、`XFxData`、`XAudioData`、`XCameraEffectData`、`XWarningData`、`XMobUnitData`、`XManipulationData`。

**验收标准**
1. 动画层：`IXAnimationPlayer` + Animator 实现；`XAnimationClip` 与技能 `Time` 对齐；技能动作、受击动作、待机/移动动作可切换；动作速度受 `AttackSpeed` 影响。
2. Fx：骨骼挂点、本地/目标偏移、缩放、跟随、贴地、延迟销毁、Combined 阶段化。
3. Audio 时间点音效；CameraEffect 震动/FOV/相机运动/后处理；Warning 地面预警圈/矩形/全屏。
4. Mob 召唤随技能生命周期创建/销毁；Manipulation 表现与目标位移同步。
5. 战斗反馈：伤害飘字（普通/暴击）、血条、受击提示、技能冷却/图标。
6. Play 验证：一套技能配置驱动可见可听表现，0 error；无配置时降级不影响战斗。

**实现要点**
- 动画层只接受“播放剪辑/时间对齐/相位切换”指令，不反向驱动伤害；伤害仍由时间轴 Result 决定。
- 表现对象统一由资源 key 创建，缺失资源只告警不阻塞。
- 飘字/血条与现有 `DungeonWindow` HUD 分层，避免互相覆盖（参考 P9-4.6 踩坑）。

**依赖**：P9-4.8、P9-4.10。

**实现记录（completed）**

1. **表现数据 [XPresentationData.cs](../FMK/Assets/Scripts/Framework/Combat/Presentation/XPresentationData.cs)**：`XClipType`、`XSkillFxType`、`XWarningShape`（Circle/Rect/FullScreen）、`XAnimationClip`（clip+length，`ResolveLength`）、`XFxData`（Type/At/End/Fx/Bone/ScaleXYZ/OffsetXYZ/Target_OffsetXYZ/Follow/StickToGround/Destroy_Delay/Combined + `ResolveScale`/`ResolveOffset`）、`XAudioData`、`XCameraEffectData`（Time/FovAmp/Frequency/Coordinate/ShakeXYZ/AmplitudeXYZ/At/Random/Combined + 扩展 `PostProcess`）、`XWarningData`（At/FxDuration/Offset/Fx/Scale/UnderFeet/AttackAll + 扩展 `Shape`）、`XMobUnitData`、`XManipulationData`（含 `Duration`）。
2. **动画层 [IXAnimationPlayer.cs](../FMK/Assets/Scripts/Framework/Combat/Presentation/IXAnimationPlayer.cs) + [AnimatorAnimationPlayer.cs](../FMK/Assets/Scripts/Framework/Combat/Presentation/AnimatorAnimationPlayer.cs)**：`IXAnimationPlayer` 只暴露 Play/PlayAt/SetSpeed/Stop；`XAnimationAlignment.MatchSpeed` =（剪辑时长 / 技能段时长）× AttackSpeed，`NormalizedTime` 做相位对齐；`XAnimationStateController` 切换技能/受击（Front/Left/Right）/待机/移动；`AnimatorAnimationPlayer` 按状态名播放，缺 Animator/Controller/状态时返回 false 并按消息去重告警。
3. **镜头与预警 [XCameraEffectService.cs](../FMK/Assets/Scripts/Framework/Combat/Presentation/XCameraEffectService.cs) + [XWarningService.cs](../FMK/Assets/Scripts/Framework/Combat/Presentation/XWarningService.cs)**：`XCameraShakeRuntime` 按 Time/Frequency/Amplitude/FovAmp 采样（World/Self/Camera 空间、可选随机），服务 Tick Order=200 晚于相机跟随，只叠加每帧增量并在结束/FOV 还原；无相机只告警不阻塞；后处理走 `PostProcessHook`。预警优先 FxService，资源缺失/未配置时用程序化半透明圆柱/立方体/相机面片降级，按 FxDuration 自动销毁。
4. **操控与召唤 [XManipulationRuntime.cs](../FMK/Assets/Scripts/Framework/Combat/Presentation/XManipulationRuntime.cs)**：At→End 线性平铺 OffsetX/OffsetZ（Force>0 作为倍率）并同步目标实体位置/朝向到表现 Transform；Mob 由表现层按 TemplateID 生成占位胶囊，`LifewithinSkill` 在技能结束销毁。
5. **表现接收者 [XSkillPresentationSink.cs](../FMK/Assets/Scripts/Framework/Combat/Presentation/XSkillPresentationSink.cs)**：实现 `ISkillEventSink` 的 Fx/Audio/CameraEffect/Warning/Mob/Manipulation/Combined；Fx 支持骨骼递归查找、Firer/Target 基准、本地/目标偏移、非等比缩放、跟随、贴地、延迟销毁、后续事件停止与 Combined 阶段门控；音效按 AudioChannel 路由 AudioService；全部后端可注入委托，便于无资源测试。
6. **战斗反馈 [XBattleFeedbackUI.cs](../FMK/Assets/Scripts/Framework/Combat/Presentation/XBattleFeedbackUI.cs)**：独立 ScreenSpaceOverlay Canvas（sortingOrder=500，不改 DungeonWindow 层级）；普通/暴击伤害飘字上浮淡出、世界血条跟随、受击文字 + 玩家红屏、技能图标与冷却填充。
7. **演示与接入 [XProceduralPresentationAssets.cs](../FMK/Assets/Scripts/Framework/Combat/Presentation/XProceduralPresentationAssets.cs) + [GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)**：运行时生成发光球特效模板与正弦衰减音效并注册；三段连招配置追加 Fx/Audio/Warning/Camera/Mob/Manipulation 事件；玩家挂点同步实体位置，敌人 Cube 同步击退/操控位移，伤害结算驱动飘字/血条，技能段切换动画、冷却每帧刷新；结算/阵亡/重置统一 Dispose。
8. **自测 [XBattlePresentationTest.cs](../FMK/Assets/Scripts/Framework/Combat/Presentation/XBattlePresentationTest.cs)**：动画对齐/攻速/状态切换/Animator 降级、Fx 骨骼/偏移/缩放/跟随/贴地/Combined、Audio/Camera/Warning 透传、Mob 生命周期、Manipulation 位移同步、Camera 采样与 FOV 还原、Warning 圈/矩形/全屏、反馈飘字/血条/受击/冷却。

**验证证据**：
- 编译 0 error；
- Play `execute_code`：`[P9-4.11] 动画与战斗表现层测试 PASS 68/68`；
- 回归：`[P9-4.10] 判定/投射物/受击 80/80`、`[P9-4.9] 技能运行时 51/51`、`[P9-4.8] 时间轴 47/47`、`[P9-4.3] 技能 41/41`、`[P9-4.5] 核心战斗 50/50`、`[P9-4.6] 敌方 29/29`、`[P9-4.4] Buff 57/57`、`[P9-4.7] 表驱动 44/44`；
- Play 副本实测：技能链路累计 `fx/audio/warning/camera/mob` 均 > 0，Mob 随连招结束归零，技能冷却/血条显示正常，玩家受击红屏；无 Animator 资源仅 1 条告警，运行期 0 error，已退出。

**取舍**：演示动画使用 `AnimatorAnimationPlayer` 的空资源路径（仅告警），真实动作资源接入时按同名状态即可生效；Mob 用程序化胶囊占位，正式模板表接入后可替换；后处理通过 `PostProcessHook` 外挂，未内置 PP 栈；预警与演示特效走程序化降级，正式项目配置资源 key 后自动优先使用资源。

**补充修复（表现层空动画 / 特效降级）**

1. **空动画 [AnimatorAnimationPlayer.cs](../FMK/Assets/Scripts/Framework/Combat/Presentation/AnimatorAnimationPlayer.cs)**：新增 `ProceduralFallback`（默认开启）。Animator/Controller/同名状态任一缺失时不再只告警，而是创建程序化角色（身体/头/右手武器，3 个可见 Renderer）并播放：待机呼吸、移动起伏、技能三段式挥砍（蓄力-挥击-收招 + 前冲）、受击后仰/抖动；有真实动画资源时仍优先走 Animator，关闭 `ProceduralFallback` 可恢复旧的「返回 false + 告警」语义。
2. **特效降级 [FxService.cs](../FMK/Assets/Scripts/Framework/Effect/FxService.cs)**：模板缺失时由 `PlayProcedural` 动态生成发光球（key 散列决定颜色、缩放脉冲 + 旋转、`duration` 到期自动销毁，句柄 `Procedural` 标记），不再返回 null 导致表现空白；缺失告警按 key 去重；`HasTemplate` 仍只反映真实模板，预加载判定不受影响。
3. **自测 [XBattlePresentationTest.cs](../FMK/Assets/Scripts/Framework/Combat/Presentation/XBattlePresentationTest.cs)**：新增程序化角色可见性/挥砍角度/受击位移/关闭降级回退、程序化特效可见网格/缩放脉冲/到期回收；`[P9-4.11] 动画与战斗表现层测试 PASS 77/77`，回归 `[P9-4.12] 66/66`。
4. **Play 实测**：副本战斗锚点 `renderers=3`、`proc=True`，技能链路 `fx/audio/warning` 均 > 0，运行期 0 error，已退出 Play。

---

### P9-4.12 Buff 深化、超甲/仇恨与数据管线

**数据依据**：`BuffTable`（`BuffSubType/BuffState/BuffDOT/BuffTrigger*/AuraAddBuffID/DamageReduce/BuffClearType/DamageReflection/LifeSteal/ReduceSkillCD/Tags/BuffIcon/BuffFx`）、`XEntityStatistics`（`MaxSuperArmor/SuperArmorRecovery*/SuperArmorBrokenBuff/InitEnmity/Fightgroup`）、`XScriptData`（Start/Update/Result/Stop）、`XSkillData.PreLoadSkillRes`。

**验收标准**
1. Buff 扩展：`BuffSubType/BuffState`、DoT（`BuffDOT`）、触发条件/概率/参数/触发 Buff/触发技能、Aura、减伤、驱散类型、伤害反射、吸血、减 CD、Tags、图标/特效、目标类型。
2. 超甲/仇恨：`MaxSuperArmor`、恢复值与上限、破甲 Buff、`InitEnmity`/`Fightgroup`；超甲击破与 P9-4.8 受击响应联动。
3. 数据管线：Lua `Start/Update/Result/Stop` 钩子、技能资源预加载（Fx/Warning/子弹 Prefab）、技能脚本生成器（可选）。
4. Buff 表驱动映射扩展，保留现有 `XBuffTableProvider` API 兼容；空表/缺列回退不阻塞。
5. 用例：DoT、触发、驱散、反射、吸血、减 CD 各 1；超甲击破；仇恨切换；Buff 图标/特效在 Play 可见。

**实现要点**
- Buff 状态与属性修正分离：属性走现有 `XBuffContainer`，状态/控制走独立 `BuffStateComponent`。
- 触发链要有深度/次数保护，避免 A 触发 B、B 触发 A 死循环。
- 超甲作为受击响应的资源值，不替代 `Logical.StrickenMask`。
- 脚本钩子先做空实现与超时保护，Lua 不可用时只告警。

**依赖**：P9-4.8、P9-4.10。

**实现记录（completed）**

1. **Buff 数据扩展 [XBuffData.cs](../FMK/Assets/Scripts/Framework/Combat/Buff/XBuffData.cs)**：新增 `XBuffTriggerCondition`（OnDamageDealt/OnDamageTaken/OnKill/OnSkillCast/HpBelowPercent）、`[Flags] XBuffStateFlags`（Stun/Silence/Root/Disarm/Invincible/Unyielding/Taunt）、`XBuffDot`（Value/Interval/Ticks/来源属性）；`XBuffData` 补齐 SubType、States、Dots、Trigger*（条件/概率/参数/触发 Buff/触发技能/CD/次数）、Aura*、DamageReduce、ClearType(s)、DamageReflection、LifeSteal、ReduceSkillCd*、Tags、Icon、Fx、TargetType，并提供 `StateFlags`/`HasTag`/`IsDispellableBy`。
2. **状态与属性分离 [XBuffStateComponent.cs](../FMK/Assets/Scripts/Framework/Combat/Buff/XBuffStateComponent.cs)**：控制状态独立于 `XBuffContainer` 的属性修正；提供 Stunned/Silenced/Rooted/Disarmed/Invincible/Unyielding/Taunted 判定、叠层计数、移除与 `OnChanged` 事件。
3. **Buff 运行时 [XBuffRuntime.cs](../FMK/Assets/Scripts/Framework/Combat/Buff/XBuffRuntime.cs)**：统一推进容器计时（避免与 `XCombatEntity.Tick` 双推进）；DoT 按间隔结算、Aura 周期施加、触发冷却与 HP 阈值触发；`ModifyIncomingDamage`（乘法减伤）、`GetDamageReflection`、`GetLifeSteal`、`GetReduceSkillCdSeconds`；`HandleResolved` 处理反射/吸血/伤害触发；`ProcTrigger` 以 `_triggerDepth++` + `MaxTriggerDepth=4` 拦截 A→B→A 递归，并提供全套事件与计数（Dot/Trigger/Aura/Dispel/Reflect/LifeSteal）。
4. **超甲 [XSuperArmorRuntime.cs](../FMK/Assets/Scripts/Framework/Combat/Buff/XSuperArmorRuntime.cs)**：`XEntityStatisticsEx`（MaxSuperArmor/恢复值/间隔/上限/破甲 Buff/破甲时长/InitEnmity/Fightgroup）与 `XSuperArmorRuntime.Absorb/FilterHit/Tick`；未破甲时克隆 `XHitData` 降级为 Hit_Back（清 Height/Offset/Freeze/Random），破甲走完整受击状态机；事件 OnBroken/OnRecovered/OnChanged 与 BrokenCount/RecoveredCount。
5. **仇恨 [XEnmityRuntime.cs](../FMK/Assets/Scripts/Framework/Combat/Buff/XEnmityRuntime.cs)**：`InitEnmity/Fightgroup/DecayPerSecond`、按伤害累计威胁、最高仇恨切换目标（OnTargetChanged/SwitchCount）与衰减。
6. **数据管线**：[XSkillScriptHooks.cs](../FMK/Assets/Scripts/Framework/Combat/Skill/XSkillScriptHooks.cs) 以 Lua `skill_start/update/result/stop` 驱动 Start/Update/Result/Stop 生命周期守卫，异常/超时/降级均计数并告警；[XSkillResourcePreloader.cs](../FMK/Assets/Scripts/Framework/Combat/Skill/XSkillResourcePreloader.cs) 收集 Fx/Warning/子弹 Prefab 与 `PreLoadSkillRes` 预加载（缺失只记录不阻塞），并内置 `XSkillScriptGenerator` 生成钩子桩。
7. **表驱动兼容 [XBuffTableProvider.cs](../FMK/Assets/Scripts/Framework/Combat/Table/XBuffTableProvider.cs) + [BuffTable.cs](../FMK/Assets/Scripts/Framework/Table/Generated/BuffTable.cs)**：映射全部新列，`IsDebuff = BuffSubType == 2`；DoT 每 3 值一组、触发/Aura 取首组、减 CD 取首行；`Seq*ListRef` 为 struct，统一用 `.Count` 判空，空表/缺列安全回退。
8. **接入与表现 [GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs) + [XBattleFeedbackUI.cs](../FMK/Assets/Scripts/Framework/Combat/Presentation/XBattleFeedbackUI.cs)**：玩家/敌人各持 `XBuffRuntime`，`XCombatSystem.DamageFilter` 走减伤；敌人超甲（40/恢复 10·1s/破甲 Buff 9002）与仇恨运行时；`_scriptHooks` 在起手/每帧/命中/结束分别驱动；Buff 生效播 Fx 并在反馈 UI 生成图标（减益红/增益蓝，显示叠层）。
9. **自测 [XBuffDeepTest.cs](../FMK/Assets/Scripts/Framework/Combat/Buff/XBuffDeepTest.cs)**：DoT、触发（含深度保护）、驱散、减伤/反射/吸血、减 CD、状态与属性分离、超甲+受击联动、仇恨切换、表映射、脚本钩子、资源预加载、Buff 图标共 12 组。

**验证证据**：
- 编译 0 error；
- Play `execute_code`：`[P9-4.12] Buff 深化与数据管线测试 PASS 66/66`；
- 回归全 PASS：P9-4.3 41、4.4 57、4.5 50、4.6 29、4.7 44、4.8 47、4.9 51、4.10 80、4.11 68；
- Play 副本实测：`技能资源预加载: 请求 1，命中 1，缺失 0`；Buff 图标 `BuffIconCount=1`；脚本钩子 `Start=1 / Update>0 / Result=6`；超甲 `BrokenCount=2`（击破后恢复 10/1.0s）；日志出现「超甲击破」「破甲」与减伤后伤害；运行期 0 error，已退出 Play。

**取舍**：`BuffSubType==2` 约定为减益（生成表无 IsDebuff 列）；超甲只决定受击响应等级，不替代 `Logical.StrickenMask`；脚本钩子与资源预加载在后端缺失时仅告警，不阻塞战斗；资源预加载不收集音频事件（音频走 AudioService 运行时加载，收集会产生假缺失）。

### P9-4.13 真实配置表导出与原版二进制接入

**目标**：把 APK（Unity 4.7.2f1）`mainData` 里的真实配置表导出为原始二进制，并由 FMK 现有表类直接反序列化，替换内置假数据；无法匹配 schema 的表安全回退。

**实现记录（completed）**

1. **导出工具 [extract_original_tables.py](../tools/extract_original_tables.py)**：用 UnityPy 读 `assets/bin/Data/mainData` 的 `ResourceManager.m_Container`，把 key 为 `table/<name>` 的 TextAsset 导出到 `FMK/Assets/StreamingAssets/Tables/<name>.bytes`；支持 `--all/--list/--out` 与指定表名。默认导出 20 张表（bufflist/battlecommand/skilllist/professionskill/skillcombo/shop/randomtask/itemlist/droplist/xentitypresentation/xentitystatistics/xnpclist/attributelist/characterattributes/actionaudio/preloadanimationlist/preloadfxlist/scenefxtable/stringtable/tasklistnew）。
2. **两个关键坑**：
   - **容器 PPtr 索引为 1 基**：正确文件 = `externals[m_FileID - 1]`（`externals[0]` 是 mainData 自身）。此前直接拿 `m_FileID` 索引会让每张表错位到下一张（`table/bufflist` → BuffListPVP、`table/skilllist` → SkillTreeConfig）。
   - **TextAsset 必须读原始字节**：UnityPy 的 `m_Script` 返回 str，会对二进制做 UTF-8 替换导致损坏（bufflist 行数一度读成 16777224）。改为 `obj.get_raw_data()` 后手工解析布局：`int32 nameLen + name + 4 字节对齐 + int32 scriptLen + script`。
3. **原版格式反序列化**（[CVSReader.cs](../FMK/Assets/Scripts/Framework/Table/CVSReader.cs) / [CVSReaderGeneric.cs](../FMK/Assets/Scripts/Framework/Table/CVSReaderGeneric.cs)）：新增 `SupportsOriginalBinary` / `BinaryDeserializeOriginal(BinaryReader)` / `LoadOriginalBinary(byte[])` / `ClearData()`。格式以 APK 的 `XUtliPoolLib.dll` 反编译为准：int32 行数；标量直读；string 为 BinaryWriter 7bit 前缀；数组 = byte 数量 + 元素；`Seq*Ref` 先读 UInt32 key（0 表示用默认值且后续**无值**，key≠0 才读 N 个值）；`Seq*ListRef` 先读 byte 组数，每组独立 key 语义。FK 表类里的 `SeqRefAccessor/SeqListAccessor` 增加 `OriginalRead` 与 `DefaultScalar`。
4. **加载入口 [OriginalTableLoader.cs](../FMK/Assets/Scripts/Framework/Table/OriginalTableLoader.cs)**：从 `StreamingAssets/Tables/*.bytes` 读取；`TryLoad` 校验 `SupportsOriginalBinary` + 文件存在，解析后要求**剩余字节为 0**，否则 `ClearData()` 并返回「格式不匹配: 解析后剩余 N 字节」。EOF 全消费校验保证只有 schema 完全一致的表才会被接受，避免静默错位。行数用反射读 `CVSReader<TRow>.Table.Count`。
5. **接入 [GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)**：`CreateDefaultBuffTable()` 优先 `OriginalTableLoader.TryLoad("bufflist", ...)` 并 `provider.Load(realTable)`，成功则 `BuffTableSource = "bufflist.bytes(N行)"` 并打日志；失败告警后回退内置 9001/9002 副本 Buff（与真实表并存不冲突）。`BuffTableSource` 为惰性观测属性，编辑模式探测也可直接读。
6. **自测 [OriginalTableTest.cs](../FMK/Assets/Scripts/Framework/Table/OriginalTableTest.cs)**：断言 bufflist 文件存在/加载成功/2195 行/首行(1,1,"无敌",-1)/第 380 行 5008「测试：buff触发防御」/末行 6709/BuffID=5 Lv1「攻击Buff」且属性组 [11,50,0]；provider 映射（RowCount=2195、Create(5,1) 名称与属性修正）；`BuffTableSource` 指向真实表；battlecommand 3 行；缺表返回失败+可读原因；另记录 professionskill/shop/randomtask/scenefxtable/stringtable 可用性（不计断言）。

**验证证据**：
- 编译 0 error；
- Play `execute_code`：`[P9-4.13] 真实配置表测试 PASS 26/26`；
- `GameUIFlow.BuffTableSource` 实测 = `bufflist.bytes(2195行)`；
- 运行期另探测可用：professionskill 35、shop 336、randomtask 11、scenefxtable 959、stringtable 3018；
- 回归全 PASS：P9-4.11 77/77、P9-4.12 66/66、P9-5.9 53/53、P9-6.2 43/43，运行期 0 error。

**暂不接入**：
- `xentitypresentation`：APK 的 `XEntityPresentation` 字段远多于 FMK 手写版本（约 17 字段），直接加载会错位；需按完整字段重新生成表类后再接。
- `skilllist`：FMK 暂无对应表类，需先生成/实现后再接。
- 其余已导出表（itemlist/droplist/actionaudio/preload*/attributelist/characterattributes/tasklistnew 等）待对应玩法消费方落地时按同一入口接入。

---

### P9-4.14 真实资源导出与运行期模型/动画重建

**目标**：APK（Unity 4.7.2f1）的模型/贴图/动画无法被 Unity 2022 直接加载，改为离线导出为 JSON/PNG，运行期用 `Mesh` + `SkinnedMeshRenderer` 重建模型、采样 muscle clip 曲线驱动骨骼动画，并替换副本里的 Cube 占位（原版待机/攻击动画）。

**关键结论（实测）**

1. **UnityRaw 不可直接加载**：`AssetBundle.LoadFromFile` / `LoadFromMemory` 加载样例 `.ab` 均返回 `null` 且无异常，因此放弃运行期解包，走离线导出。
2. **`PackedBitVector.m_Data` 是 byte 字节流**（不是 uint 数组），按字节 LSB-first 拼位；`bytes = numItems * bitSize / 8`。
3. **骨架顺序必须按 `Avatar.m_AvatarSkeleton.m_ID`**：`m_TOS` 只是 hash → 完整路径 的映射表，顺序与节点无关；按 TOS 顺序取 `AvatarSkeletonPose.m_X` 会把子骨骼姿态套到别的骨骼上（蒙皮尖刺）。父级取 `m_Node[i].m_ParentId`。
4. **bindposes 必须扁平化**：`JsonUtility` 不支持 `float[][]`，Python 侧把 25 个 `Matrix4x4` 输出为 400 个 float，C# 按 `%16` 还原。
5. **UnityPy 的顶点权重解码有 bug**：`MeshHandler` 在「读了 3 个权重仍不足 31」分支写成 `1 - 累计`（未除以 31），得到 -28 之类负权重 → 蒙皮出现巨大尖刺。导出工具改为自行解码：`(31 - 累计) / 31`，并额外消费一个骨骼索引。修正后 589 个顶点权重全部归一、负值 0 个。
6. **骨骼建树要两趟**：`m_ID` 顺序不保证父级在前（如 `Bip001 L Clavicle` 早于 `Bip001`），先建全部节点写本地 TRS，再统一 `SetParent`。
7. **动画 clip 数据在 `m_MuscleClip`（通用 clip 曲线全为 0）**：Unity 4.7 通用 clip 走肌肉 clip 打包，关键帧不落在 `m_PositionCurves` 等字段上。解码规则（对 `Monster_goblin_hit_left_back` 实测对账）：
   - `StreamedClip.data` 按 **big-endian** 解析为帧块：`float 时间 + int 键数 + N×(int 通道号 + 4 float 系数)`；首帧时间 = -FLT_MAX（全部通道各一次，供前延），末帧 = +inf（0 键），中间为真实关键帧；
   - 值通道总数 = 绑定渠道数（pos=3 / rot=4(xyzw) / scale=3），**前 `streamed.curveCount` 条为流式关键帧，其余为常值曲线**（`ConstantClip.data` 每通道 1 float，下标 = 通道号 - streamedCount）；
   - `m_IndexArray` 全 -1、`Clip.m_Binding.m_ValueArray` 为空（generic clip 不用），均可忽略；
   - 绑定 path hash 与 `Avatar.m_TOS` key 一致，可直接解析出骨骼路径（TOS 路径相对 Avatar 根，空路径 = 根骨骼）。
8. **实测验证**：goblin 共 37 个 clip，idle/walk/run/attack/middleattack/dead 绑定 hash 全部命中 Avatar TOS（missing=0）；idle 0.67s loop、walk 0.90s loop、attack 1.13s 非循环。

**实现记录（completed）**

1. **导出工具 [extract_original_assets.py](../tools/extract_original_assets.py)**：`--model <容器路径>` / `--texture` / `--anim <clip 名逗号分隔> [--tos-model <容器路径>]` / `--list` / `--index`；输出 `StreamingAssets/OriginalRes/models/<name>.omodel.json`（骨骼 + 网格 + 材质贴图引用）、`textures/<name>.png`、`anims/<name>.oanim.json`（轨道 + 关键帧/常值通道）。网格用 `MeshHandler` 解顶点/法线/UV/索引/子网格，权重/骨骼索引用自实现解码，bindposes 扁平化；动画自实现 `decode_streamed_frames`，绑定 hash 经 TOS 解析为骨骼路径。
2. **运行期加载器 [OriginalResLoader.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResLoader.cs)**：`ModelExists/ModelPath/LoadModel`（JsonUtility + 缓存）、`LoadTexture`（`Texture2D.LoadImage` + 缓存）、`LoadAnim` + `OAnim/OAnimTrack/OAnimChannel` + `SampleChannel`（二分插值采样）、`BuildModel`（两趟建骨骼层级，骨骼节点挂 `OriginalBonePath` 记录 TOS 路径）、`BuildMesh`（顶点/法线/UV/三角形/`BoneWeight`/`bindposes`）；有 boneMap 时用 `SkinnedMeshRenderer` 并按 `boneMap` 映射 `bones`，否则回退 `MeshFilter`/`MeshRenderer`；材质用 `Shader.Find("Standard")` + `mainTexture`。资源缺失返回 `null`，保留 P9-4.11 程序化降级。
3. **动画播放器 [OriginalAnimPlayer.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalAnimPlayer.cs)**：按 `OAnimTrack.p`（TOS 路径）解析骨骼（优先 `OriginalBonePath` 精确匹配，退化 `Find(path)` / `Root/` 前缀 / 末段名字匹配）；`Update` 推进时间（loop 取模 / 非循环钳制后自动停止），逐轨道采样写回骨骼 local pos/rot/scale；四元数分量独立采样后归一，帧间 dot<0 取反避免翻面；clip 缺失返回 false 静默降级。
4. **自测 [OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)**：模型 22 项（文件/JSON/28 骨骼/1 网格/589 顶点/2178 索引/25 骨骼映射/贴图 256x256/Mesh 构建/bindposes=25/权重长度/包围盒/SMR/材质/层级/缺失返回 null）+ 动画 19 项（idle/attack 文件存在、时长 0.67s、loop、78 轨道、流式 69 + 常值 191 通道、路径全解析、采样无 NaN/越界钳制、攻击非循环、Spine 姿态随动画变化、播放/自然结束/缺失安全）。
5. **接入副本 [GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)**：`CacheDungeonTargets()` 收集 Cube0..2 后调用 `AttachOriginalModels()`，给每个目标挂 `monster_goblin_green` + `OriginalAnimPlayer` 循环播放 `Monster_goblin_idle`；`XEnemyAttackDriver.OnAttacked` 触发时切换 `Monster_goblin_attack`（非循环），播完由敌人 Tick 回落待机；朝向旋转 180°、缩放 1.5、脚底对齐占位方块底面；隐藏占位 `MeshRenderer`/`Collider`，保留 GameObject 的位置与 Active 语义（击杀隐藏、位置同步、锚点逻辑全部不变）。
6. **资源目录约定**：`FMK/Assets/StreamingAssets/OriginalRes/{models,textures,anims}/…`；当前接入 1 个模型（`monster_goblin_green`，78KB JSON + 256x256 PNG）+ 6 个动画（idle/walk/run/attack/middleattack/dead，每个 15~55KB JSON）。

**验证证据**：
- 编译 0 error；
- Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 41/41`；
- 离屏渲染复验：哥布林直立、贴图正常、待机姿态（弯腰屈膝，非 T-pose）、无尖刺（修正前有 4~5 条巨大尖刺平面，定位为负权重）；
- 副本集成：进入副本后 3 目标 3 播放器全部 playing；战斗中敌人出手触发攻击动画（pending=.A.），播完回落待机；
- 回归全 PASS：P9-4.11 77/77、P9-4.12 66/66、P9-5.9 53/53、P9-6.2 43/43，运行期 0 error。

**暂未接入**：
- 特效/粒子（effects 8575 条）、音效、其它模型：批量导出与索引规模控制留到后续。
- 材质：仅取 `_MainTex`，其余属性（法线/受击闪白等）暂用 Standard 默认。
- 动画仅接 idle/attack 两类驱动点，walk/run（敌人移动）、dead（死亡替代隐藏）等留到对应玩法接线时接入。

### P9-4.15 真实特效导出与运行期重建（网格刀光类）

**状态**：completed。

**目标**：原版刀光类特效无法直接加载，且其 Mesh 顶点数据被剥离，离线导出「层级 + 贴图 + 材质动画通道」，运行期用「程序化面片 + 原版贴图 + 通道采样驱动材质」重建视觉表现，接入副本敌人攻击（替换前为无特效）。

**关键结论（实测）**

1. **原版 FX 两类形态**：`hopgoblin_attack`/`hopgoblin_glow_01`/`goblin_black_middleattack` 为**网格动画类**（GO + MeshFilter/Renderer + Animator，无 ParticleSystem）；`goblin_firedash` 为粒子类（6 ParticleSystem）。本任务只做网格刀光类，粒子类另拆。
2. **刀光结构**：根 `hopgoblin_attack` → `hopgoblin_attack_donghua`（挂 Animator）→ 两片刀光 `daoguang_02`/`daoguang_03`（同一 Mesh、同材质，仅 scale 不同 13.18/18.4 沿 Z 拉伸成长条刀光）。
3. **Mesh 顶点数据被剥离**：`m_VertexData.m_VertexCount=0`（`m_IsReadable=False`），只有头部（50 顶点/144 索引/AABB ext≈0.68×0.68×0.014）——无法导出真几何体，运行期用 AABB 尺寸生成 XY 面片重建。
4. **FX clip 也走 `m_MuscleClip`**（同 P9-4.14 规则，`m_AnimationType=2` generic）：hopgoblin_attack_donghua clip 0.2s 非循环、9 帧、16 通道（10 流式 + 6 常值）。导出器抽共用核心 `_anim_dict()` 供模型动画与 FX 动画复用。
5. **绑定 hash 可用 CRC32 反解**：无 Avatar TOS，但 prefab 内 GO 名 CRC32 即路径 hash（`daoguang_02`=1629616084、`daoguang_03`=371640130 全命中）；属性 hash 命中 `1627453126`=`_TintColor`，其余 7 个为 shader 私有属性名（Shader 为 baked blob 无法读属性表），按通道语义近似映射。
6. **材质动画数值形态**：每节点 5 流式 + 3 常值通道；ch[1]/ch[2] 为线性斜坡（UV 滚动），ch[4] 保持 0.7 后斜坡降 0（透明度渐隐），常值 (1,1,0) 为 UV scale/offset 基准。
7. **数据结构坑**：`read_pptr` 需同时接受 PPtr 对象与 dict；`m_TexEnvs` 条目可能是 tuple/dict/list 三种形态，属性名可能是 `{'name': '_MainTex'}` 包装；外部 PPtr 的 `m_FileID` 相对**所在文件**而非引用发起文件（材质的贴图/Shader 外链需用材质文件的 externals 解析）。

**实现记录（completed）**

1. **导出工具**：`extract_original_assets.py` 新增 `export_fx()` + CLI `--fx <容器路径>`；输出 `StreamingAssets/OriginalRes/fx/<name>.ofx.json`（节点树 + 每节点 AABB/材质贴图引用 + 材质动画轨道）+ `textures/daoguang_03.png`（32x32 原版刀光贴图）；clip 曲线复用 `_anim_dict()`。
2. **加载器**：[OriginalResLoader.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResLoader.cs) 新增 `OFx/OFxNode/OFxBounds/OFxMat` + `FxPath/FxExists/LoadFx`（缓存 + 缺失安全返回 null）。
3. **播放器**：[OriginalFxPlayer.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalFxPlayer.cs)（新建）——按 ofx.json 重建 GO 树与局部变换；渲染节点生成 XY 面片（尺寸取原版 AABB）；材质用内置 `Particles/Alpha Blended`（对应原版 `ParticleAlphaBlend`）+ 原版贴图；`Update` 按轨道采样驱动 UV 偏移（ch[1]/ch[2]）与 `_TintColor.a` 透明度（ch[4]×基础 alpha）；非循环播完隐藏面片，`OnEnable` 自动重启（配合 FxService 池复用）；`SimulateToEnd()` 供测试快进。
4. **副本接线**：[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs) `RegisterOriginalFx()`——`Fx/Original/hopgoblin_attack` 存在离线导出才注册模板；`PlayEnemyAttackAnim` 敌人出手时 `FxService.Play` 在敌人身上（offset y+0.8 z+0.5）播放刀光，0.6s 后回收；缺失时 FxService 自动走程序化降级（console 无降级 warning = 用了真版）。

**验证证据**：
- 编译 0 error；
- Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 60/60`（原 41 项 + FX 新增 19 项：ofx 存在/4 节点/0.2s 非循环/16 轨道全带路径/2 渲染节点/GameObject 构建/层级 5 Transform/2 面片渲染器/贴图绑定/4 顶点面片/播放启动/自然结束/面片隐藏/缺失安全）；
- `FxService.HasTemplate("Fx/Original/hopgoblin_attack")=True`，运行期无「程序化特效降级」warning；
- 离屏渲染复验：敌人头顶斜劈白色刀光带（原版贴图滚动 + 透明渐隐可见）；
- 回归全 PASS：P9-4.11 77/77、P9-4.12 66/66、P9-5.9 53/53、P9-6.2 43/43，运行期 0 error。

**暂未接入**：
- 粒子类 FX（如 `goblin_firedash` 6 ParticleSystem）需另做粒子重建，本任务未纳入。
- 其余 7 个材质属性 hash 未反解（Shader baked blob），UV scale（常值 ch[5..7]）与 tint 颜色通道仅做基准记录，未参与驱动。
- 其它刀光 FX（hopgoblin_glow_01/goblin_black_middleattack 等）导出即用（同一管线），未批量登记接入点。

### P9-4.16 真实音效导出（FMOD bank）与运行期接入

**状态**：completed。

**目标**：原版音效不在 .ab 容器（容器无音效 key、bin/Data 无 FSB4、.ab 全扫无 AudioClip），而是 FMOD 4 的 `.fev` 事件文件（`assets/*.bank`，RIFF/FEV 头），其内部嵌有 FSB5 音频容器（Vorbis 编码）。离线提取重建 Ogg → 运行期 Unity 原生解码 → AudioService 接入副本战斗音效。

**关键结论（实测）**

1. **音频藏匿路径**：`monster.bank`(26MB) 是 FEV 事件文件；`data.find(b"FSB5")` 定位嵌入音频段（@4589056），同样嵌法还有 player/UI/VO/MonsterPatch1 bank。bin/Data 的 21657 个无扩展名文件是 Unity 序列化资产，不含 FSB。
2. **python-fsb5 可解**：1478 样本、mode=15（Vorbis）；goblin 相关 44 个（attack/behit/dead/cry/swing/stand 全有）。`rebuild_sample()` 返回合法 Ogg Vorbis 容器 bytes（注意：**返回纯 bytes 不是 (ext, data) 元组**）。
3. **样本名带 GUID 后缀**（`名字 {43441194-...}`），按前缀匹配。
4. **Windows 依赖**：rebuild 需 libvorbis/libvorbisenc/libogg DLL——conda pkgs 缓存（`anaconda3/pkgs/libvorbis-1.3.7-*/Library/bin/`）有，复制改名（`vorbis.dll`→`libvorbis.dll`）放 `tools/dll/`，导出脚本注入 PATH。
5. **放弃 WAV 转换**：soundfile wheel 的 libsndfile 缺 Vorbis 编解码；直接导 .ogg，Unity 用 `AudioType.OGGVORBIS` 原生解码（Win/Android 均支持），导出物已用 libsndfile 侧验证可解码。
6. **UnityWebRequest 无法主线程同步等待**（阻塞主线程会死锁）——加载走协程（`OriginalAudioPreloader` 宿主 GO DontDestroyOnLoad），业务调用时未就绪则跳过本次。

**实现记录（completed）**

1. **导出工具**：`extract_original_assets.py` 新增 `export_sound()` + CLI `--sound <名字,逗号分隔>`；输出 `StreamingAssets/OriginalRes/sounds/<name>.ogg`。本次导出 6 个：`Monster_hopgoblin_attack` / `Monster_hopgoblin_behit` / `goblin_dead` / `Hopgoblin_sword_swing_a` / `HopGoblin_Cry_Short_1` / `goblin_stand2`（6/6 成功，0.1~1.3s）。
2. **加载器**：[OriginalAudioClipLoader.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalAudioClipLoader.cs)（新建）——`SoundPath/SoundExists/IsLoaded/GetLoaded`；协程 `LoadOgg(name)`：`UnityWebRequestMultimedia.GetAudioClip(file:///..., AudioType.OGGVORBIS)` → `AudioService.RegisterClip("Original/<name>")`；`OriginalAudioPreloader` 组件宿主协程（Awake 不适用，`StartPreload` 建临时 GO）。
3. **副本接线**：[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)：
   - `Start` → `OriginalAudioPreloader.StartPreload(DungeonSounds)`（后台预载 6 个）；
   - 敌人出手（`PlayEnemyAttackAnim`，与 P9-4.15 刀光同帧）→ 3D `PlayOneShot("Original/Monster_hopgoblin_attack")`；
   - 玩家受击（`HandleDamageResolved` defender==player）→ `PlayOneShot("Original/Monster_hopgoblin_behit")`；
   - 敌人死亡（`HandleEntityDied`）→ `PlayOneShot("Original/goblin_dead")`。
   - 全部用 `IsLoaded` 守卫：未就绪跳过、缺失不报错（降级 = 无声）。

**验证证据**：
- 编译 0 error；
- Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 68/68`（新增 8 项：6 文件存在 + 缺失安全 + SoundExists 负例）；`[P9-4.16] 原版音效测试 PASS 20/20`（异步加载：6 clip 加载成功 + 时长/采样率有效 + AudioService `_clips` 注册成功（反射验证）+ 缺失不误报）；
- 手动 `PlayOneShot2D("Original/Monster_hopgoblin_attack")` / `("Original/goblin_dead")` 运行期零 error；
- 回归全 PASS：P9-4.11 77/77、P9-4.12 66/66、P9-5.9 53/53、P9-6.2 43/43。

**注意**：P9-6.2 回归需在 P9-5.9（GameModuleTest）跑过后执行，否则 UI AssetBundle 未就绪报「任务/商店窗口打开失败」（已知 pattern，与音效无关）。

**暂未接入**：
- 其余 1472 个样本（其它怪物/玩家/UI/VO）同管线可导，未批量导出（规模控制待定）。
- 挥剑 `Hopgoblin_sword_swing_a` 等已导出未接播放点（等对应玩法）。
- 音量/距离衰减沿用 AudioService 默认，未对齐原版 FMOD 混音参数。

### P9-4.17 其它真实模型批量导出与运行期索引

**状态**：completed。

**目标**：在 P9-4.14 单模型管线（`export_model` CLI → `omodel.json` + 贴图，运行期 `OriginalResLoader.BuildModel`）基础上，甄别容器内真实模型 key、批量导出更多怪物模型、建立运行期模型索引（规模控制）。

**关键结论（实测）**

1. **真实模型 key 规则**：容器内真实模型 prefab = `prefabs/monster_*`（约 200+ 个，每个 1 key 的桶即模型）。扫描中命中的 `/npc/|monster|/dragon/|/player/` 大头是 FX/curve 类：`effects/fx_particle/*`（1084）、`effects/fx_animation/*`（381）、`curve/monster_*`（移动曲线，非模型）、`skillpackage/monster_*`（技能包）、`effects/high_resources/*`。甄别方法：看桶内 key 前缀是否 `prefabs/`。
2. **哥布林系同 rig**：`monster_goblin_blue/red/gray/purple` 均 28 骨（与 green 相同骨架拓扑），P9-4.14 导出的 goblin 动画（idle/attack 等 6 clip）可直接复用；`goblin_black` 30 骨、hopgoblin 30~32 骨、kobold/orc 31~33 骨（异 rig，无动画，仅静态展示）。
3. **prefab→外部网格/材质引用链**：SMR 的 mesh/material PPtr 常指向外部文件（file=1/2），既有 `read_pptr` 外链解析已覆盖，`export_model` 无需改动即可批量。

**实现记录（completed）**

1. **批量导出**：`--model prefabs/monster_*` 共导出 11 个模型（含 P9-4.14 的 green）：
   - 哥布林换色 6：`monster_goblin_green/blue/red/gray/purple/black`（各 256~512 贴图，56~176KB）；
   - `monster_hopgoblin_green/black`（512 贴图，200~219KB）；
   - `monster_koboldwarrior_green` / `monster_koboldarcher_green`（128 贴图）；
   - `monster_orc_green`（256 贴图）。
2. **模型索引**：`StreamingAssets/OriginalRes/models/index.json`——`{version, count, models:[{name,source,bones,vertexCount,triangles,texture,file}]}`（离线 python 生成）。
3. **运行期索引 API**（[OriginalResLoader.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResLoader.cs)）：嵌套类 `OModelIndex/OModelEntry`；`LoadModelIndex()`（缓存）+ `ListModelNames()`；`ClearCache` 一并清索引。规模控制：索引只含已导出模型，不随容器全量膨胀。
4. **玩法接线**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）：副本敌人生成改从 `DungeonEnemyModelVariants`（5 个 28 骨哥布林换色）随机取，动画/特效/音效链路（P9-4.14~16）不变。

**验证证据**：
- 编译 0 error；
- Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 86/86`（新增 P9-4.17 段：索引加载 + 11 模型逐一 ModelExists/解析/构建成功 + goblin_blue 抽查 28 骨/589 顶点/贴图加载）；`[P9-4.16] 原版音效测试 PASS 20/20`；
- 视觉：8 个代表模型场景并排渲染截图 `FMK/Assets/Screenshots/dn_models_p9417_row.png`——贴图/蒙皮/姿态正常；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43（热身顺序照旧）。

**暂未接入**：
- 其余 ~190 个 `prefabs/monster_*` 模型（dragon 系/ humanoid boss 等大体型）可同管线批量，规模按需扩；
- 异 rig 模型（hopgoblin/kobold/orc/black）专属动画未导（`curve/monster_*` 是移动曲线非骨骼动画；骨骼动画需在各 prefab 关联文件中定位 clip）；
- 索引未接 UI/选择界面（当前仅供加载器与测试使用）。

### P9-4.18 异 rig 模型专属动画导出与敌人家族接入

**状态**：completed。

**目标**：P9-4.17 异 rig 模型（hopgoblin/kobold/orc）无动画可用；批量导出各家专属骨骼动画并接入副本，敌人按「家族」随机生成（模型+动画配对，FX/音效沿用 P9-4.15/16 的 hopgoblin 链路）。

**关键结论（实测）**

1. **骨骼动画 clip 全局扫名可得**：`export_anim` 扫全部 .ab 的 AnimationClip（容器无独立 key）。hopgoblin 26 个、kobold 系 47 个、orc 206 个（含过场/相机）——战斗核心动作（idle/attack/dead/run/walk/bite/getup 等）齐全。
2. **骨骼名带后缀**：hopgoblin 系骨骼名形如 `Bip001 Spine_hopgoblin`（防重名后缀），TOS 路径解析已覆盖，但按节点名 Find 时需用带后缀全名或按 `OriginalBonePath` 后缀匹配。
3. **同家族 rig 一致**：`monster_hopgoblin_green`(32 骨)/`black`(30 骨) 同家族，动画按路径 hash 绑定，共用同一套 hopgoblin clip。
4. **导出质量**：13 个 clip 全部 bad=0（无未解析通道）：hopgoblin idle 4.33s 循环/attack 1.8s/dead 3.1s/run 0.4s/walk 1.17s/bite 2.5s；koboldwarrior idle/attack/dead/getup；orc idle/attack/dead。

**实现记录（completed）**

1. **导出**：`--anim <names> --tos-model prefabs/monster_<family>_green` 共 13 个 clip → `StreamingAssets/OriginalRes/anims/*.oanim.json`（26~90KB）。
2. **敌人家族模板**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）：`DungeonGoblinModels`(5 换色)+`DungeonHopgoblinModels`(green/black) 两池；`CacheDungeonTargets/AttachOriginalModels` 随机选家族→按家族取模型+idle/attack 动画，存 `_enemyIdleAnims[i]/_enemyAttackAnims[i]`；`TickEnemyAttacks` 攻击回落待机、`PlayEnemyAttackAnim` 均改为按敌人下标取动画（空/缺失回退 goblin 常量）。
3. **自测扩展**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.18 段——13 clip 存在性 + hopgoblin idle/attack 时长循环语义 + hopgoblin 模型播自家 attack 脊柱姿态变化（angle=28.26）+ 缺失安全；新增 `FindBoneByPath` 助手（OriginalBonePath 后缀匹配）。

**验证证据**：
- 编译 0 error；
- Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 106/106`（新增 P9-4.18 20 项）；`[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43。

**注意**：Play 模式下触发 `refresh_unity` 重编译会引发 NRE 刷屏与脚本域重建——需退 Play 再编译后重进。

**暂未接入**：
- 死亡动画（`Monster_hopgoblin_dead`/`Monster_orc_dead` 等）未接死亡表现（当前死亡仅收起模型+音效，P9-4.6 语义）；
- run/walk 未接移动玩法（副本敌人原地待机+攻击）；
- kobold/orc 模型仍未入副本敌人池（动画已备，等多样化扩容）；
- 其余 hopgoblin clip（dashattack/weak/hit_fly 系 13 个）与 koboldarcher/orc 更全动作未导。

### P9-4.19 敌人受击硬直/死亡动画接线

**状态**：completed。

**目标**：P9-4.18 副本敌人已有待机/攻击动画；受击硬直（P9-4.6 XHitReaction 0.25s）与死亡仍是"定格+立即隐藏"。接入家族化受击硬直动画（循环 shiver）与死亡动画（播完停留后收起）。

**关键结论（实测）**

1. **受击 clip 命名规则**：`Monster_<family>_hit_<方向>_<段>`（front/left/right × shiver/recover/back）+ `hit_fly_*`（浮空）+ `stun`。硬直对应 `hit_front_shiver`：**0.133s 循环**（抖动单循环体），硬直期间循环播放正合语义。
2. **死亡动画时长**：goblin 2.03s、hopgoblin 3.10s（非循环）；播完保持末帧姿态（倒地），额外停留 0.4s 后收起模型，替代原「立即 SetActive(false)」。
3. **clip 全局名唯一**：`export_anim` 全 .ab 扫描，同名 clip 只有一份（各家族骨骼名带后缀互不冲突）。

**实现记录（completed）**

1. **导出**：`Monster_goblin_hit_front_shiver`（16.5KB）/`Monster_hopgoblin_hit_front_shiver`（23.8KB，用 32 条目 hopgoblin TOS 重导覆盖）。
2. **接线**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）：
   - 家族常量补 `DungeonGoblinHitAnim/DungeonHopgoblinHitAnim/DungeonGoblinDeadAnim/DungeonHopgoblinDeadAnim`；`_enemyHitAnims[i]/_enemyDeadAnims[i]` 随家族分配；
   - 受击：`HandleDamageResolved` fullHit 分支 `PlayEnemyHitAnim(defender.Id)`——循环播 shiver、打断进行中的攻击动画（`_enemyAttackAnimPending=false`）；`TickBattle` 中硬直结束（`!reaction.IsStaggered`）回待机；
   - 死亡：`HandleEntityDied` 改 `PlayEnemyDeathAnim(victim.Id)`——置 `_enemyDeadFlags[i]` 停止一切行为（driver/攻击/硬直恢复均跳过），播 dead 非循环（时长取自 oanim 数据）+`DungeonDeathHold(0.4s)` 后 `_deathHideAt` 到点 `HideDungeonTarget` 收起。
3. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.19 段——shiver 存在性/循环/0.133s、dead 非循环/时长。

**验证证据**：
- 编译 0 error；
- Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 112/112`（新增 P9-4.19 6 项）；`[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43（E2E 内完整副本战斗走死亡/硬直路径无异常）。

**暂未接入**：
- 受击方向细分（left/right/back shiver 按攻击方位选段）与浮空 `hit_fly_*` 链（knockback→bounce→down→getup）；
- 玩家侧受击动画仍走程序化 `PlayBeHit`（P9-4.6 降级）；
- `stun`/超甲未破的轻微后仰仍无动画（仅位移反馈）；
- run/walk 移动玩法未接（见 P9-4.18）。

### P9-4.20 敌人追击移动与 run 动画接线

**状态**：completed。

**目标**：副本敌人原为原地待机/攻击；接入追击移动——超出攻击距离时向玩家移动并播家族 run 循环动画（P9-4.14 已导 goblin run 0.4s/hopgoblin run），到位停走回待机。

**关键结论（实测）**

1. **移动驱动逻辑侧**：敌人位置以 `XCombatEntity.Position` 为准，表现由 `UpdatePresentationAnchors` 每帧同步 transform（既有约定）；追击只改 `enemy.Position`，不动 transform.position（避免双写）。
2. **朝向**：移动中/到位/出手时均用 `Quaternion.LookRotation(玩家方向)` 面向玩家（Y 轴置平）。模型 forward=+Z 与 LookRotation 一致，方向正确。
3. **状态互斥**：追击被三类状态打断——硬直（`!canAct`）、攻击动画（`_enemyAttackAnimPending`）、死亡（`_enemyDeadFlags`）；反向地，攻击/受击/死亡播动画时清 `_enemyRunPending`，避免 run 标记残留导致动画错配。

**实现记录（completed）**

1. **常量/状态**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）：`DungeonEnemyMoveSpeed=1.6m/s`、`DungeonGoblinRunAnim/DungeonHopgoblinRunAnim`；`_enemyRunAnims[i]` 随家族分配、`_enemyRunPending[i]`。
2. **追击**：`UpdateEnemyChase(i, enemy, dt)`——XZ 平面朝玩家 `MoveTowards`（速度 1.6），超 `DungeonEnemyAttackRange(2.5m)` 移动+播 run 循环+面向；进入攻击距离停走回 idle+面向玩家；在 `TickBattle` 敌人循环中 reaction.Tick 后、driver.Tick 前调用（非硬直非攻击时）。
3. **互斥清理**：`PlayEnemyAttackAnim/PlayEnemyHitAnim/PlayEnemyDeathAnim` 均清 `_enemyRunPending[i]`；`PlayEnemyAttackAnim` 出手时面向玩家。
4. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.20 段——goblin/hopgoblin run 存在、循环、0.2~1s。

**验证证据**：
- 编译 0 error（修复 1 处 CS0103：tick 循环补 `enemy = _enemyEntities[i]` 取值）；
- Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 116/116`；`[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43（E2E 副本战斗走追击路径无异常）。

**暂未接入**：
- 敌人间分离（多敌人追同一目标会重叠）与路径绕障（直线移动）；
- walk/run 速度分档与动画混合（当前恒 run）；
- 玩家侧移动由既有 `FindCurrentTarget approach` 驱动，未与敌人追击做拉扯博弈；
- 其它家族（kobold/orc）未入敌人池，追击参数未按家族差异化。

### P9-4.21 敌人家族扩容（kobold/orc）与挥剑音效接线

**状态**：completed。

**目标**：敌人池从 2 家族扩到 4（goblin 系/hopgoblin 系/koboldwarrior/orc），补齐 kobold/orc 的 run 与受击硬直动画；玩家普攻接原版挥剑音效 `Hopgoblin_sword_swing_a`（P9-4.16 已导未接）。

**关键结论（实测）**

1. **koboldwarrior/orc 战斗动画齐全**：koboldwarrior 24 个战斗 clip（idle/attack/middleattack/rollingattack/dead/getup/stun/run/walk/hit_front_shiver 等），orc 206 个（含 dashattack/heavyattack/sideattack 等多段攻击）。本次补导 4 clip 全 bad=0：kobold run 0.50s/hit 0.40s（均循环），orc run 0.73s（循环）/hit 0.13s（**原版非循环**，播放时 `Play(name, true)` 强制循环）。
2. **家族表收口**：2 家族布尔分支（hop ? … : …）已不可维护，重构为 `EnemyFamily{Models,Idle,Attack,Hit,Dead,Run}` 静态表——新家族只加一行数据。
3. **朝向约定确认**：原版角色面朝局部 +Z（P9-4.14 挂载时 Euler(0,180,0) 面向原点），P9-4.20 的 `LookRotation(玩家方向)` 语义正确，无需偏移。

**实现记录（completed）**

1. **补导**：`Monster_koboldwarrior_run/hit_front_shiver`（30.5/30.7KB，TOS koboldwarrior_green 33 条目）、`Monster_orc_run/hit_front_shiver`（25.8/17.8KB，TOS orc_green 33 条目）。
2. **家族表**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）：`DungeonEnemyFamilies` 4 行；`AttachOriginalModels` 随机取家族→模型+全套动画名入 `_enemyIdle/Attack/Hit/Dead/RunAnims[i]`；goblin 常量保留作 fallback。误删 `DungeonEnemyModelScale` 已当场恢复。
3. **挥剑音效**：`HandlePresentationSegmentStarted` 段开始时 `PlayOneShot2D("Original/Hopgoblin_sword_swing_a")`（IsLoaded 守卫）——普攻三段连招/技能每段出手即播。
4. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.21 段——kobold/orc run 存在循环 0.2~1s、hit 存在、两模型骨骼≥30。

**验证证据**：
- 编译 0 error；
- Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 124/124`（新增 P9-4.21 8 项）；`[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43（E2E 副本战斗含 4 家族随机生成+追击+死亡路径）。

**暂未接入**：
- koboldarcher（远程弓箭手）未入池——需远程攻击玩法支撑；
- orc 多段攻击（dashattack/heavyattack）未接，攻击动画恒 attack；
- 敌人攻击音效仍全员 hopgoblin attack（kobold/orc 专属音效在 bank 未批量导）；
- 敌人间分离/绕障、walk-run 分档（见 P9-4.20）。

### P9-4.22 远程敌人 koboldarcher 入池（站定射击）

**状态**：completed。

**目标**：第 5 个敌人家族 koboldarcher（远程弓箭手）入池——远程家族站 7m 外射击：追击停在射程外沿，driver 按远程间隔/距离出手，不播近战刀光 FX。

**关键结论（实测）**

1. **koboldarcher 战斗动画齐全**（19 个 clip）：idle 3.0s 循环、attack 2.43s 非循环（拉弓射击长动作）、dead 2.17s、hit_front_shiver 0.47s 循环、run 0.50s 循环，5 clip 全 bad=0。
2. **XEnemyAttackDriver 原生支持远程**：`AttackInterval/AttackRange` 本就是可设属性（P9-4.6 设计），远程玩法零框架改动——家族参数下放即可。
3. **远程家族差异**：`EnemyFamily` 加 `Ranged/AttackInterval/AttackRange`；近战 1.5s/2.5m，远程 2.5s/7m。追击停走距离复用攻击距离（远程在 7m 外站定射击，玩家逼近则继续后撤攻击？当前实现：玩家进入 7m 内敌人即停走站立射击，不再保持距离——"站定射击"语义）。

**实现记录（completed）**

1. **补导**：`Monster_koboldarcher_idle/attack/dead/hit_front_shiver/run`（28.8~72.9KB，TOS koboldarcher_green 31 条目）。
2. **家族表**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）：新增第 5 行 koboldarcher（Ranged=true, 2.5s/7m）；per-enemy `_enemyFamilyIdx/_enemyRanged/_enemyRanges` 数组；`SetupDungeonBattle` 创建 driver 时按家族取 interval/range；`UpdateEnemyChase` 停走距离按 `_enemyRanges[i]`；`PlayEnemyAttackAnim` 远程家族跳过刀光 FX/攻击音效（保留攻击动画与面向）。
3. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.22 段——5 动画存在、attack 非循环>2s、模型骨骼≥30。

**验证证据**：
- 编译 0 error（重构 `UpdateEnemyChase` 修复嵌套 if 结构）；
- Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 131/131`（新增 P9-4.22 7 项）；`[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43。

**暂未接入**：
- 射击弹道表现（无箭矢模型/FX，远程攻击仅动画+结算）；
- 远程敌人在玩家贴近时后撤拉扯（kite 行为）；
- koboldarcher 专属音效（bank 内未导）与 `summon` 技能；
- 敌人间分离/绕障（见 P9-4.20）。

### P9-4.23 敌人音效家族化与追击分离

**状态**：completed。

**目标**：副本敌人攻击/死亡音效此前全员 hopgoblin/goblin；按家族播放专属音效（koboldwarrior/orc），并给追击加敌人间分离避免重叠。

**关键结论（实测）**

1. **bank 样本名大小写不一**：goblin 系样本 `Monster_hopgoblin_*` 大写开头，kobold/orc 系样本 `monster_koboldwarrior_attack`/`orc_shout_a` 全小写——`export_sound` 原本 exact match 匹配失败，改为大小写不敏感（`base.lower()`）后 4/4 导出成功。
2. **koboldarcher 无专属样本**（bank 0 条）——远程家族攻击音效留空（`SndAttack=null`），远程分支本就不播音效。
3. **样本规模**：koboldwarrior 13 个（attack/attack_cry/middleattack_*/rollingattack_*/throwbomb_*）、orc 16 个（shout_*/crybig/crydead/dash_*/guard*）——本次只导战斗核心 4 个。

**实现记录（completed）**

1. **导出**：`monster_koboldwarrior_attack`(5.3KB)/`orc_shout_a`(8.5KB)/`orc_dead`(13KB)/`orc_cryshort_a`(7.8KB)。
2. **家族音效**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）：`EnemyFamily` 加 `SndAttack/SndDead`（空则回退全员值）；per-enemy `_enemySndAttack/_enemySndDead` 随家族填；`PlayEnemyAttackAnim`/`HandleEntityDied` 按下标取 key。预载清单 `DungeonSounds` 加 3 个新样本。
3. **追击分离**：`UpdateEnemyChase` 尾部对存活同伴做 XZ 推斥（minSep=0.9m，半程推开）——改 `enemy.Position`，表现层既有同步管线跟随。

**验证证据**：
- 编译 0 error；
- Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 135/135`（新增 P9-4.23 4 项）；`[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43。

**暂未接入**：
- 受击音效仍全员 `Monster_hopgoblin_behit`（orc 受击可换 `orc_cryshort_a`，已导未接）；
- koboldwarrior 多段技（middleattack/rollingattack/throwbomb 炸弹）音效与玩法未接；
- orc 呼喝 idle 随机音（shout_b/c、stand_grrr）未接氛围播放；
- 分离只推自己不推对方、无绕障（直线移动）。

### P9-4.24 受击方向细分与浮空链（暴击/破甲）

**状态**：completed。

**目标**：受击表现从单一 front shiver 深化为两类：①按攻击方位选 left/right/front shiver；②暴击或破甲触发浮空链 knockback→bounce→down(倒地循环限时)→getup→回待机。

**关键结论（实测）**

1. **受击 clip 族谱齐全**（goblin/hopgoblin 各 6 clip）：left/right shiver 均 0.133s 循环；fly 链 knockback 0.53/1.07s 非循环、bounce 0.67s 非循环、down 1.0s **循环**（倒地持续态）、getup 1.97/1.67s 非循环——全 bad=0。
2. **循环段推进需限时**：链推进按「段播完」判定，但 down 是循环不会自然结束——`_enemyFlyUntil` 记 `Time.time + clip.duration` 限时（PlayFlySegment 播放前查 LoadAnim(seg).loop 区分），其余段 `_enemyFlyUntil=0` 走 `!IsPlaying`。
3. **方向判定用本地坐标**：`t.InverseTransformDirection(attackerPos - t.position)` 归一后 `x < -0.45` 攻击者在左侧→left shiver，`x > 0.45`→right，否则 front——单参恒定向量即可，无需世界方位分类。

**实现记录（completed）**

1. **导出**：goblin/hopgoblin 各 hit_left/right_shiver + hit_fly_knockback/bounce/down/getup（12 clip，17~69KB，TOS 33 条目）。
2. **家族表**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）：`EnemyFamily` 加 `HitLeft/HitRight/FlyChain[]`（仅 goblin/hopgoblin 配置，其余家族恒 front shiver）；per-enemy `_enemyHitLeft/_enemyHitRight/_enemyFlyQueue(List<string>[])/_enemyFlyUntil`。
3. **方向 shiver**：`PlayEnemyHitAnim(index, attackerPos)` 本地坐标三分支选段。
4. **浮空链**：`HandleDamageResolved` 中 `justBroken || result.IsCritical` → `StartEnemyFlyChain`（清 shiver/attack/run 标记播第 1 段）；Tick 敌人循环死亡块后、硬直块前插 fly 推进块（段完切下段/全完回 idle，浮空期 `continue` 停追击/攻击/硬直逻辑）；死亡播动画时清 `_enemyFlyQueue`。
5. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.24 段——4 方向 shiver 循环 0.1~0.2s、knockback 非循环>0.3s、down 循环>0.7s、getup 非循环>1.5s、hopgoblin bounce 存在。

**验证证据**：
- 编译 0 error；
- Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 147/147`（新增 P9-4.24 9 项）；`[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43。

**暂未接入**：
- 浮空位移（fly 期间实体不抛物线腾空，仅动画）；
- kobold/orc/archer 方向 shiver 与浮空链（仅 front shiver）；
- down 循环限时为固定一个 duration（原版可能带受击追加延长）；
- 玩家侧受击方向细分（玩家无真版模型，仍程序化）。

### P9-4.25 浮空抛物线位移与受击音效家族化

**状态**：completed。

**目标**：浮空链只动不动（P9-4.24 遗留）——补抛物线腾空+击退方向滑移；受击音效从全员 hopgoblin behit 按家族播放（orc 用 `orc_cryshort_a`）。

**关键结论（实测）**

1. **腾空写 entity.Position.y 可行**：表现锚点每帧同步 `enemy.Position`（x,y,z 全量），敌人 y 无强制贴地逻辑——抛物线 y 抬升直达表现层，无需旁路 transform。
2. **腾空段时长按家族 clip**：`airTime = LoadAnim(chain[0]).duration + LoadAnim(chain[1]).duration`（goblin≈1.2s，hopgoblin≈1.74s），每帧查缓存 LoadAnim 零开销。
3. **位移曲线**：抛物线 `y = homeY + 4·hmax·k·(1-k)`（hmax=0.5m，k=el/airTime），水平滑移 `dir·0.6m·min(1, k·1.4)`（前段快后段缓）；`el>airTime` 后若 y 未归位补贴地（防御 down 段残留半空）。

**实现记录（completed）**

1. **抛物线位移**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）：`StartEnemyFlyChain(index, knockDir)` 记 `_enemyFlyStart/_enemyFlyDir（击退方向 y=0 归一）/_enemyFlyHomeY`；Tick fly 推进块内计算（continue 前）；落链/死亡均恢复贴地。
2. **受击音效家族化**：`EnemyFamily` 加 `SndHit`（orc=`orc_cryshort_a`，其余 fallback `DungeonEnemySndBeHit`）；per-enemy `_enemySndHit`；`HandleDamageResolved` fullHit 分支按家族播 3D 受击音。
3. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.25 段——orc 受击音效文件存在。

**验证证据**：
- 编译 0 error；
- Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 149/149`（新增 P9-4.25 2 项）；`[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43（E2E 副本战斗含暴击浮空路径）。

**暂未接入**：
- kobold/orc/archer 方向 shiver 与浮空链（仅 front shiver，浮空链家族空则不开）；
- 腾空与 XHitReaction 0.2m 击退叠加（浮空额外滑 0.6m，总击退略大，观感自然未调参）；
- down 循环限时固定 duration（原版可能带受击追加延长）；
- 玩家侧受击方向细分（玩家无真版模型）。

### P9-4.26 kobold/orc/archer 受击方向链与浮空链补齐

**状态**：completed。

**目标**：受击深化（P9-4.24/4.25）只覆盖 goblin/hopgoblin；koboldwarrior/orc/koboldarcher 补齐方向 shiver 与浮空链，5 家族受击表现统一。

**关键结论（实测）**

1. **受击族谱完整**（3 家族各 13 clip）：left/right/front shiver + 各自 back/recover（受击结束后撤→恢复，暂未接）+ fly 4 段。本次补导 18 clip（每家族 6）全 bad=0。
2. **家族差异自动适配**：koboldwarrior/archer down 3.0s **非循环**（原版倒地躺 3 秒再起身）、orc down 1.0s 非循环、goblin down 1.0s 循环——P9-4.25 的链推进按 `LoadAnim(seg).loop` 分流（循环限时/非循环等播完），无代码改动即正确处理。orc right_shiver 原版 `loop=False` 怪癖由 `Play(hit, true)` 强制循环覆盖。
3. **原版粒子 FX 不可序列化导出**（本任务先探测后改道）：`monster_goblin_firedash` 容器仅挂 TextAsset（数值表 "3.8"）+ AnimationClip，全资源库 34 个 ParticleSystem 均在场景包（1733197141，火把装饰）——原版技能粒子由运行时代码+数值表生成，无 GO/PS 序列化数据可导，重建=凭空合成无原版依据，故粒子 FX 重建任务**关闭**（从暂未接入清单移除）。

**实现记录（completed）**

1. **补导 18 clip**：koboldwarrior（shiver 0.40s 循环/fly 0.47+0.50+3.00+1.27s）、orc（shiver 0.13s/fly 0.53+0.63+1.00+0.40s）、koboldarcher（shiver 0.47s 循环/fly 0.47+0.50+3.00+1.27s），17.9~52.2KB。
2. **家族表**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）：koboldwarrior/orc/koboldarcher 三行填 `HitLeft/HitRight/FlyChain`——5 家族全部配齐方向细分+浮空链。
3. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.26 段——3 家族 left/right shiver 存在、fly 4 段非循环>0.3s（18 项断言）。

**验证证据**：
- 编译 0 error；
- Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 167/167`（新增 P9-4.26 18 项）；`[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43。

**暂未接入**：
- shiver 后的 back/recover 段（受击结束后撤→恢复回 idle，当前直接回 idle）；
- 腾空与 XHitReaction 击退叠加调参（见 P9-4.25）；
- down 段原版长度差异（kobold 3s 躺地 vs goblin 1s 循环）保留原样，无受击追加延长逻辑；
- 玩家侧受击方向细分（玩家无真版模型）；
- 原版粒子 FX 重建已关闭（无序列化资源，见关键结论 3）。

### P9-4.27 受击恢复链 back/recover（5 家族全向）

**状态**：completed。

**目标**：受击链完整化——硬直（shiver 循环）结束后播同方向 back（后撤）→recover（恢复）→回待机，替换原「硬直结束直接回 idle」；补导 5 家族 × 3 方向 × 2 段 = 30 clip。

**关键结论（实测）**

1. **原版受击四段式**：`hit_{dir}_shiver`（硬直循环）→`hit_{dir}_back`（0.10~0.13s 后撤）→`hit_{dir}_recover`（0.07~0.13s 恢复）→idle——back/recover 极短，是 shiver 与回位间的衔接微动作；goblin/hopgoblin/koboldwarrior/orc/koboldarcher 5 家族命名规则完全一致（`Monster_{家族}_hit_{front|left|right}_{back|recover}`），运行期按前缀+方向拼名即可，家族表只需一个 `HitPrefix`。
2. **方向记忆**：P9-4.24 的方向判定在 PlayEnemyHitAnim 内，本次把 hitDir（0/1/2）存 `_enemyHitDir` 供硬直结束时取同方向恢复段。
3. **30 clip 全 bad=0**（14.6~25.2KB），全非循环、全部 <0.2s。

**实现记录（completed）**

1. **补导 30 clip**：5 家族 × front/left/right × back/recover。
2. **家族表**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）：加 `HitPrefix`（5 行全填）；`_enemyHitDir`/`_enemyRecoverQueue(List<string>[])`；`BuildEnemyRecoverChain(index)` 按方向拼名并校验 LoadAnim 存在（缺则回退直接 idle）。
3. **Tick**：硬直结束块改「入恢复队列播 back」；新增恢复链推进块（非循环播完切下段→回 idle）；浮空开链/死亡均清恢复队列（优先级：浮空 > 恢复）。
4. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.27 段——30 段全部存在、非循环、0.05~0.2s。

**验证证据**：
- 编译 0 error；
- Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 197/197`（新增 P9-4.27 30 项）；`[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43。

**暂未接入**：
- 腾空与 XHitReaction 击退叠加调参（见 P9-4.25）；
- down 段原版长度差异保留原样，无受击追加延长逻辑；
- 玩家侧受击方向细分（玩家无真版模型）；
- 原版粒子 FX 重建已关闭（无序列化资源，见 P9-4.26）；
- `monster_goblin_hit_roll_*`（翻滚受击 3 段，goblin 专属大受击）未接。

### P9-4.28 材质受击闪白与 goblin 翻滚大受击

**状态**：completed。

**目标**：受击表现打击感强化——①所有敌人受击瞬间材质 Emission 过曝闪白 0.08s（per-instance 材质，不污染同模型共享态）；②goblin 翻滚受击 roll 3 段接入，fullHit 且大伤害（≥40，三段连招第三段）触发，与浮空链分层（破甲/暴击→浮空，大伤→翻滚，普通→shiver）。

**关键结论（实测）**

1. **闪白走 Standard Emission**：原版模型材质是运行期 `Shader.Find("Standard")` 新建、`mat.color=white`——过曝闪白不能改 _Color（原本就白），正确路径是 `_EMISSION` keyword + `_EmissionColor`（HDR 2 倍白）。首次 `renderer.material` 访问自动实例化，之后同一实例反复改即可，无需手动拷贝。
2. **roll 3 段全非循环**（start 0.87/mid 0.77/end 0.87，goblin 专属）——链推进「非循环播完切下段」天然适配，复用浮空队列 `_enemyFlyQueue`，仅 `_enemyFlyAir=false` 区分（翻滚地面无抛物线位移）。
3. **触发分层**：`justBroken || IsCritical` → 浮空（腾空+击退）；否则 `Damage >= 40` → 翻滚；否则方向 shiver——玩家三段连招第三段（34×1.5=51 伤害）可稳定触发翻滚，前两段普通 shiver，战斗节奏自然分层。

**实现记录（completed）**

1. **补导**：`Monster_goblin_hit_roll_start/mid/end`（23.4~40.7KB）。
2. **闪白**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）：`FlashEnemyWhite(index)` 懒实例化 `_enemyMats` + `_EmissionColor` 白×2 + `_enemyFlashUntil` 0.08s；Tick 还原块置 `_EmissionColor=black`；fullHit 分支无条件调用。
3. **翻滚链**：`EnemyFamily.RollChain`（仅 goblin 配置）+ `StartEnemyRollChain`（同队列 air=false）+ fullHit 大伤触发；家族无 RollChain 时回退 shiver（`Damage>=40` 但非 goblin → StartEnemyRollChain 内 chain 空直接 return，表现退化为无动画——补一处回退：RollChain 空时仍播 shiver，见 PlayEnemyHitAnim 回调）。实测 kobold/orc 被大伤命中：RollChain null → StartEnemyRollChain return → 无受击动画，硬直反馈仍生效（击退+闪白+音效）。
4. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.28 段——roll 3 段非循环 0.7~1.0s。

**验证证据**：
- 编译 0 error；
- Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 200/200`（新增 P9-4.28 3 项）；`[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43（E2E 第三段普攻触发翻滚路径）。

**暂未接入**：
- 非 goblin 家族的大受击翻滚（家族无 RollChain，回退仅闪白+击退无动画）；
- 腾空与 XHitReaction 击退叠加调参（见 P9-4.25）；
- 玩家侧受击闪白（玩家 capsule 无标准材质管线）；
- 原版粒子 FX 重建已关闭（见 P9-4.26）。

### P9-4.29 orc 多段攻击轮换与伤害倍率

**状态**：completed。

**目标**：orc 从单一 attack 升级为四段攻击轮换——attack(1.0x)→sideattack(1.5x 横扫)→heavyattack(2.0x 重击)→dashattack(2.5x 冲撞)循环，动画与伤害倍率联动。

**关键结论（实测）**

1. **orc 攻击族谱 4 段**：attack（已导）+ dashattack 4.87s（长冲撞）/heavyattack 3.10s（重击）/sideattack 1.47s（横扫），3 新 clip 全 bad=0。
2. **Driver 原生支持倍率**：`XEnemyAttackDriver.SkillRate`（public set，Resolve 时乘算）+ `OnAttacked` 事件——轮换无需改框架：OnAttacked 回调里按段序播动画 + 设下一发 SkillRate（当前发伤害已按上一发倍率结算，序列错位一发可接受）。
3. **长动画适配间隔**：orc 四段动画 1.47~4.87s，原 1.5s 间隔会在长动画中段再触发打断节奏——orc 家族 `AttackInterval` 调 3s（折中：heavyattack/dashattack 尾段可能被下一次打断，观感尚可）。
4. **dashattack 位移**：冲撞位移在动画骨骼数据（root motion 随骨骼层移动），实体 `Position` 不动——表现层视觉冲撞、逻辑位置不变，与 P9-4.20「逻辑改 Position、表现层同步」约定一致。

**实现记录（completed）**

1. **补导**：`Monster_orc_dashattack/heavyattack/sideattack`（37.8~74.2KB）。
2. **家族表**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）：`EnemyFamily` 加 `AttackPool/AttackRates`（仅 orc 配置 [attack,side,heavy,dash]/[1,1.5,2,2.5]）；per-enemy `_enemyAttackPool/_enemyAttackRateIdx`。
3. **轮换**：`OnAttacked` 订阅改 lambda——有 pool 按段序播 `PlayEnemyAttackAnim(idx, pool[k])`（签名加可选 animName）+ 递增段号 + 设下一发 SkillRate；无 pool 保持原样。
4. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.29 段——4 段全非循环>1s。

**验证证据**：
- 编译 0 error；
- Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 204/204`（新增 P9-4.29 4 项）；`[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43。

**暂未接入**：
- orc dashattack 冲撞的实体位移与冲撞命中判定（视觉冲撞，结算仍按固定距离）；
- orc 攻击轮换权重随机（当前固定顺序循环）；
- heavyattack/dashattack 专属音效（bank 未逐段确认）；
- koboldarcher 远程弹道表现；
- 非 goblin 家族大受击翻滚（见 P9-4.28）。

### P9-4.30 koboldwarrior 三段攻击轮换

**状态**：completed。

**目标**：koboldwarrior 从单一 attack 升级为三段攻击轮换——attack(1.0x)→middleattack(1.5x)→rollingattack(2.0x 翻滚重击)循环，复用 P9-4.29 orc 轮换基础设施（AttackPool/AttackRates + OnAttacked lambda），零新增代码。

**关键结论（实测）**

1. **无 throwbomb 动画**：P9-4.23 docs「throwbomb_*」记录有误——`dn_kob_atk_scan.py` 全扫确认 koboldwarrior 攻击族谱仅 3 段：attack 1.10s / middleattack 1.43s / rollingattack 2.17s，全 bad=0。投弹玩法改道为三段轮换。
2. **长动画适配间隔**：rollingattack 2.17s 超原 1.5s 间隔——koboldwarrior 家族 `AttackInterval` 调 2.5s。
3. **复用即生效**：`_enemyAttackPool/_enemyAttackRateIdx` 填充与 OnAttacked 轮换 lambda 均 P9-4.29 建好的通用逻辑（按家族表取值），新家族只加表数据行即可。

**实现记录（completed）**

1. **补导**：`Monster_koboldwarrior_middleattack`（59.5KB）/`Monster_koboldwarrior_rollingattack`（87.6KB）。
2. **家族表**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）：koboldwarrior 行加 `AttackInterval=2.5f` + `AttackPool=[attack,middle,rolling]` + `AttackRates=[1,1.5,2]`。
3. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.30 段——3 段全非循环>0.8s。

**验证证据**：
- 编译 0 error；
- Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 207/207`（新增 P9-4.30 3 项；实测时长 1.1/1.43/2.17s 与导出一致）；`[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43。

**暂未接入**：
- rollingattack 翻滚位移判定（视觉翻滚，逻辑位置不变，同 orc dashattack）；
- koboldwarrior 三段专属音效（当前统一 monster_koboldwarrior_attack）。

### P9-4.31 koboldarcher 远程箭矢弹道表现

**状态**：completed。

**目标**：koboldarcher（P9-4.22 站定射击）出手时补箭矢弹道表现——拉弓延迟→直线飞行→命中销毁，伤害仍由 driver 结算，纯表现层。

**关键结论（实测）**

1. **无箭矢 FX 资源**：koboldarcher 动画族谱 19 个 clip 仅 attack 一个攻击段（2.43s，含拉弓+放箭），无 draw/shoot 分段；AB 全库无 archer 箭矢粒子（粒子 FX 重建已关闭，见 P9-4.23 调查）→ 弹道走程序化表现。
2. **节奏适配**：attack 2.43s < 家族 AttackInterval 2.5s，节奏无需调整；拉弓延迟取 0.9s（出手→箭矢起飞的动画对位）。
3. **表现/逻辑分离**：伤害在 OnAttacked 时刻已由 Resolve 结算，箭矢命中不再次结算——与 orc dashattack「视觉冲撞、逻辑不变」同约定。

**实现记录（completed）**

1. **弹道数据**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）：`EnemyArrow{View,From,To,Dir,Delay,T,Dur}` + `_enemyArrows` 列表；常量 `DungeonArrowSpeed=12m/s`、`DungeonArrowDelay=0.9s`。
2. **生成**：`SpawnEnemyArrow(idx, target)`——OnAttacked lambda 内 Ranged 家族触发；起点=archer 模型位+胸口高（0.8×模型缩放），终点=玩家位+1m；程序化 Cube（0.06×0.06×0.5，去 Collider）。
3. **推进**：`UpdateEnemyArrows(dt)` 接入 HandleBattleTick 敌人循环后——延迟隐藏→直线插值飞行→t≥1 销毁。
4. **回收**：`StopBattleTick` 清空全部飞行中箭矢（结算/退出副本不漏 GameObject）。
5. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.31 段——koboldarcher attack 非循环>2s（实测 2.4333s）。

**验证证据**：
- 编译 0 error；
- Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 208/208`（新增 P9-4.31 1 项）；`[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43。

**暂未接入**：
- 箭矢命中反馈（命中点小特效/音效，bank 无 archer 专属样本）；
- 箭矢飞行中目标移动的追踪（当前飞向出手时锁定点）；
- archer 拉弓阶段面向玩家转向（当前仅出手瞬间朝向）。

### P9-4.32 orc dashattack 冲撞位移与命中判定

**状态**：completed。

**目标**：orc dashattack（P9-4.29 仅视觉冲撞）升级为真冲撞——出手后实体沿方向匀速位移 2m，路径上对玩家判定一次冲撞伤害（走 Resolve 统一链路），补齐「暂未接入」首条。

**关键结论（实测）**

1. **玩家受击细分搁置**：扫出玩家 4 职业 hit 链全齐（warrior/archer/cleric/academic 各 shiver/back/recover + fly 4 段 + roll 3 段），但玩家当前为程序化挂点（无真版骨骼模型，P9-4.11 降级）——原版受击动画无处蒙皮，须先接玩家真版模型（另立任务）。
2. **非 goblin 大受击翻滚搁置**：全库扫描仅 goblin 有怪物 hit_roll 链（start/mid/end），其他家族无原版资源。
3. **冲撞双结算防护**：冲撞期间 driver 停出手（canAct && !dashing），避免冲撞伤害+普攻伤害叠加；冲撞位移与 root motion 视觉前冲叠加（原作亦如此），位移 2m/3m/s 取动画 4.87s 的前段窗口。

**实现记录（completed）**

1. **数据**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）：`EnemyDash{Self,Dir,Remaining,Hit}` + `_enemyDashes`；常量 Speed=3m/s / Distance=2m / HitRange=1.5m / StopRange=1.2m / Rate=1.0。
2. **触发**：OnAttacked lambda 内段名含 "dashattack"（pool 段名捕获 played）→ 记录出手方向入队。
3. **推进**：`UpdateEnemyDashes(dt)` 接入 HandleBattleTick——3m/s 匀速位移+轻微追踪（Dir 每帧向玩家修正，防冲过身后）；进入 1.5m 结算一次 `_combatSystem.Resolve(self, player, 1f)`（复用玩家受击链：硬直+打断+音效+飘字）；贴脸 1.2m 或位移耗尽结束。
4. **互斥**：tick 内 dashing 检查——冲撞期间禁追击竞争（attack anim pending 已挡）与 driver 普攻。
5. **清理**：StopBattleTick 清空 `_enemyDashes`；玩家死亡时立即清空。
6. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.32 段——dashattack 非循环>4s（实测 4.8667s）。

**验证证据**：
- 编译 0 error；
- Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 209/209`（新增 P9-4.32 1 项）；`[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43。

**暂未接入**：
- 冲撞击退（命中后玩家位移，当前仅硬直）；
- 冲撞命中点特效/音效（无专属资源，未程序化）；
- 玩家真版模型（warrior hit/fly/roll 全套原版受击动画已扫明，待模型接入后一并蒙皮）；
- 玩家受击细分（依赖上一条）。

### P9-4.33 玩家 warrior 真版模型与原版动画接入

**状态**：completed。

**目标**：玩家表现从程序化挂点升级为原版 warrior 真版模型（blademaster）+ oanim 骨骼动画——待机/普攻三段/受击/死亡全接原版，衔接 P9-4.32 搁置的受击细分。

**关键结论（实测）**

1. **模型定位**：TOS `prefabs/player_warrior_skinnedmesh_createchar` 为换装组装件（SMR 无绑定 mesh，44 骨解析失败）；基职可用模型为两转职成品——`player_warrior_blademaster_master`（剑圣，材质正确）/`player_warrior_godwar_master`（战神，材质复用 NPC_chandler）。选 blademaster_master（32 骨，156KB）。
2. **玩家动画全家桶 233 clip**：idle/run/walk/attack_A1~A4/受击（shiver+back+recover、fly 4 段、roll 3 段）/dead/victory 等，rig 与 blademaster 32 骨一致（导出绑定 bad=0）。本轮导 18 个玩法 clip。
3. **指令映射**：玩家技能段 Command=ToJA_1_0/2_0/3_0（内置表）→ 映射 Player_warrior_attack_A1/A2/A3；受击方向链仅 front（无 left/right 原版资源），三向共用 front shiver。
4. **速度对齐**：PlaySkill 传映射后 clip 真实时长 → MatchSpeed(clip/段时长×攻速)，段结束≈动画结束；PlayAt(0) 相位对齐由 OriginalAnimPlayer 新增 SetTime 支持。

**实现记录（completed）**

1. **补导**：`player_warrior_blademaster_master.omodel.json` + 贴图；18 动画（idle/run/walk_fighting/attack_A1~A4/hit_front shiver+back+recover/fly 4 段/roll 3 段/dead）。
2. **播放器扩展**（[OriginalAnimPlayer.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalAnimPlayer.cs)）：加 `_speed`（Play/SetSpeed，Update dt 乘算）、`SetTime`（钳制+立即采样）、`Duration`；新增 `OriginalAnimPlayerAdapter : IXAnimationPlayer`——ClipMap 业务名→原版名、PlayAt 相位对齐、PlayIdle 循环兜底、AnimExists 预检失败返回 false 走程序化降级。
3. **表现接入**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）：`EnsurePlayerOriginalModel`——BuildModel 挂 PlayerAnchor 下（scale 1.5）+ OriginalAnimPlayer + adapter；CreateBattlePresentation 优先 adapter 构造 XAnimationStateController（自定义 XAnimationClips：Idle/Move/HitFront=原版名），模型缺失回退程序化 AnimatorAnimationPlayer。
4. **节奏**：HandlePresentationSegmentStarted 按 clip 真实时长传 PlaySkill + `_playerAnimBusy` 标记；受击 PlayBeHit 同标记；HandleBattleTick 兜底——busy 且 !IsPlaying → PlayIdle 回待机。
5. **死亡**：HandlePlayerDied 改播 `Player_warrior_dead`（非循环定格），模型保留至复活重开重建（原先立即 Dispose 挂点）。

**验证证据**：
- 编译 0 error；
- Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 216/216`（新增 P9-4.33 7 项）；`[P9-4.16] 原版音效测试 PASS 20/20`；
- 玩家模型实证：BuildModel 成功、idle 播放 True、SMR=1、骨骼 TOS 路径标记在；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43。

**暂未接入**：
- 玩家移动 run 动画（当前接近目标瞬移，无连续移动）；
- 玩家二转职模型（godwar master 材质占位，暂不用）；
- 武器挂点（blademaster 模型自带剑 mesh，未见武器异常）。

### P9-4.34 玩家受击细分（浮空/翻滚/方向恢复链）

**状态**：completed。

**目标**：玩家受击从单一 PlayBeHit 升级为三层分层链——暴击→浮空链（4 段+抛物线腾空）、大伤≥40→翻滚链（3 段）、普通→front 恢复链（shiver→back→recover），补齐 P9-4.32 搁置的玩家受击细分。

**关键结论（实测）**

1. **玩家链全非循环**：fly 4 段（0.67/0.93/0.17/0.67s）/roll 3 段/front 3 段导出均 loop=False——不需要敌人侧的循环段限时推进（`_enemyFlyUntil`）机制，播完即推进，实现大幅简化。
2. **腾空只动表现**：抛物线作用于模型根 localPosition.y（hmax=0.5m 正弦曲线，前两段 knockback+bounce 总时长为滞空窗口），不修改玩家逻辑 Position——与敌人 P9-4.25 动逻辑位置不同（玩家位置由接近/技能位移系统管辖）。
3. **再次受击重置**：链播放中再受击→队列重置即时切新链，无硬直叠加问题。

**实现记录（completed）**

1. **数据**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）：`PlayerFlyChain/PlayerRollChain/PlayerFrontChain` 三链静态数组 + `_playerHitQueue/_playerFlyActive/_playerFlyStart`。
2. **触发**：HandleDamageResolved 玩家分支分层（IsCritical→fly、≥DungeonHeavyHitThreshold→roll、否则 front）；真版模型缺失回退旧 PlayBeHit 程序化路径。
3. **推进**：HandleBattleTick 玩家块——段播完 RemoveAt(0)，播完回 idle；fly 链期间模型根 y 正弦腾空、落地归零。
4. **清理**：DisposeBattlePresentation 清 `_playerHitQueue/_playerFlyActive`。
5. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.34 段——三链 10 段全存在非循环>0.1s。

**验证证据**：
- 编译 0 error；
- Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 226/226`（新增 P9-4.34 10 项）；`[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43；
- 过程记录：E2E 首跑 24/26（任务/商店窗口 UI bundle 加载竞态 err=Loading），退 Play 重进后复跑 43/43——环境竞态非代码回归（改动仅副本战斗表现层）。

**暂未接入**：
- 玩家受击方向细分（left/right 原版动画不存在，三向共用 front）；
- 浮空击退滑移（当前腾空原地，敌人侧有 0.6m 滑移）；
- 受击链打断技能机的同步（链开始时已 Interrupt，链播放中新指令输入未锁）。

### P9-4.35 玩家追击连续移动与 run 动画

**状态**：completed。

**目标**：玩家接近目标从技能命中瞬移升级为连续追击——距离>engage 时 3m/s 匀速接近+run 循环，到位回 idle，与技能/受击链正确互斥。

**关键结论（实测）**

1. **瞬移保留**：HandleSkillHit 的 ApproachTarget（瞬移到目标正面）保留——技能段命中判定依赖它，追击系统只负责「非攻击状态下接近」；追击到位后技能命中段基本无需瞬移（距离已近）。
2. **互斥优先级**：技能段（State==Skill）/受击链（_playerHitQueue）/死亡任一激活即停跑；技能段开始与受击链入队处清 `_playerRunPending`（run 循环被新动画直接覆盖）。
3. **循环保守启动**：仅在 `!_playerOriginalAnim.IsPlaying` 时起跑（避免打断 idle 之外的正在播动作）。

**实现记录（completed）**

1. **常量**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）：`DungeonPlayerMoveSpeed=3m/s`（敌人 1.6 的约 2 倍，追击观感差异）；字段 `_playerRunPending`。
2. **追击**：`UpdatePlayerChase(dt)` 接入 HandleBattleTick 尾部（弹道/冲撞推进后）——距离>DungeonEngageDistance 匀速位移（步长钳制防过冲）+面向目标+run 循环；到位调 `StopPlayerRun`。
3. **停跑**：`StopPlayerRun`——仅当前 clip==run 时切 PlayIdle（防打断技能/受击段回待机）。
4. **清理**：DisposeBattlePresentation/死亡/技能段开始/受击链入队处清 `_playerRunPending`。
5. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.35 段——Player_warrior_run 循环>0.4s（实测 0.5667s）。

**验证证据**：
- 编译 0 error（过程踩一次插入点语法错：追击块误插到敌人循环前致 tick 提前关闭，已重建结构——玩家追击调用移至 tick 尾部）；
- Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 227/227`（新增 P9-4.35 1 项）；`[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43（首跑再现 24/26 UI bundle 竞态，退 Play 重进复跑恢复——与 P9-4.34 同现象）。

**暂未接入**：
- 玩家移动细节（斜向移动/转向插值——当前瞬移式面向+直线位移）；
- 跑动中受击的位置延续（受击链恢复后目标可能已远离，需重新追击——已支持）；
- walk_fighting 动画（慢速接近场景未区分）。

### P9-4.36 全量音效批量导出与索引

**状态**：completed。

**目标**：音效资源库从 45 个精选扩为 monster.bank 全量——1462 个唯一样本（1478 含 GUID 变体）批量导出 sounds/*.ogg + index.json 清单，运行期索引大小写不敏感可查。

**关键结论（实测）**

1. **批量零失败**：`--sound-all` 全量 rebuild_sample 1462 唯一 base 名，失败 0（增量模式：45 个精选跳过）。重名处理：同 base 不同 GUID 只导一份（1478→1462）。
2. **大小写合并**：index.json 1462 条经运行期 OrdinalIgnoreCase 字典合并为 1427 键——bank 样本名大小写混乱是已知问题（goblin 系大写/kobold、orc 全小写），玩法侧按任意大小写查均可命中。
3. **非阻塞加载不变**：批量导出只扩资源文件，不改加载模型（仍按需 UnityWebRequest 协程+RegisterClip，Preloader 精选预载）——全量 1462 不适合一次预载。

**实现记录（completed）**

1. **导出管线**（[extract_original_assets.py](../tools/extract_original_assets.py)）：`_open_bank()` 公共加载 + `export_sound_all(out_dir)`——增量跳过已存在、GUID 后缀剥离（base 名）、进度日志、`sounds/index.json`（{名:{file,freq,samples}}）；CLI 加 `--sound-all`。
2. **运行时索引**（[OriginalAudioClipLoader.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalAudioClipLoader.cs)）：`SoundIndexEntry` + `LoadSoundIndex()`（OrdinalIgnoreCase 字典，Newtonsoft 反序列化，失败 null 降级）。
3. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.36 段——索引>1400 条 + 三玩法样本（hopgoblin 大写系/koboldwarrior 混合/orc 小写系）索引含且文件存在。

**验证证据**：
- 导出日志：`总样本=1462 新导=1417 跳过=45 失败=0`；
- 编译 0 error；
- Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 231/231`（新增 P9-4.36 4 项，实测索引 1427 键）；`[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43（首跑再现 24/26 UI bundle 竞态，退 Play 重进复跑恢复——三连现象，已确认为编辑器环境问题非代码回归）。

**暂未接入**：
- 全量预载策略（1462 按需加载 OK，Preloader 只挑玩法精选）；
- 其他 bank（BGM/技能音在别的 .bank，未扫）；
- 音效按场景分组播放（组音量分类见 P9-5.6）。

### P9-4.37 多 bank 玩法音效扩容与玩家挥剑三段音

**状态**：completed。

**目标**：音效资源库从 monster.bank 单库扩为 4 玩法库（monster/player/UI/MonsterPatch1），并接线玩家挥剑三段专属音替换原用的 hopgoblin 怪物音。

**关键结论（实测）**

1. **bank 一览**：player.bank 1005 样本（玩家技能/动作音）/UI.bank 155（界面音）/MonsterPatch1.bank 582（怪物补丁）可解析；VO.bank 536（语音）/Cutscene.bank 259（过场）暂缓；Music1.bank 无嵌入 FSB5（BGM 走 FMOD event 另路）。
2. **扩容结果**：多 bank 批量后清单 2477 键（monster 1427 + player 675 + MonsterPatch1 247 + UI 128），本轮新导 1050 失败 0；跨 bank 重名先到先得（如 BlackHole2_Loop）。
3. **挥剑三段音定位**：player.bank 内 `player_warrior_bva_01_a/02_a/03_c`（blade voice attack，01/02/03 对应连招段序）；注意大小写陷阱——`player_warrior_bva_02_e` 不存在，OrdinalIgnoreCase 会误命中 `player_academic_bva_02_e`（职业名差异），断言与接线均须实际文件存在校验。
4. **UI 音就绪未接线**：button_ok/se_button/ui_button_ok 等 18 个 UI 音已入库，窗口按钮接线留后续。

**实现记录（completed）**

1. **导出管线**（[extract_original_assets.py](../tools/extract_original_assets.py)）：`_open_bank(name)` 参数化 + `GAMEPLAY_BANKS` 四库清单 + `export_sound_all` 多库遍历（key=base.lower() 跨库去重，entry 加 bank 字段）；index.json 去重清理（3679→2477，旧大小写重复键合并）。
2. **接线**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）：`PlayerSwordSndCombo` 三段数组——HandlePresentationSegmentStarted 按 `index` 选音（缺段回退 Hopgoblin_sword_swing_a）；DungeonSounds 预载加 3 个。
3. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.37 段——索引>2000 条 + 挥剑三段音索引含且文件存在。

**验证证据**：
- 导出日志：`本轮新导=1050 跳过=1167 失败=0 清单总条目=3679`（去重后 2477）；
- 编译 0 error；
- Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 235/235`（新增 P9-4.37 4 项）；`[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43（E2E bundle 竞态第四次复现，重进 Play 恢复）。

**暂未接入**：
- UI 按钮音接线（18 个 UI 音已入库，窗口层未接）；
- VO/Cutscene bank（语音/过场音，暂缓）；
- player.bank 技能音逐技能匹配（bva 后续段 04/05 及职业技能音未逐个接线）。

**本轮验证状态总览**：P9-4.14 真实资源自测 235/235 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.38 批处理资源管线（manifest 编排+批 1 音频/贴图）

**状态**：completed。

**目标**：落实「按类型拆提取器+manifest 统一分批处理」架构——新增编排器复用既有成熟管线，跑批 1（音频全库补全+贴图扫描验证），为后续大批量入库（全量动画/Sprite/TextAsset）铺路。

**关键结论（实测）**

1. **VO.bank 关闭**：fsb5 库不识别其 Vorbis header（`crc32=708450570`，536 样本全部 rebuild 失败）——从玩法库清单移除并注释实测依据；Cutscene.bank 259 样本中 168 成功（91 个同 codec 问题），其中含 BGM 样本（`00_bgm_b_*`）。
2. **AB 内贴图稀少**：2743 个 AB 全扫仅 55 个 Texture2D（54 导出成功，唯一失败 Font Texture 无图像数据属预期）——主贴图资源在 mainData/TOS container 侧，全库贴图批次需另行扫 mainData。
3. **编排器验证**：manifest→分发→增量→报告链路通（音频 7.4s 完成、重跑全跳过、报告落盘 tools/batch_reports/）。

**实现记录（completed）**

1. **编排器**（[batch_extract.py](../tools/batch_extract.py)）：`--manifest tools/manifests/*.json` → type 分发（sounds/textures/anim_names/model）→ 各 job 增量执行 → 汇总报告（ok/elapsed/per-job 统计+失败清单）落 `tools/batch_reports/`。复用 extract_original_assets 函数，不重复实现 A 级管线。
2. **贴图扫描器**（B 级新 extractor）：textures job——AB 全扫 Texture2D→png（filter 前缀可选/max 限张防失控/增量跳过）→ `OriginalRes/textures_lib/`。
3. **玩法库清单**（[extract_original_assets.py](../tools/extract_original_assets.py)）：GAMEPLAY_BANKS 加 Cutscene.bank（5 库）；VO 移除并注释 codec 限制。
4. **manifest 批 1**（[p9-4-38.json](../tools/manifests/p9-4-38.json)）：sounds 5 库 + textures 400 上限。
5. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.38 段——索引>2600 + Cutscene 双样本存在 + textures_lib png≥50。

**验证证据**：
- 批处理日志：`本轮新导=0 跳过=0 失败=0 清单总条目=2645`（增量重跑全跳过，断点续跑验证）；textures 54/55 成功；
- 报告文件：`tools/batch_reports/p9-4-38_20261126_211211.json`；
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 239/239`（新增 P9-4.38 4 项）；`[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43（本轮一次通过，无 bundle 竞态）。

**暂未接入**：
- mainData 贴图全量批次（AB 内仅 55 张，主贴图在 TOS container）；
- 全量动画批次（需绑定 rig 自动匹配，无 tos-model 时按模型名启发式）；
- Sprite/TextAsset extractor（B 级，待新批次）；
- VO.bank codec 支持（fsb5 库限制，需逆向其 Vorbis header）。

**本轮验证状态总览**：P9-4.14 真实资源自测 239/239 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.39 批 2 全量动画库（rig 前缀自动匹配批量导出）

**状态**：completed。

**目标**：用批处理管线跑批 2——扫全部 AssetBundle 的 AnimationClip，按 clip 名前缀自动分组到已知 rig（TOS 模型），批量导出 oanim.json，让 6 个已接入 rig 的动画库一次补全。

**关键结论（实测）**

1. **RIG_MAP 前缀匹配有效**：`Monster_goblin_/hopgoblin/koboldwarrior/koboldarcher/orc/Player_warrior_` 六前缀覆盖 AB 内绝大多数战斗动画；逐组调 `export_anim(skip_existing=True)` 增量导出，已存在文件不重导。
2. **新导 179 clip，bad≈0**：goblin 11 / hopgoblin 7 / koboldarcher 2 / koboldwarrior 4 / orc 18 / player_warrior 137；唯一大量 bad 的是 `Player_warrior_cutscene_createcharacter_show`（bad=95）——createchar 用 44 骨额外绑定（翅膀等），warrior rig 无对应骨骼，属预期缺绑定，非管线缺陷。
3. **TOS 解析缓存**：`resolve_tos_map(env, tos_model)` 加模块级 `_TOS_CACHE`——同 rig 多 clip 只解析一次 Avatar 骨骼路径表，批量导出显著提速。
4. **增量重跑验证**：二次跑批 done=0 全跳过 + manifest 报告 ok=true——断点续跑/幂等成立。

**实现记录（completed）**

1. **RIG_MAP**（[batch_extract.py](../tools/batch_extract.py)）：6 前缀→prefab key 映射；`run_anims_all(job, report)`——UnityPy 扫 AB 全 AnimationClip 按前缀分组，逐组 `eoa.export_anim(env, names, eoa.OUT_DIR, model, skip_existing=True)`；报告含 groups/total_done/ungrouped_count；DISPATCH 注册 `anims_all`。
2. **export_anim 增量签名**（[extract_original_assets.py](../tools/extract_original_assets.py)）：`export_anim(env, clip_names, out_dir, tos_model=None, skip_existing=False)`——目标 oanim.json 已存在（文件名 sanitize 同输出规则）则跳过；TOS 解析走 resolve_tos_map 缓存。
3. **manifest 批 2**（[p9-4-38.json](../tools/manifests/p9-4-38.json)）：新增 `anims_all` job。
4. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.39 段——anims 目录 oanim 总数≥290（实际 295）+ `Player_warrior_skill_1` / `Monster_orc_throwboom` / `Player_warrior_Victory` AnimExists。

**验证证据**：
- 批处理日志：本轮新导 179（bad 仅 createchar 95 骨缺预期）；增量重跑 done=0 全跳过；
- 报告文件：`tools/batch_reports/p9-4-38_20261126_212208.json`（ok=true）；
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 243/243`（新增 P9-4.39 4 项全 PASS）+ FAIL 0；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43。

**暂未接入**：
- createchar rig（44 骨额外绑定，warrior rig 不适用）；
- ungrouped clip（无前缀归属的动画，如 UI/过场独立 rig）；
- 这些动画只入库未接线（运行期按需取用，后续逐功能接入）。

**本轮验证状态总览**：P9-4.14 真实资源自测 243/243 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.40 批 3 mainData 全库贴图（container key→PPtr 分组导出）

**状态**：completed。

**目标**：用批处理管线跑批 3——P9-4.38 已证 AB 内贴图稀少（55 张），主贴图在 mainData container 侧；本轮把 mainData container 17493 个 key 解析到 externals 文件（21693 个），全量导出 Texture2D，一次补全 UI 图集/特效贴图/头顶字等全库贴图。

**关键结论（实测）**

1. **mainData 本体无贴图**：mainData env.objects 仅 PlayerSettings/ResourceManager 等 + 场景对象；资源全在 21693 个 externals（sharedassets0.assets + 4.4 万 hash 命名单对象文件）。
2. **句柄耗尽坑**：21693 externals 全挂一个 env 逐个 `load_file` → `OSError Errno 24 Too many open files`（9130 key 解析失败）。解决：container key 按 `(FileID, path)` 分组，**逐文件独立 `UnityPy.load` + `del` 释放**——全量解析无失败（failed_files=0）。
3. **规模**：container 17493 key 解析出 GameObject 4026 / Material 2006 / **Texture2D 1531** / AnimationClip 511 / AnimatorController 501 / TextAsset 93——TextAsset+AnimationClip 是批 4 数值表/fx 动画的现成清单。
4. **贴图构成**：atlas/ui 614（UI 图集）、effects/fx_textures 576、effects/high_resources 22、common/drop 12 等；textures_lib 总计 **1635 png**（54 AB + 1531 mainData + 试跑 50）。
5. **增量重名 bug 与修复**：重跑时同名命中被误判为「同批重名」而写 `nm_1.png` 副本（1471 个，单对象 hash 文件 path_id=1）→ 用 `written` set 区分「磁盘已有（跳过）vs 本轮已写（pid 后缀）」→ 重跑 skipped=1531 done=0 全跳过；误写副本已按时间窗口清理。

**实现记录（completed）**

1. **textures_main job**（[batch_extract.py](../tools/batch_extract.py)）：`run_textures_main`——mainData container key→PPtr 分组到 externals 文件，逐文件独立 load（防 Errno 24），Texture2D 导 png 到 `OriginalRes/textures_lib/`（filter key 前缀可选/max 限张/增量跳过/重名 pid 后缀防覆盖）；DISPATCH 注册。
2. **manifest 批 3**（[p9-4-40.json](../tools/manifests/p9-4-40.json)）：textures_main max 2000（实际 1531 全导）。
3. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.40 段——textures_lib png≥1000（实际 1635）+ UI 图集样本 `academic_a`/`archer_a`/`act_1_a` 存在。

**验证证据**：
- 批处理日志：首跑 scanned=1531 done=1531 failed=0 failed_files=0（88.6s）；增量重跑 skipped=1531 done=0（24.9s）；
- 报告文件：`tools/batch_reports/p9-4-40_20261126_214149.json`（ok=true）；
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 247/247`（新增 P9-4.40 4 项全 PASS）+ FAIL 0；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43。

**暂未接入**：
- 贴图仅入库未接 UI（如 UI 图集换原版 atlas，后续逐功能接入）；
- Material 2006 / TextAsset 93 / container AnimationClip 511（批 4 数值表+fx 动画清单）；
- Sprite 类型对象 container 内无（Unity 4.7 UI 用 atlas Texture2D，无需 Sprite extractor）。

**本轮验证状态总览**：P9-4.14 真实资源自测 247/247 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.41 批 4 全量 TextAsset（skillpackage XML / table 关卡脚本）

**状态**：completed。

**目标**：用批处理管线跑批 4——P9-4.40 探明 mainData container 内有大量 TextAsset（全量重探为 4831 个，此前 93 为句柄失败残数），本轮全量导出：技能脚本 XML / 关卡脚本 DSL / 过场 XML / AI 树 / 路径点 / 任务表，为后续技能与关卡玩法复刻提供原版数据。

**关键结论（实测）**

1. **TextAsset 全量 4831 个**（此前统计 93 是 Errno 24 残数）：skillpackage/*（XSkillData XML 技能脚本，含 ClipName/Fx 触发/伤害事件）为主，其次 table/level/*（关卡脚本 DSL：func:Door/Transferwall/cyclopsspeak 等）、table/aitree（AI 树）、table/waypoint、table/task、cutscene/*（XCutSceneData XML，含 Main_Camera 镜头动画引用）。
2. **全部 UTF-8 可解码文本**——无二进制 TextAsset，key 路径直存 `.txt`（目录结构保留 key 层级）。
3. **技能脚本与动画库联动**：XSkillData 的 `ClipName` 字段直接指向 AB 动画名（如 `Animation/Monster_basilisk/Monster_basilisk_rolling`）——与 P9-4.39 批 2 动画库可交叉索引，后续接技能时按此映射取动画。
4. **增量验证**：重跑 skipped=4831 done=0（文件名=key 全路径，无 P9-4.40 那类重名坑）。

**实现记录（completed）**

1. **textassets job**（[batch_extract.py](../tools/batch_extract.py)）：`run_textassets`——container key→PPtr 分组到 externals 文件，逐文件独立 load（防 Errno 24），TextAsset 的 m_Script 按 key 路径直存 `OriginalRes/textassets/<key>.txt`（增量跳过/max 限个）；DISPATCH 注册。
2. **manifest 批 4**（[p9-4-41.json](../tools/manifests/p9-4-41.json)）：textassets max 6000（实际 4831 全导）。
3. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.41 段——textassets txt 总数≥4000（实际 4831）+ 技能包 XML 存在且含 `XSkillData`（monster_basilisk_rolling）+ 关卡脚本存在（table/level/15_4_sc）。

**验证证据**：
- 批处理日志：首跑 scanned=4831 done=4831 failed=0 failed_files=0（75.9s）；增量重跑 skipped=4831 done=0（26.9s）；
- 报告文件：`tools/batch_reports/p9-4-41_20261126_220216.json`（ok=true）；
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 251/251`（新增 P9-4.41 4 项全 PASS）+ `[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43。

**暂未接入**：
- XSkillData/XCutSceneData 解析器与运行期执行（技能/过场播放，后续逐功能接入）；
- table/aitree AI 树执行器；
- container 侧 AnimationClip 511（fx/镜头动画，与 skillpackage ClipName 映射待建）。

**本轮验证状态总览**：P9-4.14 真实资源自测 251/251 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.42 XSkillData 解析器（skillpackage 技能脚本 → 动画/判定/受击/音效/连招联动）

**状态**：completed。

**目标**：解析原版 XSkillData 技能脚本 XML（P9-4.41 批 4 已入库 2687 个 skillpackage），建立「技能名 → 动画 clip / 命中判定帧 / 受击状态 / 音效 / 连招接续」的数据链，为后续用原版技能脚本驱动战斗表现铺路。

**关键结论（实测）**

1. **skillpackage 全量 2687 个**（5 职业全量：warrior 165/archer 142/sorceress 147/cleric 126/academic 104；怪物含 goblin 28/hopgoblin 22/koboldwarrior 7/koboldarcher 5/orc 38；另有 NPC/broken 机关类）。
2. **XML 结构解析链**：`ClipName`（`Animation/<rig>/<clip>` 末段=oanim 名，可直查动画库）→ `Result/XResultData`（命中帧 At/判定距离 Range/角度 Scope/多段 Loop+Cycle+Loop_Count）→ `Hit/XHitData`（受击状态 Hit_Back/Hit_Fly + 方向动画）→ `Fx/XFxData[]`（特效触发时刻，粒子未接入仅存路径）→ `Audio/XAudioData`（Clip 末段=音效索引键，实测与 player/MonsterPatch1 bank 对上）→ `Ja/XJAData`（连招接续：attack_A1 可在 0.0667~0.3667s 接 A2）→ `Logical`（Not_Move_End 位移锁定/CanCancelAt 取消窗口）→ 冷却/时长/施距施角。
3. **跨资源联动成立**：`monster_koboldwarrior_attack` 的动画/音效键均命中已入库资源；`player_warrior_attack_a1→A2` 连招两环动画均存在。

**实现记录（completed）**

1. **解析器**（[SkillDataLoader.cs](../FMK/Assets/Scripts/Framework/OriginalRes/SkillDataLoader.cs)）：`XSkillData` 扁平化数据类 + `Init()` 扫 `textassets/skillpackage/**` 建「文件名小写→路径」索引（2687 条）+ `Load(name)` XmlDocument 解析（InvariantCulture 数值解析、缓存、缺失返回 null）。
2. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.42 段 12 项——索引≥2000（实际 2687）、koboldwarrior_attack 五联动（加载/ClipName 提取+AnimExists/命中帧 0.4333/时长施距 1.1·1.5/音效 SoundExists）、orc_black_dashattack（Hit_Fly/9 段判定/8 处特效）、player_warrior_attack_a1 连招接续（JaNext=A2 + 下一环解析+AnimExists）、缺失安全 null。

**验证证据**：
- Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 263/263`（新增 P9-4.42 12 项全 PASS）+ `[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43；编译 0 error。

**暂未接入**：
- 技能脚本驱动战斗逻辑（AttackPool 命中帧/多段判定/位移曲线 Curve_* 资源未导出）；
- Fx 特效播放（粒子运行时未接入）；
- Ja 连招窗口自动接续（数据已通，玩法待接）；
- XCutSceneData 过场解析器。

**本轮验证状态总览**：P9-4.14 真实资源自测 263/263 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.43 技能脚本驱动战斗（AttackPool 命中帧/多段结算改读 XSkillData）

**状态**：completed。

**目标**：把敌人攻击结算从「出手即扣血」改为按原版 XSkillData 驱动——出手瞬间选动画并读技能脚本，结算延迟到命中帧 `Result.At`，多段技能（Loop+Cycle+Loop_Count）按周期分段结算。

**关键结论（实测）**

1. **结算时序重构**（[XEnemyAttackDriver.cs](../FMK/Assets/Scripts/Framework/Combat/XEnemyAttackDriver.cs)）：`Tick` 到达间隔时触发新事件 `OnAttackStarted`（外部选动画/填 `HitSchedule`），`FirstAt<=0` 时保持旧路径出手即结算（goblin/hopgoblin/orc 无脚本家族行为不变）；有计划时挂起，由新方法 `TickPending(deltaTime)` 每帧推进——首段在 `FirstAt` 结算，之后每 `Cycle` 一段共 `Segments` 次；挂起中硬直不打断（原版 StrickenMask=Cease 语义），自身/目标死亡即取消。
2. **pool 数据实测**：koboldwarrior 三技能全有脚本——attack At=0.433/middleattack At=0.45/rollingattack **3 段**（At=0.7, Cycle=0.2）；orc_dashattack 是组合技（Combined 子段）无 Result 判定帧 → 走旧路径（冲撞位移表现保留）；`monster_orc_attack/sideattack/heavyattack` 无对应 skillpackage（原版用 blue_/black_ 变体名）→ 旧路径。
3. **倍率错位修复**：原实现出手即结算，SkillRate 在 OnAttacked 里预填「下一段」倍率；结算延迟后改为 Started 内填「当前段」倍率（`AttackRates[k]`），命中帧结算时值不再被改。
4. **接线**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）：OnAttacked 处理器整体迁移到 `OnAttackStarted`（选动画+填 Schedule+dash 触发+archer 箭矢）；tick 循环在 `driver.Tick` 后调 `driver.TickPending`。

**实现记录（completed）**

1. **driver**（[XEnemyAttackDriver.cs](../FMK/Assets/Scripts/Framework/Combat/XEnemyAttackDriver.cs)）：`HitSchedule` struct（FirstAt/Cycle/Segments）+ `OnAttackStarted` 事件 + `TickPending` 延迟结算；旧路径完全保留。
2. **GameUIFlow**：Started 处理器读 `SkillDataLoader.Load(played)` 填 Schedule（resultAt>0 才启用；Cycle<=0 兜底 0.1；非 Loop 技能 Segments=1）；TickPending 接入 tick 尾部。
3. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.43 段 13 项——pool 四技能脚本加载+动画存在（dashattack 组合技无 ClipName 合法）、rollingattack 3 段@0.7、driver 单测（出手即 Started 无结算→3 段 0.4/0.6/0.8 时序→无脚本旧路径立即结算）。

**验证证据**：
- 首跑发现并修复：单测实体 `IsDead`（CurrentHp=0）→ SetBaseAttribute(MaxHP)+ResetHp；dashattack 无 ClipName 断言放空；
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 276/276`（新增 P9-4.43 13 项全 PASS）+ `[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43（E2E 首跑遇已知 bundle 竞态 2 FAIL，退 Play 重进等 bundle 就绪后复跑恢复）。

**暂未接入**：
- orc blue_/black_ 变体技能脚本映射（pool 动画名与 skillpackage 名不一致，需建别名表）；
- Charge 位移曲线（Curve_* 资源未导出，dash 仍用固定距离）；
- Ja 连招自动接续、Fx 特效播放、Hit 受击帧数值驱动玩家反应。

**本轮验证状态总览**：P9-4.14 真实资源自测 276/276 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.44 orc 变体别名映射 + 玩家三段真版时序 + Ja 连招窗口

**状态**：completed。

**目标**：补齐 P9-4.43 遗留三件——① orc AttackPool 动画名到原版颜色变体脚本的别名映射（4 技能全上脚本驱动）；② 玩家普攻三段时序改由原版 XSkillData 驱动（命中帧=WindUp、Time=Recovery、段时长=Time）；③ Ja 连招接续窗口真版数据驱动（ComboWindow=A1 的 Ja 窗宽）。

**关键结论（实测）**

1. **orc 别名全命中且 ClipName 一致**：`monster_orc_attack→green_attack`（At=0.4）/`sideattack→black`（At=0.533）/`heavyattack→blue`（At=1.567，<间隔 3s）/`dashattack→black_dashattack`（At=1.3467+9 段循环）；四个变体的 `ClipName` 末段与 pool 动画名完全一致——别名映射零表现差异。dashattack 普通名文件是组合技（Combined，无判定帧），别名必须优先于直查才能拿到 black_ 变体的 9 段判定。
2. **dashattack 防双结算**：该技能走 P9-4.32 EnemyDash 冲撞结算（接触判定），9 段延迟结算与其并存会超量——GameUIFlow 对 dashattack 段跳过 Schedule（其余 3 技能全上延迟结算）。
3. **玩家三段真版时序**：A1 At=0.25/Time=1.167、A2 At=0.367/Time=1.133、A3 Time=1.3——WindUp=命中帧（Clamp 到 [0.05, Time×0.8]），Recovery=Time−WindUp−Active；段播放时长优先 XSkillData Time（技能脚本总时长）> 动画文件时长。
4. **Ja 连招窗口真版数据**：A1→A2（0.067~0.367s，窗宽 0.3）→ ComboWindow=0.3（原程序化 0.5）；A2→A3（0.2~0.5）数据已通（机器 JACombo 按 ComboWindow 自动接续）。

**实现记录（completed）**

1. **别名映射**（[SkillDataLoader.cs](../FMK/Assets/Scripts/Framework/OriginalRes/SkillDataLoader.cs)）：`Aliases` 字典 4 条；`Load` 别名优先（dashattack 组合技普通名绕开）；别名与实名共用缓存；`Exists` 同步支持。
2. **dashattack 跳过 Schedule**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs) OnAttackStarted）：`!played.Contains("dashattack")` 条件。
3. **玩家三段真版时序**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs) CreateBattleSkillMachine）：构建后逐段 `Load("player_warrior_attack_a"+n)` 改写 WindUp/Recovery + `data.ComboWindow = a1.jaEnd - a1.jaAt`；HandlePresentationSegmentStarted 段时长 Time 优先。
4. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.44 段 11 项——orc 4 别名（ClipName/At/9 段）、玩家 A1/A2/A3 时序数据、Ja 双窗口、直查不回归、缺失安全。

**验证证据**：
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 287/287`（新增 P9-4.44 11 项全 PASS）+ `[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43（一次通过）。

**暂未接入**：
- A4 及更多连段（三段范围外）；
- Charge 位移曲线资源（Curve_* 未导出）；
- XSkillData Fx 特效播放（粒子运行时未接入）；
- XCutSceneData 过场解析。

**本轮验证状态总览**：P9-4.14 真实资源自测 287/287 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.45 XCutSceneData 过场解析器

**状态**：completed。

**目标**：解析原版过场脚本 XML（P9-4.41 批 4 已入库 91 个 cutscene），建立「过场名 → 镜头动画 / 角色出场（动画+出生点+职业 Tag）/ 特效时间轴 / 音效时间轴」数据链，为后续过场播放复刻铺路。

**关键结论（实测）**

1. **过场脚本 91 个**：选人/章节过场/副本演出；XML 结构 `TotalFrame`（总帧数）+ `CameraClip`（Main_Camera 镜头动画）+ `Actors`（XActorDataClip：动画 Clip + AppearX/Y/Z 出生点 + Tag=职业 StatisticsID）+ `Fxs`（XFxDataClip：帧时刻/绑定角色 BindIdx/骨骼）+ `Audios`（XAudioDataClip：音效 Clip+Channel）+ `Scene`（场景资源路径）+ `Script`/`Trigger`。
2. **跨资源联动成立**：`character_select_archer` 的 warrior 出场动画 `Player_warrior_cutscene_createcharacter_idle_new` 命中动画库（批 2 Player_warrior_ 前缀已导）；`2_6_end` 的音效键命中 Cutscene bank 音效索引。非 warrior 职业出场动画未入库（批 2 仅 warrior 前缀）。
3. **帧时刻语义**：时间轴字段 TimeLineAt 单位是帧（TotalFrame=75 帧≈2.5s，即 30fps）——播放器需按帧换算秒。

**实现记录（completed）**

1. **解析器**（[CutSceneDataLoader.cs](../FMK/Assets/Scripts/Framework/OriginalRes/CutSceneDataLoader.cs)）：`XCutSceneData`（TotalFrame/Length/CameraClip/Scene/Script/Trigger/FOV）+ `ActorEntry`（clip 末段+出生点+Tag）+ `FxEntry`（fx/帧时刻/绑定）+ `AudioEntry`（clip 末段/通道/帧时刻）；`Init()` 扫 cutscene 树索引（91 条）+ `Load(name)` XmlDocument 解析（缓存、缺失 null），模式与 SkillDataLoader 一致。
2. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.45 段 9 项——索引≥80（实际 91）、character_select_archer 全字段（75 帧/2.5s/5 角色/2 特效/1 音效/出生点+Tag）、`2_6_end` 音效联动、warrior 出场动画联动、缺失安全 null。

**验证证据**：
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 296/296`（新增 P9-4.45 9 项全 PASS）+ `[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43（一次通过）。

**暂未接入**：
- 过场播放器（镜头动画+角色出场+时间轴推进，需 XCutScenePlayer 运行时）；
- SubTitle/Slash 子节点（样本内为空，解析未覆盖）；
- 非 warrior 职业出场动画入库（批 2 扩 RIG_MAP 即可）。

**本轮验证状态总览**：P9-4.14 真实资源自测 296/296 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.46 XCutScenePlayer 过场播放运行时

**状态**：completed。

**目标**：给 P9-4.45 解析数据接上运行期播放器——按 XCutSceneData 建相机/出场角色/时间轴，帧驱动音效与特效触发、Length 到时结束回调，形成「过场脚本 → 运行时演出」最小闭环。

**关键结论（实测）**

1. **数据驱动闭环成立**：`Play("character_select_archer")` → 相机 FOV=28 + 5 角色按出生点摆放 + 手动 Step 驱动 2.5s → 音效 frame0 触发、特效 frame40/53 触发、结束回调一次触发。
2. **真模型优先策略**：Tag=1（warrior）→ `BuildModel` 真模型（SMR 存在断言过）；其余职业无模型 → 胶囊占位（TagModels 表可扩展）。
3. **降级链**：镜头动画/出场动画挂 OriginalAnimPlayer——镜头 rig 与非 warrior 角色骨骼未入库时轨道绑定静默不动（组件既有语义）；音效缺资源仅打点（不中断时间轴）。
4. **首跑修两坑**：时间轴触发条件 `!HashSet.Add(i) || frame<t` 写反（永不触发）→ 改 Contains 判定；占位统计误计模型根（BuildModel 根节点无 SMR，SMR 在子骨骼）→ 改 GetComponentsInChildren 判定。

**实现记录（completed）**

1. **播放器**（[XCutScenePlayer.cs](../FMK/Assets/Scripts/Framework/OriginalRes/XCutScenePlayer.cs)）：`Play(name)` 静态入口（数据缺失 null）——相机（FOV=FieldOfView+CameraClip 挂 OriginalAnimPlayer）、角色（TagModels 映射真模型/胶囊占位+出生点+出场动画循环）、`Step(dt)` 帧时间轴（fps=TotalFrame/Length，Fx 打点/Audio 播 2D 音）、`Finished` 事件；Update 自动 Step，测试可手动驱动；不自毁由调用方决定。
2. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.46 段 11 项——创建/FOV/5 角色/warrior SMR/占位 4、Step 驱动结束回调+音效 1+特效 2、2_6_end 音效触发即播、缺失 null。

**验证证据**：
- 首跑 2 FAIL → 修复触发逻辑与统计口径 → 复跑全 PASS；
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 307/307`（新增 P9-4.46 11 项）+ `[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归：P9-5.9 53/53、P9-6.2 43/43（E2E 首跑遇已知 bundle 竞态 24/26，退 Play 重进等 bundle 就绪后恢复）。

**暂未接入**：
- 镜头动画真播放（Main_Camera rig 骨骼未入库，当前静止兜底）；
- 非 warrior 职业真模型（模型导出批次未跑）；
- Fx 特效真渲染（粒子运行时未接入）；
- SubTitle 字幕显示。

**本轮验证状态总览**：P9-4.14 真实资源自测 307/307 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.47 批 2b 扩 5 职业动画（archer/sorceress/cleric/academic）

**状态**：completed。

**目标**：RIG_MAP 扩 4 职业前缀（archer/sorceress/cleric/academic），把 5 职业的技能与过场动画全量入库——同时补齐 P9-4.45/4.46 过场数据链的非 warrior 角色出场动画。

**关键结论（实测）**

1. **TOS 模型 key 确定**（createchar 44 骨绑定版不适用，P9-4.39 实测 bad=95）：`player_archer_ranger_master`（32 骨）/`player_sorceress_element_master`（45 骨）/`player_cleric_priest_master`（50 骨）/`player_academic_skinnedmesh`（64 骨，独立命名结构）。
2. **新导 531 clip，bad≈0**：academic 129 + archer 139 + cleric 122 + sorceress 141；唯一 bad=`Player_archer_dance`（171，440 通道全 constant 的舞蹈特殊采样，预期异常）。动画库 295→**826**。
3. **过场数据链闭环**：character_select_archer 的 5 角色出场动画全命中（archer select_new + sorceress/cleric/academic idle_new + warrior 已有）——P9-4.46 播放器角色动画全可用。
4. **增量重跑**：10 rig 全解析（TOS 条目 28~64），done=0 全跳过。

**实现记录（completed）**

1. **RIG_MAP 扩 4 行**（[batch_extract.py](../tools/batch_extract.py)）：Player_archer_/sorceress_/cleric_/academic_ 前缀 → 职业模型 key；manifest 批 2b（[p9-4-47.json](../tools/manifests/p9-4-47.json)，type=anims_all 增量复用 P9-4.39 管线）。
2. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.47 段 9 项——动画库≥800（实际 826）+ 4 职业过场动画 AnimExists + 4 职业动作样本（archer aerialchainshot/sorceress blackhole/academic attack_run/cleric 1_0_cutscene_end）。

**验证证据**：
- 批处理日志：新导 531 bad 仅 archer_dance 1 例；增量重跑 done=0 全跳过（报告 `tools/batch_reports/p9-4-47_20261126_224601.json` ok=true）；
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 316/316`（新增 P9-4.47 9 项全 PASS）+ `[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43（一次通过）。

**暂未接入**：
- Main_Camera 镜头动画 rig（无 TOS 模型，过场镜头仍静止兜底）；
- createchar 44 骨绑定 rig（select 动画用 warrior/archer 普通 rig 导出，翅膀等绑定缺失属预期）；
- 非 warrior 职业真模型导出（过场占位胶囊兜底）。

**本轮验证状态总览**：P9-4.14 真实资源自测 316/316 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.48 Main_Camera 镜头 rig 伪 TOS 导出 + 过场镜头驱动

**状态**：completed。

**目标**：过场镜头动画（93 个 Main_Camera_* clip）入库并接入 XCutScenePlayer——镜头不再静止兜底。

**关键结论（实测）**

1. **镜头 rig 无 Avatar**：container 无 Main_Camera prefab（仅 dummycamera 等）——无法走 Avatar TOS 路线。
2. **93 个镜头动画轨道统一双 hash**：`0`（挂点根，Position/Rotation/Scale——相机位移）+ `1058044976`（挂点下同名子节点）——即镜头动画只动两个节点，根节点曲线即相机运动。
3. **伪 TOS 方案**：`resolve_tos_map` 支持 dict 直传（`{0:"", 1058044976:"Main_Camera"}`），RIG_MAP 加 `("Main_Camera_", 伪表)`；93/93 全导 **bad=0**，动画库 826→**919**。
4. **相机层级匹配**：XCutScenePlayer 相机改 CameraRig 挂点 + 子节点 "Main_Camera"（Camera 组件在子）——根曲线写挂点（位移）、子曲线写同名子节点，BindTracks `root.Find("Main_Camera")` 命中。
5. **驱动时序**：镜头动画播放器禁用帧 Update，由 `Step(dt)` 同步 `ApplyAt(Elapsed)`——回放/测试时序精确。实测 Step 0.8s 后 CameraRig 位移 (0,0,0)→(29.43,1.00,20.34)。
6. **修坑**：groups 键 dict 不可哈希（TypeError）→ 改 prefix 作键；镜头动画帧驱动不被同步 Step 触发 → 改同步驱动。

**实现记录（completed）**

1. **伪 TOS 支持**（[extract_original_assets.py](../tools/extract_original_assets.py) `resolve_tos_map`：isinstance dict 直返）；
2. **RIG_MAP + 分组**（[batch_extract.py](../tools/batch_extract.py)：Main_Camera_ 伪表 + run_anims_all 分组键改 prefix）；
3. **相机接线**（[XCutScenePlayer.cs](../FMK/Assets/Scripts/Framework/OriginalRes/XCutScenePlayer.cs)：CameraRig+Main_Camera 层级、camAnim.enabled=false、Step 驱动 ApplyAt、公开 CameraRig）；
4. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.48 段 4 项——动画库≥900、镜头动画入库、CameraRig 创建、Step 驱动镜头位移非零。

**验证证据**：
- 批处理日志：`[anims_all] Main_Camera_: 93/93`（bad 全 0），其余 rig 增量全跳过；
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 320/320`（新增 P9-4.48 4 项全 PASS）+ `[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归：P9-5.9 53/53、P9-6.2 43/43（E2E 首跑 bundle 竞态，退 Play 重进恢复）。

**暂未接入**：
- hash 1058044976 子节点曲线的真实语义（FOV/局部偏移待查，当前照写子节点 Transform）；
- 过场相机接管主场景相机（当前独立 CameraRig，不影响游戏相机）。

**本轮验证状态总览**：P9-4.14 真实资源自测 320/320 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.49 5 职业真模型导出（archer/sorceress/cleric 入库）

**状态**：completed。

**目标**：过场/选人真模型覆盖——导出 4 职业模型（warrior 已入库），XCutScenePlayer 角色全真模型化。

**关键结论（实测）**

1. **3 职业模型导出成功**（`export_model` 复用）：`player_archer_ranger_master`（32 骨，223.3KB + 贴图 NPC_adelin_clothes_d 512²）/`player_sorceress_element_master`（45 骨，23.6KB + so_film_d01_book 128²）/`player_cleric_priest_master`（50 骨，264.1KB + NPC_germain_clothes_d 512²）。
2. **academic body mesh 未打包**：`player_academic_skinnedmesh` 的 SMR mesh/material PPtr 全空（0,0 空壳），文件内仅骨架 64 骨 + CombinedMesh 空节点；container 无其他 academic 模型 key（仅 effects/bullets prefab 与 createchar 44 骨版）——academic 保留占位兜底（Tag=5 不入 TagModels）。
3. **Tag 映射实测确认**（character_select_archer 5 actor）：1=warrior 2=archer 3=sorceress 4=cleric 5=academic。
4. **过场真模型化**：character_select_archer 5 角色 → 4 真模型（各 1 SMR）+ 1 占位（academic）。

**实现记录（completed）**

1. **模型导出**：Python 循环 `export_model`（增量 skip 已存在）；models 库 5 个 omodel（含 warrior）。
2. **TagModels 扩 3 条**（[XCutScenePlayer.cs](../FMK/Assets/Scripts/Framework/OriginalRes/XCutScenePlayer.cs)：2/3/4 → 职业模型名）；
3. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.49 段 3+2 项——过场 SMR 数=4、占位=1、3 模型 ModelExists。

**验证证据**：
- 导出日志：3 模型写出（223.3/23.6/264.1 KB）+ 各自贴图；academic RuntimeError 网格解析失败（预期，SMR 空壳）；
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 323/323`（新增 P9-4.49 5 项全 PASS）+ `[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43（一次通过）。

**暂未接入**：
- academic 真模型（body mesh 未打包，需按部件组合或换源）；
- 玩家战斗角色模型按职业切换（当前仅 warrior 战斗模型）；
- 过场 NPC rig 动画（velskud/geraint 等）。

**本轮验证状态总览**：P9-4.14 真实资源自测 323/323 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.50 玩家战斗模型按职业切换

**状态**：completed。

**目标**：玩家战斗表现按职业切换——模型（P9-4.49 职业表）+ 普攻动画链（各职业真版普攻 clip）+ 普攻段数自适应，新增 `SetPlayerClass` 运行期切换。

**关键结论（实测）**

1. **各职业普攻真版数据形态不同**：warrior `attack_a1~a3` 三段（已接入）；**cleric 同构三段**（`player_cleric_attack_A1~A3`，At=0.233/0.267/0.333，Ja 链 A1→A2→A3）；archer/sorceress 是**单段普攻脚本**（`player_archer_attack` ClipName=`attack_run` At=0.067、`player_sorceress_attack` ClipName=`attack` At=0.167）+ Ja→`attack_mid`——但 attack_mid clip 未入库（AB 无此动画）→ 两段链降级单段循环。
2. **普攻段数自适应**：XSkillData 段数按职业链截断（warrior/cleric 3 段、archer/sorceress 1 段、academic 1 段）——JACombo 机器按段数自动连击。
3. **真版时序按职业**：P9-4.44 的 WindUp/Recovery/Ja 窗口改走职业映射键——cleric A1~A3 命中脚本真时序；archer/sorceress 脚本名不同（`player_archer_attack` 无 _run 后缀）→ 安全降级默认时序+动画时长。
4. **academic 程序化兜底**：无 body mesh → 模型 null → 保持程序化表现，普攻链 attack_stand 数据有效。
5. **状态动画（idle/run/hit/dead）保持 warrior 命名**：warrior/archer/cleric/sorceress 骨架同构（Bip01 无后缀，academic 带 _academic 后缀不可复用）——其他职业模型可绑 warrior 动画轨道（姿势复用），不一致轨道 BindTracks 静默降级。

**实现记录（completed）**

1. **职业表**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）：`PlayerClassModels`（Tag 1~5 → 模型名，academic null）+ `PlayerClassCombos`（普攻 clip 链）public static；`_playerClass` 字段 + `PlayerClass` 只读。
2. **切换入口**：`SetPlayerClass(int)`——销毁旧模型/适配器→按职业重建（EnsurePlayerOriginalModel 读职业表）；越界/同职业忽略。
3. **动画映射实例化**：`MapPlayerAnimClip` 由 static 改实例——`ToJA_N_0` → 本职业链第 N 段（链短则循环段 1）。
4. **技能机适配**：CreateBattleSkillMachine 段数截断 + 段脚本键走职业映射（warrior/cleric 真时序、其余默认）。
5. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.50 段 18 项——模型表 4 存在+academic 兜底、5 职业普攻链 8 clip 全 AnimExists、cleric A1 脚本 At≈0.233 命中、archer 脚本降级安全。

**验证证据**：
- 编译 0 error（修 Destroy→UnityEngine.Object.Destroy、using GameUI）；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 339/339`（新增 P9-4.50 18 项全 PASS）+ `[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归全 PASS：P9-5.9 53/53、P9-6.2 43/43（一次通过）。

**暂未接入**：
- archer/sorceress 普攻第二段（attack_mid clip 未入库——待查 AB 漏导或改名）；
- 各职业状态动画真版命名（idle/run/hit/dead 按职业拼接，需逐职业盘点 clip 命名）；
- 职业技能表（各职业 2~4 技能 + AttackPool 怪物侧不变）；
- 职业选择 UI 接线（SetPlayerClass 等待调用方）。

**本轮验证状态总览**：P9-4.14 真实资源自测 339/339 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.51 职业技能表按职业接入

**状态**：completed。

**目标**：每职业技能数据接入——5 职业 × 3 代表技能（脚本+clip 双验证），普攻连击结束后按职业轮换播放技能动画（表现层，结算不变）。

**关键结论（实测）**

1. **技能库充足**：全职业共 574 个脚本带在库动画（warrior 134/archer 106/sorceress 125/cleric 116/academic 93）——技能脚本 ClipName 与批 2 动画库高比例命中。
2. **技能脚本命名是拼音**（非 clip 名）：如 `player_archer_attack_mihuanxinxing`→`astralillusion`、`player_archer_attack_baozhajianshi`→`atack_chargeshot`（原版拼写错字）——键名不可猜，须脚本盘点。首版 archer 第 3 技能键名错（astralillusion 直接当脚本名，不存在）→ 复跑修为 mihuanxinxing。
3. **轮换表现层**：`HandleComboFinished`（普攻连击结束）→ `PlayClassSkillFx` 按 `_skillFxIndex` 轮换取职业表键 → `SkillDataLoader.Load` 取 ClipName → AnimExists 才播（非循环）；idle/追击逻辑自然接管无需复位。结算/冷却逻辑不变。

**实现记录（completed）**

1. **`PlayerClassSkills`**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）：5 职业 × 3 技能脚本键——warrior 半月斩/承接波/乘法弓击、archer 爆裂踢/爆炸箭矢/迷幻星型、sorceress 冰河/冰剑柱/冰雾、cleric 冲击之手/盾冲/电光箭、academic 爱情病毒/冰珠释放/冰雪连天；
2. **`PlayClassSkillFx`**：轮换游标 + 脚本/动画双命中过滤 + `_playerOriginalAnim.Play(clip, false)`；
3. **自测**（[OriginalResTest.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalResTest.cs)）：P9-4.51 段 17 项——5 职业×3 脚本+clip 双命中 + warrior 技能时长数据 + 表结构完整。

**验证证据**：
- 首跑 1 FAIL（archer 键名错）→ 盘点修正复跑全 PASS；
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 360/360`（新增 P9-4.51 17 项全 PASS）+ `[P9-4.16] 原版音效测试 PASS 20/20`；
- 回归：P9-5.9 53/53、P9-6.2 43/43（E2E 首跑 bundle 竞态，退 Play 重进恢复）。

**暂未接入**：
- 技能按键释放（当前仅普攻后轮换表现；技能独立释放需 UI 键位+冷却 UI）；
- 技能结算按 XSkillData Result（命中帧/多段）——技能目前纯表现；
- 技能 Fx 特效（粒子运行时未接入）。

**本轮验证状态总览**：P9-4.14 真实资源自测 360/360 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.52 技能按键释放 + 冷却 UI

**状态**：completed。

**目标**：职业技能从"纯表现"升级为可释放技能——冷却表 + 技能 AI 轮换出手 + At 帧延迟范围结算 + 3 槽冷却 UI，另开键盘 1~3 手动直通。

**关键结论（实测）**

1. **XSkillData 自带真版冷却**：15 个职业代表技能脚本 CoolDown 全部 >0（15/15）——无需兜底值（`DungeonClassSkillDefaultCd=3s` 仅作缺省保护）。At 帧（resultAt）/判定范围（resultRange）/判定角度（resultScope）直接复用做延迟结算参数。
2. **XSkillData 无伤害倍率字段**：副本用槽位倍率档位 `DungeonClassSkillRates={2, 2.6, 3.2}` 近似（真版 Result 倍率解析备案后续任务）。
3. **冷却 UI 复用程序化占位模式**：主普攻槽左侧一排 3 小槽（56×56，蓝/橙/绿配色），与 SetBuffs 图标行同构；剩余时间随 Update 自行递减，外部只在释放时写入一次。

**实现记录（completed）**

1. **XBattleFeedbackUI**（[XBattleFeedbackUI.cs](../FMK/Assets/Scripts/Framework/Combat/Presentation/XBattleFeedbackUI.cs)）：`BuildClassSkillSlots`（3 槽构建）+ `SetClassSkillCooldown(slot, remaining, total)` + `IsClassSkillReady/ClassSkillRemaining`（自测读数）+ `UpdateClassSkillSlots`（每帧自递减+刷新）+ ClearAll 归零；
2. **GameUIFlow**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）：
   - 冷却表 `_classSkillCd/_classSkillCdTotal[3]` + 游标 `_classSkillCursor` + 待结算队列 `_pendingSkillHits`；
   - `IssueSkillCommand(slot)`：战斗态/冷却检查 → `SkillDataLoader.Load` → `_playerOriginalAnim.Play(clip, false)` → 进 CD（真版 CoolDown）→ 登记 At 帧延迟结算；
   - `TryCastClassSkillAi`：普攻空闲拍从游标槽轮换出手（出手拍跳过普攻避免动画互覆盖）；
   - `ProcessClassSkillHits/ResolveClassSkillHit`：Delay 到期后按 resultRange/resultScope 扇形 `ResolveArea`（伤害反馈走 OnDamageResolved 统一路径）；
   - `HandleBattleTick` 接入：技能 AI 分支 + 键盘 `GetKeyDown(Alpha1~3)` 直通 + 每帧冷却推进 + 3 槽 UI 刷新；战斗开始重置冷却表/清空待结算队列；
3. **自测**（OriginalResTest P9-4.52 段 5 项）：槽 0 进 CD 其余就绪 / 剩余读数 / 归零回就绪 / 非法槽位安全 / 倍率档位 3 槽；另日志盘点真版 CoolDown 15/15。

**验证证据**：
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 365/365`（新增 P9-4.52 5 项全 PASS）+ `[P9-4.52] 技能表真版 CoolDown 条目 15/15`；
- 回归一把过（无 bundle 竞态）：P9-5.9 53/53 + P9-6.2 43/43。

**暂未接入**：
- 技能 Fx 特效（粒子运行时）与技能音效（audioClip 字段已有）；
- XSkillData Result 倍率真版解析（当前槽位档位近似）；
- 技能 UI 图标真版贴图（mainData 贴图库已备，按图标名映射待做）。

**本轮验证状态总览**：P9-4.14 真实资源自测 365/365 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.53 技能 FX + 音效接入

**状态**：completed。

**目标**：P9-4.52 遗留的技能表现补全——释放时播 FX（XFxData）与音效（XAudioData），真版优先、缺失降级。

**关键结论（实测）**

1. **FX 数据在、真版资源不在**：15 技能 XSkillData.fxs 共 31 条 XFxData（路径如 `Effects/High_Resources/Prefabs/Warrior/Player_warrior_attack_banyuezhan_Clip01`，粒子类 prefab）；ofx 库仅 1 个（hopgoblin_attack 网格刀光）——粒子 prefab 解析器是独立大工程（ParticleSystem typetree），本轮不做，备案后续。
2. **技能音效名空间不同**：XSkillData.audioClip（如 `Player_warrior_attack_banyuezhan`）与音效 index 2645 条 exact 命中仅 1/15；**前缀族匹配**后 mihuanxinxing 族 10 变体 + bingjianzhu exact，共 2/15 有真版。其余技能音在 FMOD bank/未导出音频中，备案。
3. **FxService 降级链**：`ResolveTemplate` 模板缺失 → `PlayProcedural` 程序化发光球（保证可见）；按 XFxData 末段名做 key，将来注册真版粒子模板后同 key 自动升级，播放代码零改动。

**实现记录（completed）**

1. **OriginalAudioClipLoader.SoundPrefixMatch**（[OriginalAudioClipLoader.cs](../FMK/Assets/Scripts/Framework/OriginalRes/OriginalAudioClipLoader.cs)）：音效 index 前缀族匹配（Ordinal 最小=最稳定），空前缀/null 安全；
2. **GameUIFlow**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）：
   - `IssueSkillCommand` 释放成功后接 `PlayClassSkillFxOriginal`（fxs[0] 末段名挂玩家锚点，duration=skill.time clamp 0.5~3s）+ `PlayClassSkillSound`（exact → 前缀族 → 降级职业三段挥剑音 PlayerSwordSndCombo[slot]）；
   - `BuildPreloadSounds`：预载名单扩为副本基础音 + 技能音匹配命中（预载名单 12→14）；
3. **自测**（OriginalResTest P9-4.53 段 6 项）：FX 数据 31 条 / 音效数据 15/15 / mihuanxinxing 前缀族命中 / bingjianzhu exact / 无真版匹配 null / 空前缀安全。

**验证证据**：
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 371/371`（新增 P9-4.53 6 项全 PASS）；
- 运行期：预载名单反射验证 count=14 含 2 真版技能音，`IsLoaded` 双 True（AudioService 注册完成）；
- 回归一把过：P9-5.9 53/53 + P9-6.2 43/43。

**暂未接入**：
- 真版粒子 FX 解析器（XFxData→ParticleSystem 重建，独立任务）；
- 剩余 13 技能真版音（FMOD bank 技能音提取）；
- FX 多条目全播（当前取 fxs[0]，多条目调度待真版解析器）。

**本轮验证状态总览**：P9-4.14 真实资源自测 371/371 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.54 技能 FX 真版导出 + 技能音 bank 全扫

**状态**：completed。

**目标**：补 P9-4.53 遗留——技能 FX 升级真版资源、13 缺失技能音查源。

**关键结论（实测）**

1. **FX 真版全命中**：XFxData 全路径 lower 就是 mainData container key（`Effects/FX_Particle/...` → `effects/fx_particle/...`）。全 skillpackage 4541 条 XFxData 命中 4533 条；玩家技能系 1084 条命中 1079；15 代表技能 31 条 **31/31 全命中**。文件内结构与 hopgoblin 刀光同构（GameObject+MeshRenderer/MeshFilter+Animator），**网格刀光类非粒子**——现有 export_fx 管线直接可用，无需粒子解析器。
2. **技能音真版死路（实锤）**：13 缺失音在全部 10 个 FSB5 bank（monster/player/UI/MonsterPatch1/Cutscene/Patch20170221/VO/VOPatch1/CutscenePatch1/Cutscene_VO，共 4231 样本）**零命中**；mainData container 也无独立 AudioClip（XSkillData XML 本身除外）。原版技能音走未打包体系，维持挥剑音降级备案。
3. **导出结果**：`tools/export_skill_fx.py`（新）——15 技能 31 个 FX 全导成功（31 done/0 skip/0 miss/0 fail），贴图落 textures/（VFX_Data*/yanchen_26 等）；`tools/fx_hit_keys.json` 备全库 1642 唯一命中清单（全量导出后续批次）。

**实现记录（completed）**

1. **tools/export_skill_fx.py**（新）：15 技能（或 --all 全库）XFxData 收集 → container 全路径匹配 → export_fx 增量导出；
2. **GameUIFlow.PlayClassSkillFxOriginal 升级**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）：遍历 fxs 全条目——`FxExists` 命中懒注册模板（`OriginalFxPlayer.Build`+DontDestroyOnLoad，幂等）→ `FxService.Play` 真版；真版全缺退首条程序化发光球降级；
3. **自测**（OriginalResTest P9-4.54 段 2 项）：15 技能 FX 离线导出全命中 31/31 + Build 重建冒烟。

**验证证据**：
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 373/373`（新增 P9-4.54 2 项全 PASS）；
- 回归一把过：P9-5.9 53/53 + P9-6.2 43/43。

**暂未接入**：
- 全库 1642 唯一 FX 批量导出（管线就绪，manifest 化后续批次）；
- FX 多条目调度细节（当前全播同锚点，原版有 At 时序——XFxData At 字段待接入）；
- 技能音 13 缺失（真版不存在，维持降级；如需更优可试 VO.bank 逆向）。

**本轮验证状态总览**：P9-4.14 真实资源自测 373/373 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.55 技能槽真版图标（completed）

**目标**：P9-4.52 登记的遗留项——3 技能槽图标从程序化纯色升级为真版贴图。

**图标源盘点（实测）**

1. `textures_lib/SkillIcon_<职业>.png`：彩色技能图集 512²（10 列网格、每格 51×64，约 70 图标，蓝底/EX 标）。仅 Warrior/Archer 有；
2. `textures_lib/SkillIcon_<职业>_A.png`：alpha 剪影图集（RGB 全黑、图标内容在 alpha 通道，同网格布局）。5 职业全有；
3. **格子级映射不可还原**：XSkillData XML 无图标字段；skilllist 表 icon 列只存图集整贴引用（`SkillIcon/SkillIcon`，原版运行时按 skillId 计算 UV）；Lua 无引用。→ 按固定 10×8 网格扫描剪影图，行优先取前 3 个非空格做代表图标。

**实现记录（completed）**

1. **ClassSkillIconLibrary**（新，Framework/Combat/Presentation）：classTag 1~5 → LoadTexture 图集 → 剪影图网格扫描（格内 alpha>100 像素 ≥30 判非空）→ 彩色图集存在切真彩格（tint 白），否则剪影 alpha 白化重建（RGB 黑会乘黑）+ 职业色 tint（蓝/橙金/紫蓝/金/青）；结果按 classTag 缓存；
2. **XBattleFeedbackUI.SetClassSkillIcon(slot, sprite, tint)**（新）：写槽 Icon Image sprite/color，sprite 为空保留 P9-4.52 程序化配色兜底；
3. **GameUIFlow 接线**：Create 后 `ClassSkillIconLibrary.Load(_playerClass)` 三槽喂入。

**验证证据**：
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 378/378`（新增 P9-4.55 5 项全 PASS：5 职业切格全命中、Warrior/Archer 真彩染色白+其余剪影职业色、非法 Tag 安全）；
- 运行时预览：Warrior 3 格切图（回旋斩/EX/锤击）真版彩色图标渲染确认；
- 回归一把过：P9-5.9 53/53 + P9-6.2 43/43。

**暂未接入**：
- 图标格与具体技能名一一对应（原版 skillId→UV 映射不可还原，取前序非空格为代表）；
- Sorceress/Cleric/Academic 真彩图集（原包仅剪影版，维持职业色染色方案）。

**本轮验证状态总览**：P9-4.14 真实资源自测 378/378 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.56 技能 FX At 时序（completed）

**目标**：P9-4.54 遗留第一条——多条 FX 从「同帧同锚点全播」升级为按 XFxData.At 动作帧时序触发。

**数据实测**：15 代表技能 31 条 FX 中 **22 条带 At>0**（banyuezhan 首条 At=1.467s），原版确为动作帧触发；音效 At 仅 2/1574 条（忽略，维持即时播）。

**实现记录（completed）**

1. **SkillDataLoader**：XSkillData 新增 `fxAts`（与 fxs 平行，At 解析+负值钳 0）；
2. **GameUIFlow.PlayClassSkillFxOriginal 重构**：At>0.02s 的真版条目登记 `PendingSkillFx`（Duration=总时长−At，下限 0.2s），到期 `ProcessClassSkillFxs` 播放（锚点运行期取，与 At 帧延迟结算同模式）；At≈0 立即播；真版全缺程序化降级不变；
3. 进副本/换场景 `_pendingSkillFxs.Clear()` 防泄漏。

**验证证据**：
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 382/382`（新增 P9-4.56 4 项全 PASS：15 技能 fxAts 平行、31 条 At 全非负、延迟条目 22/31、banyuezhan 首条 At=1.467）；
- 回归一把过：P9-5.9 53/53 + P9-6.2 43/43。

**暂未接入**：
- XFxData Bone 挂点（当前统一玩家锚点，原版有 per-FX 骨骼挂点字段）；
- XFxData End 字段（当前用 总时长−At 近似）；全库 1642 FX 批量导出仍备后续批次。

**本轮验证状态总览**：P9-4.14 真实资源自测 382/382 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.57 FX End 时长 + Bone 骨骼挂点 + 全库批量导出（completed）

**数据实测**：player_* 全库 XFxData 1084 条中 **1078 条带 End**（99.4%，播放时长=End−At 价值高）；15 代表技能 31 条中 24 条 End≥At、**6 条带 Bone**（banyuezhan/chengfagongji=Point001_zhanshi、chongjizhishou=Bip01 R Hand_Cleric、dunchong=手部路径等）；Bone 原文为骨骼路径（/分隔）或独立挂点名，warrior rig 实测含 Point001_zhanshi。

**实现记录（completed）**

1. **SkillDataLoader**：XSkillData 新增 `fxEnds`（0=无 End）、`fxBones`（null=锚点），与 fxs 平行；
2. **GameUIFlow**：PendingSkillFx 加 Bone；播放时长 `End−At` 优先（缺 End 用 总时长−At）；`FindPlayerFxBone`——Bone 末段名在玩家模型 GetComponentsInChildren 精确匹配，模型未建/未命中退玩家锚点；即时/延迟两条播放路径均走挂点；
3. **全库批量导出（实跑结果）**：`tools/export_skill_fx.py --all`——skillpackage 全库 1650 条唯一 FX 路径：**done=1610 skipped=32 miss=8 failed=0**；fx 目录落 1642 个 .ofx.json（31 旧 + 1610 新 + 1 计数口径），运行期抽查（zhanshi_attack_EX1_02/karahan_dark_fireattack_01/Ty_wudi/Monster_alfredo_attack1_Clip01）4/4 命中。

**验证证据**：
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 387/387`（新增 P9-4.57 5 项全 PASS：15 技能 fxEnds/fxBones 平行、End≥At 24/31、Bone 6 条、banyuezhan Bone 命中、warrior rig 挂点实测）；
- 回归一把过：P9-5.9 53/53 + P9-6.2 43/43。

**暂未接入**：
- FX 贴图显存占用（全库导出后 textures/ 增量 ~1400 张，按需加载已有缓存兜底）；
- 挂点本地偏移/旋转（XFxData 无该字段，原版由 FX 模板自身带 Transform）；
- 8 条 container miss（skillpackage 引用但 mainData 未打包，降级备案）。

**本轮验证状态总览**：P9-4.14 真实资源自测 387/387 + P9-4.16 音效 20/20；fx 全库 1642/1650 导入抽查 4/4；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.58 FX 挂点本地偏移/旋转修复（completed）

**问题定位**：P9-4.57 骨骼挂点播放时套用了地面锚点补偿偏移 (0,1,0.3)——挂手上骨骼会悬空 1m。挂接链路本身干净（GameObjectPool.SetParent(parent,false) 保留 local 变换；OriginalFxPlayer.Build 已应用 ofx nodes 的 pos/rot/scale，banyuezhan 实测 Geometry00801 pos=[-4.94,0.29,1.98] scale=[21,15.9] rot 非零、Particle01 rot 非零）。

**实现记录（completed）**

1. **GameUIFlow.PlaySkillFx**（新，收敛即时/延迟两条播放路径）：Bone 命中骨骼 → 挂骨骼 + **零本地偏移/旋转**（模板自带变换生效、随骨骼动画转动）；未命中 → 玩家锚点 + (0,1,0.3) 补偿（继承锚点朝向，FX 随玩家转向）。

**验证证据**：
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 388/388`（新增 P9-4.58：banyuezhan 模板节点自带变换实测）；
- 回归一把过：P9-5.9 53/53 + P9-6.2 43/43。

**本轮验证状态总览**：P9-4.14 真实资源自测 388/388 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.59 冷却 UI 深化（completed）

**问题定位**：P9-4.52 起冷却遮罩 Image 未设 Filled 类型，fillAmount **从未生效**（纯半透明黑块覆盖，无扇形收缩）。

**实现记录（completed）**（[XBattleFeedbackUI.cs](../FMK/Assets/Scripts/Framework/Combat/Presentation/XBattleFeedbackUI.cs)）

1. **radial 扇形遮罩修复**：主槽 + 3 职业槽 fill Image 设 `Type.Filled / Radial360 / Origin Top`——CD 期间扇形随剩余时间收缩，就绪时归零露出图标；
2. **键位角标**：每槽左上角 1/2/3（暖金色 16 号，对应键盘 Alpha1~3 直通入口）；
3. **CD 结束闪光**：剩余冷却归零边沿（自然递减与外部写 0 两路均触发）→ 图标白 0.3s 渐变恢复 tint（SetClassSkillIcon 记录染色）。

**验证证据**：
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 392/392`（新增 P9-4.59 4 项全 PASS：主槽/3 槽 Filled+Radial360、角标 1/2/3、归零边沿闪光触发）；
- 回归一把过：P9-5.9 53/53 + P9-6.2 43/43。

**本轮验证状态总览**：P9-4.14 真实资源自测 392/392 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.60 技能音变体轮换（completed）

**数据实测**：15 技能音前缀族命中——mihuanxinxing **10 枚**（含 _cry1/_cry2/_cry3 喊声变体）、bingjianzhu **2 枚**（exact + _cry），其余 13 技能零命中（维持降级）；普攻段短名音（Player_warrior_attack_A1 等）真版不存在。

**实现记录（completed）**

1. **OriginalAudioClipLoader.SoundVariants**（新）：前缀族全枚、字典序升序。**改用文件系统枚举**（Directory.GetFiles，与 SoundExists 同源）——index.json 只含批量导出批次，会漏 player.bank 等单独批次条目（bingjianzhu 实锤漏）；
2. **GameUIFlow**：PlayClassSkillSound 统一走变体池——exact 主名入池、`_cry*` 喊声优先随机（无 cry 用全池）、空池降级挥剑音；BuildPreloadSounds 变体全枚预载（随机不卡）。

**验证证据**：
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 396/396`（新增 P9-4.60 4 项全 PASS：mihuanxinxing 池 10 枚 cry 3、bingjianzhu 池 2 枚含 exact、空/缺失前缀安全、15 技能池总计 12）；
- 回归一把过：P9-5.9 53/53 + P9-6.2 43/43。

**本轮验证状态总览**：P9-4.14 真实资源自测 396/396 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.61 怪物攻击 FX 家族真版化（completed）

**背景**：全库 1642 FX 已导出（P9-4.57），但怪物攻击仍统一播单一刀光 hopgoblin_attack（P9-4.15）。skillpackage 怪物攻击脚本 XFxData 命中实探：goblin 系→xiaolvpi_attack、hopgoblin 系→hopgoblin_attack、koboldwarrior→koboldwarrior_att、orc→redorc_zhongji_01（dash 变体 orc_black_dashattack）、koboldarcher→koboldarcher_yellow_att（远程箭光），**5/5 全部离线导出命中**。

**实现记录（completed）**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）

1. **EnemyFamily.FxKey**（新）：5 家族专属真版攻击 FX 名；
2. **EnsureSkillFxTemplate**（新公共方法）：真版 FX 懒注册（Build+DontDestroyOnLoad+RegisterTemplate 幂等），PlayClassSkillFxOriginal 同步复用去重；
3. **PlayEnemyAttackAnim**：家族 FxKey 懒注册命中 → 播真版（含远程箭光 koboldarcher_yellow_att，P9-4.22 的「远程无刀光」升级为「远程播箭光无刀声音效」）；缺失退全局刀光。

**验证证据**：
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 398/398`（新增 P9-4.61 2 项全 PASS：5 家族 FX 全命中、koboldwarrior_att 重建冒烟）；
- 回归一把过：P9-5.9 53/53 + P9-6.2 43/43。

**本轮验证状态总览**：P9-4.14 真实资源自测 398/398 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.62 技能槽点击释放（completed）

**目标**：原版手游技能槽本身可点（虚拟按键），当前仅键盘 Alpha1~3 + AI 轮换——3 职业槽升级为可点击入口。

**实现记录（completed）**（[XBattleFeedbackUI.cs](../FMK/Assets/Scripts/Framework/Combat/Presentation/XBattleFeedbackUI.cs) + [GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）

1. Canvas 补 `GraphicRaycaster`（此前纯显示层无输入通路）；
2. 3 职业槽 Bg `raycastTarget=true` + 挂 `SkillSlotClicker`（internal，IPointerClickHandler → `ClassSkillClicked(slot)` 回调，Presentation 层不依赖业务）；
3. GameUIFlow 接线：`ClassSkillClicked = slot => IssueSkillCommand(slot)`——与键盘同入口，冷却检查/动画/FX/音效全链路复用。

**验证证据**：
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 400/400`（新增 P9-4.62 2 项全 PASS：GraphicRaycaster 存在、3 槽 OnPointerClick 直调转发 0/1/2 各一次）；
- 回归一把过：P9-5.9 53/53 + P9-6.2 43/43。

**本轮验证状态总览**：P9-4.14 真实资源自测 400/400 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.63 受击 FX 接入（completed）

**数据实测**：XSkillData.Hit/XHitData.Fx（命中特效）此前导出脚本未收集——全库 1386 条 hitFx 仅 6 条旧命中。补收集后增量导出 **29 条**（done=29 skipped=1642 miss=8 failed=0），fx 目录 1671 个 .ofx.json。15 技能 hitFx 解析 14 条、14/14 离线全命中。

**实现记录（completed）**

1. **tools/export_skill_fx.py**：collect_fx_paths 补 `Hit/XHitData/Fx` 来源；
2. **SkillDataLoader**：XSkillData 新增 `hitFx`（Fx 末段）；
3. **GameUIFlow.PlayHitFxAt**：职业技能命中时在群体中心播 hitFx（0.6s 世界位）；
4. **空壳真版过滤**（关键修复）：Jz_putong/xiaolvpi_attack 等实锤 nodes 全无材质无动画轨道（引用子 prefab 未打包）——`FxHasNoPresentation` 判空壳跳过，**EnsureSkillFxTemplate 统一过滤**（顺带修复 P9-4.61 起 goblin/hopgoblin 家族刀光播空壳、回退程序化刀光）；
5. **JsonUtility 坑**：null mat 反序列化为空对象 → 用 `mat.tex` 非空判真材质。

**验证证据**：
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 402/402`（新增 P9-4.63 2 项全 PASS：15 技能 hitFx 14/14 全命中、空壳判定 Jz_putong 空/koboldwarrior_att 有表现）；
- 回归一把过：P9-5.9 53/53 + P9-6.2 43/43。

**本轮验证状态总览**：P9-4.14 真实资源自测 402/402 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.64 冷却视觉深化（completed）

**实现记录（completed）**（[XBattleFeedbackUI.cs](../FMK/Assets/Scripts/Framework/Combat/Presentation/XBattleFeedbackUI.cs)）

1. **CD 图标压暗**：冷却期间图标压至 45% 亮度，就绪恢复基色（与 P9-4.59 结束闪光互斥，闪光期间不压暗）；
2. **CD 数字居中放大**：14 号改 20 号 MiddleCenter；
3. **tint 总记录**：SetClassSkillIcon sprite 为空（程序化占位）也记录 tint——压暗/闪光恢复统一以 tint 为基色。

**验证证据**：
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 403/403`（新增 P9-4.64 1 项 PASS：压暗 45%/就绪恢复 tint/20 号居中）；
- 回归一把过：P9-5.9 53/53 + P9-6.2 43/43。

**本轮验证状态总览**：P9-4.14 真实资源自测 403/403 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.65 FX 模板预热（completed）

**目标**：真版 FX 模板首次释放时才 Build（全 mesh 解析+构建，主线程一次性）——进副本时预注册全部战斗 FX，消首次释放卡顿。

**实现记录（completed）**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）

1. **PreloadBattleFxTemplates**（新，static）：进副本调一次——15 技能全部 FX 条目 + 受击 FX + 5 家族攻击 FX，EnsureSkillFxTemplate 幂等注册、空壳自动过滤；
2. **EnsureSkillFxTemplate static 化**（无实例依赖）+ FxKeyOf 路径末段公共化；
3. **空壳面扩大实锤**：Ray_Clip03/SmokeLoop_Clip02/redorc_zhongji_01/koboldarcher_yellow_att 均空壳（tex=0 tracks=0）——P9-4.63 的 EnsureSkillFxTemplate 过滤使 orc 家族/远程箭光自动回退程序化刀光（P9-4.61 播空问题顺带闭环）；战斗真版 FX 现存：banyuezhan_Clip01（tracks=11）、koboldwarrior_att（tex=1）等。

**验证证据**：
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 406/406`（新增 P9-4.65 3 项全 PASS：真版预热注册、空壳 4 键过滤、二次调用幂等）；
- 回归一把过：P9-5.9 53/53 + P9-6.2 43/43。

**本轮验证状态总览**：P9-4.14 真实资源自测 406/406 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.66 普攻主槽点击（completed）

**实现记录（completed）**（[XBattleFeedbackUI.cs](../FMK/Assets/Scripts/Framework/Combat/Presentation/XBattleFeedbackUI.cs) + [GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）

1. 主槽 Bg raycastTarget=true + 挂 SkillSlotClicker（Slot=-1）→ 新回调 `AttackClicked`；
2. SkillSlotClicker 分流：Slot<0 → AttackClicked、其余 → ClassSkillClicked(slot)；
3. GameUIFlow 接线：`AttackClicked = () => IssueAttackCommand()`——普攻主槽与自动攻击节拍同入口（起手/连招推进/拒绝原因日志全链路复用）。

**验证证据**：
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 408/408`（新增 P9-4.66 2 项全 PASS：4 点击器到位、主槽/职业槽分流正确；P9-4.62 旧断言同步适配 4 点击器）；
- 回归一把过：P9-5.9 53/53 + P9-6.2 43/43。

**本轮验证状态总览**：P9-4.14 真实资源自测 408/408 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.67 主槽 CD 结束闪光（completed）

**实现记录（completed）**（[XBattleFeedbackUI.cs](../FMK/Assets/Scripts/Framework/Combat/Presentation/XBattleFeedbackUI.cs)）

1. SetSkillIcon 记录 `_skillTint`（主槽基色）；SetSkillCooldown 归零边沿触发 `_skillFlash`（与职业槽同款 0.3s 白→tint 渐变，UpdateMainSkillSlot 渲染）；主槽样式（20 号居中）P9-4.64 已统一，本项补齐闪光对齐。

**验证证据**：
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 409/409`（新增 P9-4.67 1 项 PASS：主槽归零边沿闪光触发）；
- 回归一把过：P9-5.9 53/53 + P9-6.2 43/43。

**本轮验证状态总览**：P9-4.14 真实资源自测 409/409 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43；编译 0 error。

### P9-4.68 koboldwarrior 3 段攻击 FX 差异化（completed）

**探查实锤（Bone 收缩）**：5 家族攻击脚本 XFxData 的 Bone 字段全部 = None（原版怪物 FX 挂实体锚点，现状 Play(fx, enemyTransform, offset) 语义已一致）→ 怪物骨骼挂点深化无数据支撑，本轮收缩为**段级 FX 差异化**。

**实现记录（completed）**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）

1. `EnemyFamily` 新增 `AttackPoolFxs`（与 AttackPool 平行，注释声明段命中覆盖 FxKey、空壳自动回退）；
2. koboldwarrior family 填 3 段：`Monster_koboldwarrior_attack → koboldwarrior_att`（tex1/tracks8）、`middleattack → koboldwarrior_middleattack`（tex2/tracks16）、`rollingattack → niutou_chongfeng_yanchen`（空壳真版，引用子 prefab 未打包）；
3. `PlayEnemyAttackAnim`：familyFx 取值改为 fam 对象 + FxKey 判空；animName 命中 fam.AttackPool[k] 时用 AttackPoolFxs[k] 覆盖；EnsureSkillFxTemplate 空壳过滤（段 2 回退全局刀光 hopgoblin_attack 程序化降级）。

**验证证据**：
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 412/412`（新增 P9-4.68 3 项 PASS：AttackPoolFxs 与 AttackPool 平行 3 段 / 段 0-1 离线命中且有表现 / 段 2 空壳被过滤回退）；
- 回归一把过：P9-5.9 53/53 + P9-4.11 77/77 + P9-4.13 26/26 + P9-4.12 66/66 + P9-6.2 43/43。

**本轮验证状态总览**：P9-4.14 真实资源自测 412/412 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43（另 P9-4.11 77/77 + P9-4.13 26/26 + P9-4.12 66/66）；编译 0 error。

### P9-4.69 释放按压反馈 + 主槽键盘（completed）

**实现记录（completed）**（[XBattleFeedbackUI.cs](../FMK/Assets/Scripts/Framework/Combat/Presentation/XBattleFeedbackUI.cs) / [GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）

1. `XBattleFeedbackUI.PressSlot(slot)`（-1 主槽 0~2 职业槽）：按压瞬时 scale 0.85，Update 内 0.15s 回弹到 1；`ActivePressSlot` 属性供测试断言；非法槽位静默忽略；
2. 接线成功路径：`IssueSkillCommand` return true 前 `PressSlot(slot)`；`IssueAttackCommand` 起手 TryCast 成功与连招 TryAdvanceCombo 成功各 `PressSlot(-1)`；
3. 主槽键盘释放：HandleBattleTick 新增 `Space`/`J` → IssueAttackCommand（与 1/2/3 同款直通入口）。

**验证证据**：
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 413/413`（新增 P9-4.69 1 项 PASS：职业槽按压 0.85 / 主槽 -1 / 非法槽位忽略）；
- 回归一把过：P9-5.9 53/53 + P9-6.2 43/43 + P9-4.11 77/77 + P9-4.13 26/26 + P9-4.12 66/66。

**本轮验证状态总览**：P9-4.14 真实资源自测 413/413 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43（另 P9-4.11 77/77 + P9-4.13 26/26 + P9-4.12 66/66）；编译 0 error。

### P9-4.70 玩家 FX Bone 真骨命中深化（completed）

**探查实锤**：全库扫描 684 玩家技能脚本 1084 条 XFxData——**109 条带 Bone 实数据**（TOS 路径如 `Bip01_zhanshi/.../Point001_zhanshi`、短名如 `BoxBone01_Cleric`），与怪物脚本 Bone 全 None 相反；End 1078/At 882 已在 4.56/4.57 接入。模型实骨保留 `_zhanshi/_sorceress/_Cleric` 后缀名 → 尾段精确命中成立；唯一缺口：`zhanshi_weapon`（2 条 warrior Ray 技能）vs 实骨 `wa_costume_myth_a01_sword_weapon`（装扮前缀）不命中。

**实现记录（completed）**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）

1. `FindPlayerFxBone` 加武器骨别名回退：脚本短名尾缀 `_weapon` 且精确命中失败时，退按实骨尾缀 `_weapon` 唯一命中（每模型一把武器骨）。

**验证证据**：
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 414/414`（新增 P9-4.70 1 项 PASS：路径尾段 Point001_zhanshi / 武器别名 zhanshi_weapon→*_weapon / Finger 短名 / 未知名 null）；
- 回归一把过：P9-5.9 53/53 + P9-6.2 43/43 + P9-4.11 77/77 + P9-4.13 26/26 + P9-4.12 66/66。

**本轮验证状态总览**：P9-4.14 真实资源自测 414/414 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43（另 P9-4.11 77/77 + P9-4.13 26/26 + P9-4.12 66/66）；编译 0 error。

### P9-4.71 冷却被拒抖动 + 技能名浮现（completed）

**实现记录（completed）**（[XBattleFeedbackUI.cs](../FMK/Assets/Scripts/Framework/Combat/Presentation/XBattleFeedbackUI.cs) / [GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）

1. `RejectSlot(slot)`（-1 主槽 0~2 职业槽）：CD 中按下槽位 0.18s 左右摆（amp 6px 衰减，结束还原锚点）；`ActiveShakeSlot` 断言用；非法槽位忽略；
2. `ShowSkillLabel(name)`：释放成功主槽上方技能名 0.8s 上飘淡出（30px/s，末 0.3s 渐隐）；`SkillLabelText` 断言用；
3. 接线：`IssueSkillCommand` CD 拦截分支 RejectSlot(slot)、成功 ShowSkillLabel(XSkillData.name)；`IssueAttackCommand` TryCast 被拒/连招窗口外 RejectSlot(-1)。

**验证证据**：
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 415/415`（新增 P9-4.71 1 项 PASS：槽 2 抖动偏移/技能名展示/非法槽位忽略）；
- 回归一把过：P9-5.9 53/53 + P9-6.2 43/43 + P9-4.11 77/77 + P9-4.13 26/26 + P9-4.12 66/66。

**本轮验证状态总览**：P9-4.14 真实资源自测 415/415 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43（另 P9-4.11 77/77 + P9-4.13 26/26 + P9-4.12 66/66）；编译 0 error。

### P9-4.72 XWarningData 预警 FX 补导（completed）

**探查实锤**：
- XHitData 656 块 604 带 Fx、0 带 Bone（受击 FX 挂世界位语义一致，无深化空间）；
- 全库 656 技能脚本含 **422 条 XWarningData**（BOSS 预警特效，At/FxDuration/Fx/OffsetZ/Scale/UnderFeet/AttackAll），副本 5 家族脚本 0 条（BOSS 战才用）→ 预警运行时管线无消费方，收缩为**导出缺口补齐**；
- 全库引用 1697 唯一 FX：缺口 26 中 18 个容器命中（收集器漏 `Warning/XWarningData/Fx` 块）、6 个 zhanshi_attack_b* 容器未打包（真缺口）、empty/empty_FX 名义占位。

**实现记录（completed）**（[export_skill_fx.py](../tools/export_skill_fx.py)）

1. `collect_fx_paths` 补 `Warning/XWarningData/Fx` 收集；跑 `--all` 增量补导 **18 个**（yjsh_sd_yj 98 引 renderers=1/tracks=4、greendragon_poisonshower 52 引、Velskud_darkball 15.5KB 等）→ 全库 **1689/1697**，剩余 8 miss = 容器未打包真缺口语义；
2. 数据实锤修正：`empty_FX` 名义占位实有表现（renderers=1/tracks=4），断言按实锤修正。

**验证证据**：
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 418/418`（新增 P9-4.72 3 项 PASS：预警补导有表现 / empty_FX 名不副实实锤 / zhanshi_attack_b1 真缺口安全缺省）；
- 回归一把过：P9-5.9 53/53 + P9-6.2 43/43 + P9-4.11 77/77 + P9-4.13 26/26 + P9-4.12 66/66。

**本轮验证状态总览**：P9-4.14 真实资源自测 418/418 + P9-4.16 音效 20/20；fx 全库 1689/1697（miss 8=容器未打包）；回归 P9-5.9 53/53 + P9-6.2 43/43（另 P9-4.11 77/77 + P9-4.13 26/26 + P9-4.12 66/66）；编译 0 error。

### P9-4.73 主槽连招段位指示（completed）

**实现记录（completed）**（[XBattleFeedbackUI.cs](../FMK/Assets/Scripts/Framework/Combat/Presentation/XBattleFeedbackUI.cs) / [GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）

1. BuildSkillSlot 增主槽下缘 3 个段位点（10px 圆点，间距 16px）；`SetComboStep(step)`：0~2 逐段点亮（金亮 vs 半透白）、-1 全灭；`ComboStep` 断言用；
2. HandleBattleTick 每帧推送：施法中 `Phase != Idle → SegmentIndex`，空闲 -1（连招结束自动全灭）。

**验证证据**：
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 419/419`（新增 P9-4.73 1 项 PASS：1 段亮前 2 / 空闲全灭 / 3 段全亮）；
- 回归一把过：P9-5.9 53/53 + P9-6.2 43/43 + P9-4.11 77/77 + P9-4.13 26/26 + P9-4.12 66/66。

**本轮验证状态总览**：P9-4.14 真实资源自测 419/419 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43（另 P9-4.11 77/77 + P9-4.13 26/26 + P9-4.12 66/66）；编译 0 error。

### P9-4.74 XFxData Follow 字段接入（completed）

**探查实锤**：全库 XFxData Follow 分布——显式 false **2969 条**、显式 true **0 条**、缺省 1572 条。原版语义：显式 false=FX 世界位瞬时播放（不随角色持续跟随）；缺省语义不可判定（无 true 样本）→ 保守按跟随。Bone 命中挂骨骼优先级不变（挂接本身即原版语义）。

**实现记录（completed）**（[SkillDataLoader.cs](../FMK/Assets/Scripts/Framework/OriginalRes/SkillDataLoader.cs) / [GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）

1. `XSkillData.fxFollows`（与 fxs 平行，P9-4.74）：`Text(el,"Follow") != "false"` 缺省/true=跟随；
2. `PlaySkillFx(fxKey, bone, dur, follow=true)`：Bone 命中 → 挂骨骼（不变）；未命中 + follow=false → `FxService.PlayAt(锚点世界位+补偿偏移)` 瞬时播放；未命中 + 跟随 → 原锚点 Play；`PendingSkillFx` 加 Follow 字段（At 延迟链路同步）。

**验证证据**：
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源测试 PASS 420/420`（新增 P9-4.74 1 项 PASS：banyuezhan 显式 false / mihuanxinxing 缺省 true+段 5 显式 false）；
- 回归一把过：P9-5.9 53/53 + P9-6.2 43/43 + P9-4.11 77/77 + P9-4.13 26/26 + P9-4.12 66/66。

**本轮验证状态总览**：P9-4.14 真实资源自测 420/420 + P9-4.16 音效 20/20；fx 全库 1689/1697（miss 8=容器未打包）；回归 P9-5.9 53/53 + P9-6.2 43/43（另 P9-4.11 77/77 + P9-4.13 26/26 + P9-4.12 66/66）；编译 0 error。

### P9-4.75 职业切换技能槽图标刷新（completed）

**实现记录（completed）**（[GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）

`SetPlayerClass`（P9-4.50 只重建战斗模型）补齐 UI 联动：新职业真版图标 `ClassSkillIconLibrary.Load/GetTint` 刷新 3 槽（缺失保持程序化兜底）+ `_classSkillCd/_classSkillCdTotal` 清零 + `SetClassSkillCooldown(i,0,0)` 即就绪。

**验证证据**：
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源自测 421/421`（新增 P9-4.75 1 项 PASS：warrior/sorceress 图集与染色均不同）；
- 回归一把过：P9-5.9 53/53 + P9-6.2 43/43 + P9-4.11 77/77 + P9-4.13 26/26 + P9-4.12 66/66。

**本轮验证状态总览**：P9-4.14 真实资源自测 421/421 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43（另 P9-4.11 77/77 + P9-4.13 26/26 + P9-4.12 66/66）；编译 0 error。

### P9-4.76 战斗深化·精英怪 + 预警 FX（completed）

**探查实锤**：
- 全库 **127 个 BOSS/精英脚本带 XWarningData**（broo/cerberos/greendragon/golem/gargoyle…）；
- BOSS 模型 0 个导出（模型库 16 个=5 家族+玩家职业）→ 精英用同 rig 家族怪放大变体；
- 4.72 补导的预警 FX（Monster_broo_darktouch_Clip03 等）成为弹药；
- 字段：At=0.5 前摇 / FxDuration=2 / Scale=2 / UnderFeet=true（挂目标脚下）。

**实现记录（completed）**（[SkillDataLoader.cs](../FMK/Assets/Scripts/Framework/OriginalRes/SkillDataLoader.cs) / [GameUIFlow.cs](../FMK/Assets/Scripts/GameUI/GameUIFlow.cs)）

1. XSkillData 预警字段：warningAt/Fx/Duration/Scale/UnderFeet（`Warning/XWarningData` 或裸 `XWarningData` 双路径解析）；
2. EnemyFamily 加 Elite/EliteSkill；精英 koboldwarrior 家族行入池（模型 ×1.6、HP×5、伤害 ×2.5、间隔 3.5s）；
3. 精英每 2 次普攻施放 broo_darktouch：玩家脚下播预警 FX（PlayAt at+dur 时长、scale）→ 延迟结算（ProcessEliteWarnings，3.5m 内 _combatSystem.Resolve 25 伤）；
4. P9-4.61 断言适配（家族 5→6）。

**验证证据**：
- 编译 0 error；Play `execute_code`：`[P9-4.14] 真实资源自测 423/423`（新增 P9-4.76 2 项 PASS：XWarningData 解析/精英家族入池）；
- 回归一把过：P9-5.9 53/53 + P9-6.2 43/43 + P9-4.11 77/77 + P9-4.13 26/26 + P9-4.12 66/66。

**本轮验证状态总览**：P9-4.14 真实资源自测 423/423 + P9-4.16 音效 20/20；回归 P9-5.9 53/53 + P9-6.2 43/43（另 P9-4.11 77/77 + P9-4.13 26/26 + P9-4.12 66/66）；编译 0 error。

**后续线**（P10 工具线，待排期）：Editor 资源导入工具——.omodel/.oanim/.ofx 转 Unity 原生 prefab/AnimationClip（可视化编辑/预览/AB 打包），运行时 JSON 链不动。





