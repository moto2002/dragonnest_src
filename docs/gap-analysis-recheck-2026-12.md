# Gap 复估报告（2026-12-09）

> 口径：以 [gap-analysis.md](gap-analysis.md)（写于 P9 启动前）的缺口主张为基准，逐项对照 **P9 全系列 + P0~P7 架构深化 + P8 工具链** 完成后的现状（证据：docs/p9-tasks.md 状态表、各详情文件、memory 记录、本轮代码 grep 核实）。
> 结论分级：✅ 已补齐 / ⛔ 范围决策（非缺口）/ 🔶 仍缺（真实残留）。

---

## 1. 已补齐（原缺口已消除，共 11 组）

| 原 gap 条目 | 现状 | 证据 |
|---|---|---|
| 2.1 AI 行为树（BD 504 文件）0 实现 | ✅ BD 1.5.7 完整接入（Runtime/Editor 程序集）+ 60 业务 Task + 家族行为树绑定 | P9-4.1/P9-4.1b；bd-1.5.7-integration-plan.md |
| 2.2 FMOD 214 文件缺失 | ✅ 决策关闭：ADR 冻结 Unity AudioSource 方案（见下「范围决策」） | adr/fmod-vs-unity-audio.md；P9-5.1 |
| 2.3 Lua 生态（ToLua 全家桶） | ✅ xLua 替代选型全链：绑定/自动导出/代码生成/热修/面板/网络接口 | P9-2.1~2.4 completed |
| 2.4 UI 组件体系（NGUI+UILib 核心） | ✅ 常用组件组：WrapContent/富文本 UILabelSymbol 等价/本地化管线/控件+Tween/窗口栈返回键遮罩动画 | P9-3.1~3.5 completed |
| 2.6 统计/安全/DNS | ✅ Pandora/GSDK/HttpDNS 接入 | P9-5.3 completed |
| 2.8 压缩与校验 | ✅ ZipExtractor（ZIP 容器+deflate，与原版数据段一致）+ Caching.Decompress + marker | P9-1.1 completed |
| 2.9 后处理/画质/相机 | ✅ 后处理/画质分级（XQualityService+EffectsQuality）/相机运动空间；**武器拖尾除外（见仍缺 B）** | P9-5.4 completed |
| 2.10 场景特性 | ✅ SetLightMap（XLightMapService/XLightMapSetter）/场景光照/过场/bundle 加密 | P9-5.5 completed |
| 3.1 热更链路 | ✅ 全项：解压/入口程序集/HybridCLR（Windows 实测 ok=4）/资源分级/热更 UI | P9-1.1~1.6 completed |
| 3.2 资源层 API | ✅ P9-1.3 大清单 + 残余三项也已补：ReadLuaBytes/GetCurve/GetObjectAsync（本轮 grep 实证 XResourceLoaderMgr:153/167/426） | P9-1.3 + 后续补充 |
| 3.3 战斗/技能/AI 判定 | ✅ 技能状态机/Buff/冷却/QTE/连招/超甲/仇恨/判定/投射物全链 | P9-4.3~4.12 completed |

另有原文 4 章细节缺口已消除：**加密**（P9-5.5 bundle 加密）、**多语言**（P9-3.3 UI 管线）、**帧率/省电**（XFramePolicy：TargetFrame+sleepTimeout，本轮 grep 实证对齐原版 XShell）、**日志**（P6-2 XDebug 统一 + P9-5.3 Pandora）。

## 2. 范围决策（非缺口，维持原决策）

| 项 | 决策 | 重审条件 |
|---|---|---|
| FMOD（2.2） | Unity AudioSource 冻结方案 | ADR 内置重审条件（bank 热更/studio 参数/遮挡需求出现时） |
| Apollo 实时语音（2.5） | P9-5.6 明确「原 Apollo 语音暂缓」 | 需要实时语音玩法时 |
| 渠道 SDK 85 家/广告/统计扩展/实名（2.7/3.5） | P9-5.2 cancelled；ISDK 主链路（17 成员）+Mock 可用 | 明确目标渠道与真机打包需求时 |
| XMainClient 玩法 1:1 | 不可达边界（src 无主逻辑） | 永久 |

## 3. 仍缺（复估后的真实残留缺口，按建议优先级）

| # | 缺口 | 原始参照 | 现状 | 建议 |
|---|---|---|---|---|
| F | **业务域端到端扩面**：284 业务类中仅 2 域打通（P9-6.2），公会/拍卖/聊天/活动/宠物/时装/卡片/龙玉/烹饪/钓鱼等大量域仅分级骨架（接口+空实现注册表） | `XUtliPoolLib` 332 非表类 | 分级/骨架全有（P9-6.1），端到端 2/284 | 🔶 **最高价值**：按玩法需要逐域推进（每域 = 数据结构→表驱动→服务→UI），与 P9-6.2 同配方 |
| E | **内存池具体类型残余**：XDataPool/MemoryPool/CommonObjectPool | src/XUtliPoolLib | 泛型四池已有（ListPool/DictionaryPool/QueuePool/HashPool，本轮实证 CollectionPools.cs）+ ObjectPool/BufferPool 基础；具体类型池缺 | 🔶 低：泛型池覆盖大多数场景，遇到具体热路径再补 |
| D | **XCutsceneWall 过场阻挡墙** | src | XCutSceneData 解析（91 脚本）+ XCutScenePlayer 播放链已有（P9-4.45/4.46），Wall 缺 | 🔶 低：仅影响过场期玩家移动阻挡细节 |
| C | **XShell 运行特性残余**：TimeMagic（时间操控）、Reboot→LoadLevel | src XShell | Pause 已有；TimeMagic/Reboot 缺 | 🔶 低：Reboot 真机发布时有价值（崩溃自恢复），可并入发布专项 |
| B | **XWeaponTrail 武器拖尾**（Xft Spline/VertexPool） | src Xft 27 文件 | 无（本轮 grep 实证） | 🔶 中：视觉表现类，出现武器拖尾玩法需求时按需移植 |
| A | **UI 特色组件 3 件**：XRadarMap（雷达图）/UIPointTrail（点迹）/XSthCollector | src UILib | 无（本轮 grep 实证） | 🔶 低：低频组件，对应 UI 需求出现时再做 |
| G | WeTest U3DAutomation 自动化（51 文件） | src | 无 | 🔶 最低：腾讯测试平台绑定，除非接腾讯测试流程否则无价值 |

## 4. 复估结论

1. **原 gap-analysis 的 3 大「最大缺口」判断已全部失效**：Lua 导出与热修（P9-2）、NGUI 组件体系核心（P9-3）、BehaviorDesigner（P9-4.1b）、压缩与分级加载（P9-1.1/1.3）、284 业务数据结构分级（P9-6.1）——全部补齐或决策关闭。
2. **当前真实缺口收敛为一个主项**：业务域端到端扩面（F，284 类中 2/284 打通）——这是后续最大的可实施方向，其余 7 项均为按需小项（B/C/D/A/E/G 合计约等于 2~3 个中等任务）。
3. 外壳级中间件与底层特性层与原版的**结构性差距已基本抹平**；剩余差距集中在「玩法业务驱动层」（受 XMainClient 不可达边界约束，本就只能自建）。
