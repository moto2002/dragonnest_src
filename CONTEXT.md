# CONTEXT — 领域术语与架构词汇

> 本文件是架构讨论的共享语言。新增/修改模块名请先在此登记，避免同一概念多种叫法。
> 相关 ADR：`docs/adr/lua-binding.md`（xLua，已定）、`docs/adr/fmod-vs-unity-audio.md`（冻结 Unity AudioSource，已定）。
> 落地规划：`.trae/documents/architecture-deepening-plan.md`。

## 1. 项目定位

FMK 是类《龙之谷》ARPG 的 Unity 2022.3 框架复刻：上半部分是通用框架（更新/热更、资源、UI、Lua、音频、表格、战斗内核、AI），下半部分是《龙之谷》业务（登录、主城、副本、职业、怪物、技能数据）。
目标：**框架层可迁移到其他项目，业务内容通过数据/适配器替换**。

## 2. 领域术语（业务语义）

- **技能（Skill）**：一次可释放的能力，由若干**技能段（Segment）**组成，带冷却、判定、表现。
- **技能段（Segment）**：技能的一个时间片，含前摇/命中/后摇、伤害倍率、判定范围等。
- **技能流程（Skill Flow）**：驱动技能从起手到结束的时序（阶段/窗口/多段/子阶段/取消/霸体/QTE/位移）。目前散在 `XSkillStateMachine` + `XSkillRuntime` + `PlayerSkillController` + `GameUIFlow`。
- **连招 / JA（Just Attack）**：段与段之间的衔接窗口。
- **Buff**：可叠层、有来源、可驱散的持续效果；影响属性、控制状态、DoT、光环等。
- **超甲（Super Armor）**：受击不进入硬直的保护值/状态。
- **仇恨（Enmity）**：敌人选择目标时的权重。
- **战斗上下文（Combat Context）**：单个战斗实体所拥有的运行时战斗状态集合（Buff、超甲、仇恨、控制位、状态机引用）。
- **副本编成（Encounter）**：房间 → 波次 → 敌人槽位的编成结构。
- **波次（Wave）**：一波同时/顺序刷出的敌人。
- **敌人家族（Enemy Family）**：一组共享模型/动画/音效/射程/攻击池/技能的敌人配置（如 goblin、orc、koboldarcher）。
- **精英 / BOSS 变体**：家族的高数值变体，带预警技能。
- **命中结算（Resolve）**：由技能帧触发、经伤害公式与命中判定后落到受击表现的过程。
- **战斗表现（Presentation）**：动画、FX、音效、相机、黑幕/震屏、HUD 等非规则侧输出。
- **战斗反馈（Feedback）**：损伤结果 → 受击样式 → 动画/音效/FX/HUD 的整条表现链。
- **OriginalRes**：原版导出的模型/动画/FX/技能脚本等原始资源（StreamingAssets 文本/二进制）。
- **热更（Hot Update）**：HybridCLR + AssetBundle 的版本更新链路。

## 3. 架构词汇（本技能统一用词）

- **Module（模块）**：任何有 Interface 与 Implementation 的东西（函数、类、包、切片）。
- **Interface（接口）**：调用方必须知道的一切——类型、约束、错误模式、时序、配置，不只是签名。
- **Implementation（实现）**：接口背后的代码。
- **Depth（深度）**：接口上的杠杆。**深** = 小接口藏大量行为；**浅** = 接口复杂度接近实现。
- **Seam（接缝）**：Interface 所在处；可在此替换行为而不改原地代码。
- **Adapter（适配器）**：在 Seam 上满足 Interface 的具体实现。
- **Leverage（杠杆）**：调用方从深度获得的收益。
- **Locality（局部性）**：维护者从深度获得的收益——改动、缺陷、知识集中在一处。

### 目标深模块（本规划要落地的名字）

- **Content Layer（内容层）**：技能/Buff/家族/行为树绑定的统一 Schema 与单一 Load/Save/Validate 入口。
- **Skill Document（技能文档）**：可序列化、绝对时间轴、强类型事件负载的技能数据。
- **Skill Flow（技能流程服务）**：技能阶段/窗口/多段/取消/QTE/位移的唯一时序模块。
- **Combat Context（战斗上下文）**：实体级 Buff/超甲/仇恨/控制位收拢。
- **Battle Session（战斗会话装配）**：一次战斗的实体/视图/表现装配，宿主只做会话路由。
- **Combat Feedback（战斗反馈管线）**：损伤→样式→表现的单一深模块。
- **Resource Module（资源模块）**：实例化加载、单一引用计数、bundle/OriginalRes/native 三 Adapter。
- **Service Registry（服务注册）**：唯一的服务定位入口。
- **Composition Root（组合根）**：只做装配，不含业务分支。

## 4. 工程约定

- 所有新增/修改代码使用**中文注释**。
- **行为等价基线**：每次阶段收尾跑 22 套单测 + Play 进本杀怪通关 + Console error=0 + 编辑态 roots=4。
- **Strangler 迁移**：先接新 Interface，旧实现做 Adapter 保留，绿了再删旧码；每阶段可独立回滚。
- **单向依赖**：业务 → 数据/框架，禁止框架反向依赖 GameUI/GameLogin 的业务类型。
- 不引入 FMOD（见 ADR），不切换 Lua 实现（见 ADR）。
