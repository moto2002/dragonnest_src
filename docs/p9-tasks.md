# P9 任务清单 — 外壳级缺口补齐

> 依据：[gap-analysis.md](./gap-analysis.md)。
> 状态约定：`pending / in_progress / completed / cancelled`。
> 工作量：S（小）/ M（中）/ L（大），仅表示相对规模。
> 所有 Task 完成后必须留下验证证据：Unity 编译 0 error + Play 流程日志（Unity MCP），纯 C# 部分附 `dotnet build` 结果。

---

## 总览

| Task | 名称 | 优先级 | 依赖 | 工作量 | 状态 |
|---|---|---|---|---|---|
| P9-1.1 | bundle 压缩包解压 + 校验 | high | — | M | completed |
| P9-1.2 | 入口程序集热更新（XMainClient） | high | P9-1.1 | M | completed |
| P9-1.5 | C# 热更迁移 HybridCLR（IL2CPP） | high | P9-1.2 | M | completed |
| P9-1.6 | Windows IL2CPP 运行时验证 + AOT 清单修复 | high | P9-1.5 | S | completed |
| P9-1.3 | AssetLevel + XResourceLoaderMgr 能力补齐 | high | P9-1.1 | L | completed |
| P9-1.4 | 热更 Loading / 下载确认 UI | medium | P9-1.1 | M | completed |
| P9-2.1 | Lua 绑定选型与自动导出 | high | — | M | completed |
| P9-2.2 | HotfixManager（脚本热修） | high | P9-2.1 | M | completed |
| P9-2.3 | LuaUIManager（Lua 打开/销毁面板） | medium | P9-2.1 | M | completed |
| P9-2.4 | Lua 网络/模态框/UI 工具接口 | medium | P9-2.1 | S | completed |
| P9-3.1 | 循环列表 WrapContent | high | — | M | completed |
| P9-3.2 | 富文本 UILabelSymbol 等价实现 | medium | — | M | completed |
| P9-3.3 | 本地化 Localization + UILocalize | medium | — | M | completed |
| P9-3.4 | 常用控件 + Tween 组 | medium | P9-3.1 | M | completed |
| P9-3.5 | 窗口栈 / 返回键 / 遮罩 / 动画 | medium | — | S | completed |
| P9-4.1 | 行为树最小运行时 + Task 库 | high | P9-4.2 | L | completed |
| P9-4.1b | Behavior Designer 1.5.7 接入 | high | P9-4.2 | M | completed |
| P9-4.2 | 感知接口（IXAIGeneralMgr 等价） | high | — | M | completed |
| P9-4.3 | 技能数据与状态机（连招/冷却/QTE） | high | P9-4.2 | L | completed |
| P9-4.4 | Buff / 属性修正 / 伤害结算扩展 | high | P9-4.3 | M | completed |
| P9-4.5 | 核心战斗框架（战斗实体 / 空间命中 / 伤害管线接入副本） | high | P9-4.4 | L | completed |
| P9-4.6 | 敌方攻击与受击反馈（硬直 / 击退 / 玩家血量 / 死亡复活） | high | P9-4.5 | M | completed |
| P9-4.7 | 技能与 Buff 表驱动挂载（BattleCommand/BuffTable → 战斗实体） | high | P9-4.5 | M | completed |
| P9-4.8 | 技能时间轴与动作事件框架 | high | P9-4.3、P9-4.7 | L | completed |
| P9-4.9 | 四类技能运行时与高级技能机制 | high | P9-4.8 | L | completed |
| P9-4.10 | 判定、投射物与受击状态机 | high | P9-4.8、P9-4.5 | L | completed |
| P9-4.11 | 动画系统与战斗表现层 | high | P9-4.8、P9-4.10 | L | completed |
| P9-4.12 | Buff 深化、超甲/仇恨与数据管线 | high | P9-4.8、P9-4.10 | L | completed |
| P9-4.13 | 真实配置表导出与原版二进制接入 | high | P9-4.7 | M | completed |
| P9-4.14 | 真实资源导出与运行期模型/动画重建 | high | P9-4.13、P9-4.11 | L | completed |
| P9-4.15 | 真实特效导出与运行期重建（网格刀光类） | high | P9-4.14 | M | completed |
| P9-4.16 | 真实音效导出（FMOD bank）与运行期接入 | high | P9-4.15、P9-5.6 | M | completed |
| P9-4.17 | 其它真实模型批量导出与运行期索引 | high | P9-4.14 | M | completed |
| P9-4.18 | 异 rig 模型专属动画导出与敌人家族接入 | high | P9-4.17 | M | completed |
| P9-4.19 | 敌人受击硬直/死亡动画接线 | high | P9-4.18 | M | completed |
| P9-4.20 | 敌人追击移动与 run 动画接线 | high | P9-4.19 | M | completed |
| P9-4.21 | 敌人家族扩容（kobold/orc）与挥剑音效接线 | high | P9-4.20 | M | completed |
| P9-4.22 | 远程敌人 koboldarcher 入池（站定射击） | high | P9-4.21 | M | completed |
| P9-4.23 | 敌人音效家族化与追击分离 | high | P9-4.22 | M | completed |
| P9-4.24 | 受击方向细分与浮空链（暴击/破甲） | high | P9-4.23 | M | completed |
| P9-4.25 | 浮空抛物线位移与受击音效家族化 | high | P9-4.24 | M | completed |
| P9-4.26 | kobold/orc/archer 受击方向链与浮空链补齐 | high | P9-4.25 | M | completed |
| P9-4.27 | 受击恢复链 back/recover（5 家族全向） | high | P9-4.26 | M | completed |
| P9-4.28 | 材质受击闪白与 goblin 翻滚大受击 | high | P9-4.27 | M | completed |
| P9-4.29 | orc 多段攻击轮换与伤害倍率 | high | P9-4.28 | M | completed |
| P9-4.30 | koboldwarrior 三段攻击轮换（attack/middleattack/rollingattack） | high | P9-4.29 | S | completed |
| P9-4.31 | koboldarcher 远程箭矢弹道表现 | high | P9-4.30 | S | completed |
| P9-4.32 | orc dashattack 冲撞位移与命中判定 | high | P9-4.31 | S | completed |
| P9-4.33 | 玩家 warrior 真版模型与原版动画接入 | high | P9-4.32 | M | completed |
| P9-4.34 | 玩家受击细分（浮空/翻滚/方向恢复链） | high | P9-4.33 | S | completed |
| P9-4.35 | 玩家追击连续移动与 run 动画 | high | P9-4.34 | S | completed |
| P9-4.36 | 全量音效批量导出与索引（1462 样本） | medium | P9-4.35 | M | completed |
| P9-4.37 | 多 bank 玩法音效扩容与玩家挥剑三段音 | medium | P9-4.36 | M | completed |
| P9-4.38 | 批处理资源管线（manifest 编排+批1 音频/贴图） | medium | P9-4.37 | M | completed |
| P9-4.39 | 批 2 全量动画库（rig 前缀自动匹配批量导出 179 clip） | medium | P9-4.38 | M | completed |
| P9-4.40 | 批 3 mainData 全库贴图（container key→PPtr 分组导出 1531 张） | medium | P9-4.39 | M | completed |
| P9-4.41 | 批 4 全量 TextAsset（skillpackage XML/table 关卡脚本 4831 个） | medium | P9-4.40 | M | completed |
| P9-4.42 | XSkillData 解析器（skillpackage→动画/判定/受击/音效/连招联动） | medium | P9-4.41 | M | completed |
| P9-4.43 | 技能脚本驱动战斗（AttackPool 命中帧/多段结算改读 XSkillData） | medium | P9-4.42 | M | completed |
| P9-4.44 | orc 变体别名+玩家三段真版时序+Ja 连招窗口 | medium | P9-4.43 | S | completed |
| P9-4.45 | XCutSceneData 过场解析器（91 脚本：镜头/出场/特效/音效时间轴） | medium | P9-4.44 | S | completed |
| P9-4.46 | XCutScenePlayer 过场播放运行时（相机/真模型出场/帧时间轴/结束回调） | medium | P9-4.45 | M | completed |
| P9-4.47 | 批 2b 扩 5 职业动画（archer/sorceress/cleric/academic 新导 531） | medium | P9-4.46 | M | completed |
| P9-4.48 | Main_Camera 镜头 rig 伪 TOS 导出（93 镜头动画）+ 过场镜头驱动 | medium | P9-4.47 | M | completed |
| P9-4.49 | 5 职业真模型导出（archer/sorceress/cleric 入库，academic body 缺占位） | medium | P9-4.48 | M | completed |
| P9-4.50 | 玩家战斗模型按职业切换（模型+普攻链表+SetPlayerClass） | medium | P9-4.49 | M | completed |
| P9-4.51 | 职业技能表接入（5 职业×3 技能脚本+轮换表现） | medium | P9-4.50 | M | completed |
| P9-4.52 | 技能按键释放+冷却 UI（3 槽 FeedbackUI/技能 AI 轮换/At 帧延迟结算/键盘 1~3 直通） | medium | P9-4.51 | M | completed |
| P9-4.53 | 技能 FX+音效接入（XFxData 末段名 FxService 播放/音效 exact→前缀族匹配→挥剑音降级） | medium | P9-4.52 | M | completed |
| P9-4.54 | 技能 FX 真版导出（31 个网格刀光 ofx 导出+懒注册模板）+ 技能音 bank 全扫（13 缺失音确认不存在） | medium | P9-4.53 | M | completed |
| P9-4.55 | 技能槽真版图标（SkillIcon 图集切格：Warrior/Archer 真彩、其余剪影染职业色） | medium | P9-4.54 | S | completed |
| P9-4.56 | 技能 FX At 时序（XFxData.At 解析+延迟播放，22/31 条按动作帧触发） | medium | P9-4.55 | S | completed |
| P9-4.57 | FX End 时长+Bone 骨骼挂点+全库 FX 批量导出（1650 条管线） | medium | P9-4.56 | M | completed |
| P9-4.58 | FX 挂点偏移/旋转修复（骨骼挂点零本地偏移，模板自带变换生效） | small | P9-4.57 | S | completed |
| P9-4.59 | 冷却 UI 深化（radial 扇形遮罩修复+键位角标 1/2/3+CD 结束闪光） | small | P9-4.58 | S | completed |
| P9-4.60 | 技能音变体轮换（前缀族全枚 cry 优先随机、变体全预载、目录枚举修索引缺漏） | small | P9-4.59 | S | completed |
| P9-4.61 | 怪物攻击 FX 家族真版化（5 家族专属 FX+远程箭光+懒注册公共化） | small | P9-4.60 | S | completed |
| P9-4.62 | 技能槽点击释放（槽即虚拟按键，IPointerClickHandler→IssueSkillCommand） | small | P9-4.61 | S | completed |
| P9-4.63 | 受击 FX 接入（Hit Fx 补导 29 条+hitFx 解析+空壳真版过滤防播空） | small | P9-4.62 | S | completed |
| P9-4.64 | 冷却视觉深化（CD 图标压暗 45%+数字 20 号居中+tint 总记录） | small | P9-4.63 | S | completed |
| P9-4.65 | FX 模板预热（进副本预注册全部战斗真版 FX，空壳自动过滤） | small | P9-4.64 | S | completed |
| P9-4.66 | 普攻主槽点击（主槽虚拟按键 AttackClicked→IssueAttackCommand） | small | P9-4.65 | S | completed |
| P9-4.67 | 主槽 CD 结束闪光（SetSkillIcon 记 tint+归零边沿白闪） | small | P9-4.66 | S | completed |
| P9-4.68 | koboldwarrior 3 段攻击 FX 差异化（AttackPoolFxs 段级覆盖+空壳回退兜底；怪物 XML Bone 全 None 收缩） | small | P9-4.67 | S | completed |
| P9-4.69 | 释放按压反馈+主槽键盘（PressSlot 0.85→1 回弹、空格/J 普攻、成功路径接线） | small | P9-4.68 | S | completed |
| P9-4.70 | 玩家 FX Bone 真骨命中深化（109 条实数据探查+武器骨 _weapon 别名回退） | small | P9-4.69 | S | completed |
| P9-4.71 | 冷却被拒抖动+技能名浮现（RejectSlot 左右摆、ShowSkillLabel 上飘淡出、CD 路径接线） | small | P9-4.70 | S | completed |
| P9-4.72 | XWarningData 预警 FX 补导（收集器补 Warning 块、18 个补导 1689/1697、缺口语义实锤） | small | P9-4.71 | S | completed |
| P9-4.73 | 主槽连招段位指示（下缘 3 点、SetComboStep 施法中亮段/空闲全灭） | small | P9-4.72 | S | completed |
| P9-4.74 | XFxData Follow 字段接入（显式 false=世界位瞬时播放 2969 条实锤、SkillDataLoader 解析+PlaySkillFx 分流） | small | P9-4.73 | S | completed |
| P9-4.75 | 职业切换技能槽图标刷新（SetPlayerClass 换图集+染色、3 槽 CD 清零即就绪） | small | P9-4.74 | S | completed |
| P9-4.76 | 战斗深化·精英怪+预警 FX（XWarningData 解析、精英 koboldwarrior×1.6/HP×5/伤害×2.5、broo_darktouch 预警→距离结算） | medium | P9-4.75 | S | completed |
| P9-5.1 | FMOD 接入决策与实现 | medium | — | L | completed |
| P9-5.2 | 渠道 SDK 首批 3-5 家 | high | P9-2.4 | L | cancelled |
| P9-5.3 | 埋点/安全/DNS（Pandora/GSDK/HttpDNS） | low | — | M | completed |
| P9-5.4 | 后处理 / 画质 / 相机运动空间 | medium | — | M | completed |
| P9-5.5 | 场景光照 / 过场 / bundle 加密 | medium | P9-1.1 | M | completed |
| P9-5.6 | 音效模块（BGM 过渡 / 分类音量 / 闪避 / 持久化；原 Apollo 语音暂缓） | medium | P9-5.1 | M | completed |
| P9-5.7 | 网络模块（连接状态机 / 退避重连 / Ping RTT / 收发统计） | medium | — | M | completed |
| P9-5.8 | 登录模块（状态机 / 账号校验 / 传输失败重试 / 超时取消） | medium | P9-5.7 | M | completed |
| P9-5.9 | 游戏模块（背包 / 商店 / 任务进度与副本结算接入） | medium | P9-5.8 | M | completed |
| P9-5.10 | 成就模块（事件进度 / 解锁通知 / 领取 / 持久化） | medium | P9-5.9 | M | completed |
| P9-6.1 | 284 个业务类分级：接口优先 | medium | — | L | completed |
| P9-6.2 | 选 2 个业务域端到端打通 | medium | P9-6.1 | L | completed |

里程碑：

| 里程碑 | 包含 | 出口标准 |
|---|---|---|
| M1 热更闭环 | P9-1.x | 真实包可下载脚本程序集并接管入口；压缩包可解压；热更 UI 可确认/取消 |
| M2 UI 与 Lua | P9-2.x、P9-3.x | Lua 可驱动业务面板；列表/富文本/本地化可用 |
| M3 AI 与战斗 | P9-4.x | 两个 NPC 不同行为；3 段连招 + 冷却 + 打断 + Buff；实体化战斗与空间命中 |
| M4 发行 | P9-5.x、P9-6.x | 3-5 渠道真机登录；埋点/画质/加密按需生效 |

---

## 任务详情

> 为节省上下文：本文件只保留索引、里程碑与全局约定；具体实现记录、验证结果与踩坑在对应详情文件。
> 推进任务时先读本文件定位，再只读一个详情文件；完成后改本文件状态行 + 对应详情文件即可。

| 阶段 | 详情文件 | 覆盖任务 |
|---|---|---|
| P9-1 热更闭环 | [p9-1-hotupdate.md](p9-1-hotupdate.md) | P9-1.1 ~ P9-1.6 |
| P9-2 Lua 生态 | [p9-2-lua.md](p9-2-lua.md) | P9-2.1 ~ P9-2.4 |
| P9-3 UI 组件层 | [p9-3-ui.md](p9-3-ui.md) | P9-3.1 ~ P9-3.5 |
| P9-4 AI 与战斗 | [p9-4-ai-combat.md](p9-4-ai-combat.md) | P9-4.1 ~ P9-4.14 |
| P9-5 发行与平台 | [p9-5-release-platform.md](p9-5-release-platform.md) | P9-5.1 ~ P9-5.10 |
| P9-6 业务数据结构 | [p9-6-business-data.md](p9-6-business-data.md) | P9-6.1 ~ P9-6.2 |

---

## 不做什么（Out of Scope）

- 不复刻 `XMainClient` 玩法逻辑（源码不存在）。
- 不一次性接入 85 个渠道（按目标渠道分批）。
- 不替换真实服务器协议栈（当前 `NetProtocol` 为自研演示）。
- 不承诺与线上版本数值/手感 1:1。

---

## 通用验证约定

1. **编译**：Unity MCP `refresh_unity` 后 `read_console` error=0。
2. **Play**：Unity MCP `play` + `execute_code` 断言 + `read_console` 过滤关键日志。
3. **纯 C#**：`NewFramework/*.csproj` 全部 `dotnet build` 0 error。
4. **原生/发行**：APK 复验（产物大小、dex/dll 内容、关键类存在）。
5. 每项 Task 完成后更新本文件状态，并在对应代码文件顶部补充“对应原版 Xxx”说明。

---

## S1 职业技能系统（2026-11-28）

- [x] T1 SkillDataLoader 补 TypeToken/StrickenMask/CanReplacedby/Rotate_* 解析
- [x] T2 SkillLibrary 名册（skilllist ∩ skillpackage）与分类
- [x] T3 技能编译（普攻链/主动单段）+ 6 槽配置 + 缓存
- [x] T4 PlayerSkillController（冷却/裁决/缓冲/霸体/移动锁）
- [x] T5 HUD 6 槽（两行三列、纯显示冷却、图标 6 格）
- [x] T6 GameUIFlow 接线 + 旧 3 槽回退
- [x] T7 回归全绿 + 手测

## S2 敌人 AI（2026-11-28）

- [x] T1 XEnemySkillLibrary：monster_* 扫描/过滤/编译/缓存（6 家族，实测 18 条）
- [x] T2 XEnemyBrain：Idle/Alert/Chase/Cast/Stagger/Dead 决策层（纯 C#）
- [x] T3 XEnemyGroupDirector：攻击令牌（默认 2）+ 近战/远程站位环
- [x] T4 GameUIFlow 接线：开关/创建/目标解析/每帧意图执行 + 旧 driver 回退
- [x] T5 回归全绿（8 套件）+ XEnemyBrainTest 47/47
- 规格：`docs/superpowers/specs/2026-11-28-enemy-ai-design.md`
- 计划：`docs/superpowers/plans/2026-11-28-enemy-ai.md`

## S3 数值成长系统（2026-11-28）

- [x] T1 真实表导出（playerlevel / combatparamlist / professiongrowthpercent / professionconversionparameter）
- [x] T2 XPlayerGrowth 成长层（主属性→战斗属性、10 级归一化、经验/技能点查询）
- [x] T3 XPlayerProgression 经验/等级/跨级/封顶
- [x] T4 GameUIFlow 接入（玩家属性/等级、敌人数值缩放、击杀/通关经验、升级 HUD、会话持久化）
- [x] T5 XSkillRateCurve 技能倍率曲线（1 级与 S1 写死值一致）
- [x] T6 XManaPool + 释放 MP 校验（NoMana）+ MP HUD（Dungeon prefab 新增 MpBg/MpFill）
- [x] T7 全量回归
- 规格：`docs/superpowers/specs/2026-11-28-numeric-growth-design.md`
- 计划：`docs/superpowers/plans/2026-11-28-numeric-growth.md`

验证证据：

- 编译 0 error（AssetBundle 缺失报错为 Editor 环境既有噪声，与本次改动无关）；
- `[S3] 数值成长测试 PASS 35/35`；技能 41/41、运行时 51/51、S1 运行时 29/29、表现层 82/82、核心战斗 50/50、敌方攻击 29/29、敌人决策 47/47 全绿；
- Play 实测：10 级基准 HP 1000 / 物攻 34 / MP 300，敌人 HP 100 与旧常量一致；击杀 3 只经验 2000 → 升 11 级（HP 1066、物攻 36），通关奖励 80×等级；MP 释放扣 25、不足时 `NoMana` 拒绝、HUD 显示 `MP 275/300`；等级/经验写入本地存档并在重进副本后恢复。
