# P9 任务详情 · UI 组件层

> 返回索引：[p9-tasks.md](p9-tasks.md)

---

## P9-3 UI 组件层

### P9-3.1 循环列表 WrapContent

**验收标准**
1. 1000 条数据只实例化“可见数 + 缓冲 2”个节点。
2. 滚动到任意位置，节点复用且内容正确（无错位/重复）。
3. 数据刷新（增删改）不重建全部节点。
4. 验收：Play 中 1000 条列表滚动 3 屏，节点数 ≤ 可见数+2，文本抽查正确。

**验证**：`execute_code` 统计子节点数量与文本；Play 截图/日志。

**Completion Evidence（已完成）**
- 新增 [WrapContent.cs](../FMK/Assets/Scripts/Framework/UI/WrapContent.cs)：挂在 ScrollRect content 上（垂直），
  NGUI UIWrapContent 语义的 UGUI 等价实现——content 总高 = 条数 × itemHeight，
  池大小 = min(条数, 可见数 + 2)；滚出可见范围（含前后缓冲各 1 行）的节点移到另一端复用并重填。
  布局约定：content / 行节点均顶部锚定（anchor (0,1)、pivot (0.5,1)），组件自动归一化；
  行高/行间距 = itemHeight；默认行 = 底图 Image（raycastTarget=true 保拖拽链路）+ Text。
- C# 双通道 API：`itemFactory`（自定义行）、`onFillItem(rt, index)`（填充回调）、
  `SetCount(n)`（增删数据复用已有节点）、`RefreshAll()`（内容变化条数不变时强制重填）、
  `GetNode(index)`、`Count`、`NodeCount`。
- Lua 桥接（LuaExtBridge）：`Lua_SetList(name, count, fillFunc)`（fillFunc 为 Lua 全局函数，
  入参 index，返回行文本）、`Lua_UpdateList(name, count)`、`Lua_RefreshList(name)`。
- 顺带修复：`Lua_LoadUI` 只走 bundle/Resources 加载，不认 `RegisterPrefab` 注册的 prefab ——
  UIMgr 新增 `GetRegisteredPrefab(key)`，LuaUIManager.Load 加载链补第三级回退。
- Play 实测（视口 800 / itemHeight 100 → 可见 8，池上限 10）：
  1) `SetCount(1000)` → nodeCount=10（= 可见数+2），slot 0..9 文本全对；
  2) 滚 3 屏（apY=2400.6）→ 槽位 23..32，文本 `Item 23..32` 全对，nodeCount=10，keptRefs=10/10；
     中点 npos=0.5 → firstCalc=496、textOk=10；底部 apY=99200 → 槽位 990..999，textOk=10，
     `Item 999` 命中，keptRefs=10/10（全程同批节点复用，零重建、无错位/重复）；
  3) 增：`SetCount(1200)` → nodeCount 仍 10，keptRefs=10/10，回到顶部 textOk=10；
     删：`SetCount(5)` → nodeCount=5（池裁剪）；改：换 Lua 填充函数后 `Lua_RefreshList` →
     文本 `LuaRow_x` → `LuaRow2_x` 全量重填，节点引用不变。
  4) Lua 全链（干净注册路径）：`Lua_LoadUI("UI/TestListWrap") → Lua_SetList(1000, "wrap_fill")`
     → nodeCount=10、文本 `LuaRow_0..9`；滚至中点 → `LuaRow_496` 精确命中，textOk=10。
- Console：0 编译错误；运行期仅 1 条已知回退告警
  `[AssetBundleManager] LoadImm failed: UI err=Loading`（GetData 无 "UI" bundle →
  LuaUIManager 内部回退注册表/Resources 成功，非缺陷）。测试场景对象已清理。

### P9-3.2 富文本 UILabelSymbol 等价实现

**验收标准**
1. 支持 `[icon=xxx]`（内联图标）、`[url=xxx]text[/url]`（超链接）、`{var}`（变量替换）。
2. 超链接点击回调参数为 url。
3. 与 UGUI `Text`/TMP 混排不破版（换行、对齐）。
4. 验收：一段含 3 种标记的文本渲染正确，点击 url 触发回调。

**验证**：Play 渲染与点击；`execute_code` 读取解析结果。

**Completion Evidence（已完成）**
- 新增 [RichText.cs](../FMK/Assets/Scripts/Framework/UI/RichText.cs)：继承 UGUI `Text` + `IPointerClickHandler`，标记在 `SetRichText` 时一次性解析：
  - `{var}` → `SetVariable` 字典字符串替换（缺失变量保留原文）；
  - `[icon=xxx]` → 空格占位（不破版式），`SetIcon` 注册 Sprite，`LateUpdate` 按占位符前一字形的落笔位置叠放子 Image（字号见方、preserveAspect）；
  - `[url=xxx]text[/url]` → 保留显示文本并记录区间，点击命中后 `LinkClicked(url)` 回调（参数为 url 本身）。
- 关键实现事实：UGUI `TextGenerator` 不为空白字符生成 quad（27 字符只有 21×4 顶点），字符索引→顶点索引按"跳过空白"映射（`MapCharToGlyphIndex`）；图标/命中计算基于 `cachedTextGenerator.verts`，顶点未生成时逐帧重试、全部落位才缓存。
- Play 实测（execute_code）：
  - 解析：`parsed=你好勇士，欢迎来到 阿尔特利亚！ 金币 进入商店 | LinkCount=1 url0=dn://shop IconCount=2`（变量/图标/链接三种标记同段）。
  - 渲染：2 个图标 Image active=True 且落位正确（32×32）；宽度缩窄到 320 后图标随换行自动重排（y -149.5 → -99.5），换行/对齐不破版；对齐用 TextAnchor.MiddleLeft 正常。
  - 点击：以链接字形中心换算屏幕坐标走完整 `OnPointerClick` 路径，日志 `[RichText] 超链接点击: dn://shop` → `[RichTextTest] 回调 url=dn://shop`；非链接区域命中返回 null。
- 编译 0 error（仅既有 CS8625 warning）；Console 无异常；测试节点随退出 Play 清理。

### P9-3.3 本地化 Localization + UILocalize

**验收标准**
1. key → 多语言表（至少 zh/en），缺失 key 回退 zh 并 warning。
2. 运行时切换语言，已打开窗口文本即时刷新（无需重启）。
3. `StringTable` 接入 UI 取词；业务窗口标题/按钮全部走 key。
4. 验收：切到 en 后主界面/任务/副本按钮文本为英文；切回 zh 恢复。

**验证**：Play + `execute_code` 读取 Text；日志。

**Completion Evidence（已完成）**
- [Localization.cs](../FMK/Assets/Scripts/Framework/UI/Localization.cs)：`StringTable`（静态 key→{zh,en} 表，内置 26 条 ui.* 词条，业务可 `AddEntry` 追加）+ `Localization`（Singleton，`Language` 默认 zh；`GetString` 当前语言 → 回退 zh（warning）→ key 不存在告警并原样返回；`SetLanguage` 广播 `LanguageChanged`）。
- [UILocalize.cs](../FMK/Assets/Scripts/Framework/UI/UILocalize.cs)：取词组件，支持自身 Text 或子节点 "Text"（按钮模板）；`OnEnable` 订阅事件并取词、`OnDisable` 退订，语言切换即时刷新。
- [DemoUIBuilder.cs](../FMK/Assets/Scripts/Editor/DemoUIBuilder.cs)：`Label/ButtonEx` 增加 localizeKey 参数，7 个窗口的标题/按钮全部挂 key（ui.bag/ui.shop/ui.task/ui.activity/ui.dungeon/ui.logout/ui.close/ui.claim/ui.buy/ui.start_battle/ui.return_town 等），重新生成 Prefab。
- Play 实测（`execute_code` 读 Text）：
  - zh 基线：`task=任务 scene=副本 bag=背包 logout=退出登录`；
  - `SetLanguage("en")` 已打开 MainWindow 即时刷新：`task=Task scene=Dungeon bag=Bag logout=Logout`；
  - en 下经 LuaUI 链路打开 TaskWindow：`title=Task claim=Claim close=Close`；
  - 切回 zh：MainWindow `task=任务`、TaskWindow `title=任务 claim=领取 close=关闭` 全部恢复；
  - 回退与缺失：运行时 `AddEntry("test.only_zh","仅中文",null)` 后 en 下取词回退 zh 输出 `仅中文`；`GetString("ui.not_exist_key")` 原样返回 key，日志 `[Localization] 缺失词条: key=ui.not_exist_key lang=en`。
- 日志：`[Localization] 切换语言: en (词条数=26)` / `缺失词条 ... warning`；编译 0 error，Console 0 error。
- 顺带修复：`DevLoginServer.HandlePacket` 的通用 RPC 回显覆盖了登录请求（type=1001 被回显导致 `[Login] 失败: 登录响应异常`），登录类型处理前移到回显之前；修复后 `[DevLoginServer] 登录成功: guest10001 → [Login] 成功`。

### P9-3.4 常用控件 + Tween 组

**验收标准**
1. 提供 ComboBox、CheckBox、Slider、Progress、TextList、TweenGroup（依次/并行）。
2. 每个控件有统一事件回调，可由 C# 与 Lua 绑定。
3. 验收：Play 演示面板逐控件操作，值变化与回调日志一致。

**验证**：Play + 日志断言。

**Completion Evidence（已完成）**
- [UIControls.cs](../FMK/Assets/Scripts/Framework/UI/UIControls.cs)：五件套全部 UGUI 动态构建（Awake 自建底图/文字，不需要 Prefab，风格对齐 ModalDlg），统一事件回调 + `Set*(value, invoke)` 程序赋值：
  - `UICheckBox`：点击整块切换勾选，`onValueChanged(bool)`，`SetIsOn/SetLabel`；
  - `UIComboBox`：点击头部展开/收起选项列表（行按钮按选项数重建），`onValueChanged(int,string)`，`AddOption/SelectIndex/SelectedText`，首选项自动选中不触发回调；
  - `UISlider`：拖动把手改值（`IBeginDragHandler/IDragHandler` + ScreenPointToLocalPoint），`onValueChanged(float)`，fill+handle 随值定位；
  - `UIProgress`：程序驱动进度条，`onValueChanged(float)`，百分比文字自动刷新；
  - `UITextList`：ScrollRect+RectMask2D 滚动文本列表，`onLineAppended(string)`，`AppendLine` 自动贴底、`Clear`。
- [TweenGroup.cs](../FMK/Assets/Scripts/Framework/UI/TweenGroup.cs)：条目化 Tween（`Prop.Move/Scale/Alpha/Fill`，`Ease.Linear/InQuad/OutQuad`），`Mode.Parallel/Sequential` 两种编排（协程驱动），`Play/Stop/onFinished`；播放完成打日志 `[TweenGroup] 播放完成`。
- [UiUtil](../FMK/Assets/Scripts/Framework/UI/UIControls.cs)：控件族共用 UGUI 最小构建工具（Child/ImageChild/LabelChild/ButtonChild/GetFont），public 供演示与业务复用。
- Lua 绑定：[LuaExtBridge.cs](../FMK/Assets/Scripts/Framework/Lua/LuaExtBridge.cs) 新增 `Lua_Ctl*` 系列 12 个全局函数（Check/Combo/Slider/Progress/Text 的 Bind+Set、`Lua_TweenBind/Play/Stop`），回调为 Lua 全局函数名（与 Lua_SetList 同款约定）；[LuaTypeRegistry.cs](../FMK/Assets/Scripts/Framework/Lua/LuaTypeRegistry.cs) SupportTypes 追加 6 个控件类型（返回值可转 userdata）。
- Play 实测（演示面板挂在 UI/MainWindow 下，execute_code 触发）：
  - C# 绑定：`[Ctl] CheckBox 回调 on=True` / `ComboBox 回调 index=1 text=法师` / `Slider 回调 value=0.75` / `Progress 回调 value=0.60` / `TextList 回调 line=第 1 行：Hello DragonNest` / `TweenGroup onFinished 回调`——值变化与回调日志一致；
  - 返回状态：`cb.IsOn=True combo=1/法师 slider=0.75 prog=0.60 lines=1 tweenPlaying=True`；
  - Tween 依次播放终态断言：`pos=(260.0,-250.0) alpha=0.20 playing=False`（Move -260→260 完成 → Alpha 1→0.2 完成）；
  - Lua 绑定：DoString 定义 6 个全局回调 + Lua_Ctl* 绑定后程序触发，`[LuaCtl] CheckBox on=0.0` / `ComboBox index=2.0 text=弓手` / `Slider value=0.30` / `Progress value=0.90` / `TextList line=Lua 追加第 2 行` / `TweenGroup onFinished(Lua)` 全部命中。
- 编译 0 error，Play Console 0 error（注：Play 中热重编译产生瞬时 NRE 属已知坑，退出 Play 重进后干净）。

### P9-3.5 窗口栈 / 返回键 / 遮罩 / 动画

**验收标准**
1. `UIMgr` 维护窗口栈：Esc/Android Back 关闭最上层。
2. 遮罩点击可配置（关闭/穿透/无响应）。
3. 打开/关闭动画期间不可重复点击（防连点）。
4. 验收：连续打开 3 个窗口，按 Back 逐层关闭；连点 5 次只打开 1 个。

**验证**：Play + `execute_code` 断言栈深度与实例数。

**实现**（状态：completed）
- [UIMgr.cs](../FMK/Assets/Scripts/Framework/UI/UIMgr.cs)：
  - 窗口栈：`Open` 入栈（复用实例重开移到栈顶）、`Close` 出栈、`Back()` 关栈顶、`CloseAll` 强制全关（不走动画）、`Stack`/`StackDepth` 只读暴露；
  - 返回键：`TickManager` 注册 `PollBackKey`（order 50），Esc / Backspace（Editor 调试）关栈顶，Android 真机 Back 自动映射 Esc；`EnableBackKey` 可全局开关；
  - 遮罩：`UIMaskMode` 枚举（None/Close/PassThrough/Block），打开时在窗口正下方生成全屏半透明遮罩（挂窗口所在层）；Close 模式遮罩带 `MaskClickHandler` 点击关窗，PassThrough 仅视觉（raycastTarget=false），Block 拦截无响应；
  - 开/关动画：TweenGroup 驱动 Scale 0.85→1（开）/1→0.9（关），时长 `AnimDuration=0.15s`，`EnableWindowAnim` 可全局开关；不动 Alpha（MainWindow 根节点 Image alpha=0 作隐形底板，刷 Alpha 会黑屏）；
  - 防连点：动画期间 `IsAnimating=true`，关闭动画中重复 Close/Back 直接丢弃；打开动画中收到 Close/Back 挂起 `PendingClose`，动画完成后自动关闭（修复：登录流程在 Login 开动画未完成时 Close 被吞导致窗口永不关闭的真实 bug）；`AnimToken` 版本号丢弃重播动画的旧 onFinished 回调。
- [UIWindow.cs](../FMK/Assets/Scripts/Framework/UI/UIWindow.cs)：新增 `MaskMode`/`Mask`/`IsAnimating`（public）与 `PendingClose`/`AnimToken`/`AnimIsClose`（internal，UIMgr 维护）。

**Play 验证证据**（Editor.log + execute_code 断言，编译 0 error、Play Console 0 error）
- 返回键监听：`[UIMgr] 返回键监听已启用（Esc / Backspace，Android Back 映射 Esc）`；
- 连开 3 窗：`stack=4 UI/MainWindow UI/BagWindow UI/ShopWindow UI/TaskWindow`（顺序与栈深正确）；
- Back 逐层关：Task→Shop→Bag 依次 `关闭窗口 ... 栈深=3/2/1`，最终 `stack=1 UI/MainWindow(open=True)`；
- 防连点（关）：同帧双击 Back，`b1=True b2=False`，栈不变且 `taskAnimating=True`（关闭动画中请求被拒）；
- 防连点（开）：同帧连点 5 次 Open BagWindow → `sameInstance=True stack=2`，日志仅 1 条 `打开窗口(新建): UI/BagWindow`（其余 4 次动画期间被拦截，OnOpen 只触发一次）；
- 遮罩三模式：Close 模式生成遮罩（`parent=Popup raycast=True belowWindow=True`），`ExecuteEvents` 模拟点击遮罩 → `clicked, animating=True` → 动画完成后 `bagOpen=False mask=destroyed`；PassThrough `raycastTarget=False`；Block `raycastTarget=True` 且点击后 `open=True`（无响应）。

---


