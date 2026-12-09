# P9 任务详情 · Lua 生态

> 返回索引：[p9-tasks.md](p9-tasks.md)

---

## P9-2 Lua 生态

### P9-2.1 Lua 绑定选型与自动导出

**背景**：原始 ToLua 90 个 Wrap + 71 个 Lua_ 绑定；当前 MoonSharp 仅手写 16 个 bridge 函数。

**决策点**：A. 继续 MoonSharp，做"注册表 + 反射/源生成"；B. 引入 ToLua/xLua 以兼容原版脚本。**必须先出 ADR 再动手。**（最终落定：B/xLua，见 ADR 修订节）

**验收标准**
1. 产出 `docs/adr/lua-binding.md`，记录选型、代价、迁移路径。
2. 若选 A：提供 `LuaBinder`（注册类型/方法/属性）+ `LuaTypeRegistry`，并生成注册清单。
3. Lua 可成功调用 `UIMgr.Open/Close`、`XSceneMgr.LoadScene`、`TaskService.Claim` 三类服务。
4. 参数/返回值覆盖：string、number、bool、table、回调函数。
5. 错误路径：Lua 传错类型不崩溃，返回 false 并输出 Lua 堆栈。

**验证**：`execute_code` 执行 Lua 片段断言返回值；Play 日志。

**Completion Evidence（已完成；2026-11-23 修订：按用户决策替换为选型 B xLua，MoonSharp 已移除）**
- ADR：[docs/adr/lua-binding.md](./adr/lua-binding.md)——含修订节「选型 B xLua（用户决策）」：理由（生态一致/性能上限/与 ToLua 脚本迁移 API 风格最接近）、代价（重新引入 native 插件、IL2CPP 需 Generate Code + link.xml）、运行约定（枚举传 `CS.` userdata、错误带 traceback 等）。
- [LuaTypeRegistry.cs](../FMK/Assets/Scripts/Framework/Lua/LuaTypeRegistry.cs)：导出清单 `UIMgr/XSceneMgr/TaskService/XDebug`（单例走**实例导出**）+ `SupportTypes`（UIWindow 派生类只声明可见性，xLua 反射模式自动转换返回值 userdata）。
- [LuaBinder.cs](../FMK/Assets/Scripts/Framework/Lua/LuaBinder.cs)：批量注册（单类型失败告警跳过）+ `ToCallback`（`LuaFunction.Call` → `Func<object[], object>`，多返回值取首个）+ ArgString/ArgInt/ArgBool 参数工具。`ILuaVM.SetGlobalType(name, type, instance)` 新接口。
- [XLuaLuaVM.cs](../FMK/Assets/Scripts/Framework/Lua/XLuaLuaVM.cs)：`LuaEnv` 封装；`SetGlobalFunction` 用原生 `lua_CSFunction` 包装（变长参数 object[]，无需 CSharpCallLua 生成）；静态导出走 `LoadCSTable` 类型表；`Dispose` 释放 `LuaEnv`。
- 代码生成：[XLuaGenConfig.cs](../FMK/Assets/Scripts/Editor/XLuaGenConfig.cs)（数据源复用 `LuaTypeRegistry` + UILayer/Vector3 参数类型）→ `XLua/Generate Code` → `Assets/XLua/Gen`；[link.xml](../FMK/Assets/link.xml) IL2CPP 裁剪保底。
- 清单生成：`Tools/Lua/导出绑定清单` → [binding_manifest.txt](../FMK/Assets/StreamingAssets/Lua/binding_manifest.txt)（反射枚举 public 方法/属性/字段，UTF-8 无 BOM）。
- Bootstrap 接线：`lua.Initialize(new XLuaLuaVM())`，bridge 注册前执行 `LuaBinder.Register`，日志 `[Lua] 运行时: XLuaLuaVM` + `[LuaBinder] 自动导出完成: 4/4 个类型`。
- execute_code 实测（Play，Windows Editor Mono）：
  - 正向：`UIMgr:Open('UI/BagWindow')` / `Open('UI/BagWindow', CS.NewFramework.UI.UILayer.Popup)`（CS 枚举 userdata）返回 UIWindow userdata；属性 `w.Key`/`w.Root.name`/`w.Layer` 可读；`Close`/`IsOpen` true/false 正确；`TaskService:Claim(1)` 返回 `已领取: 每日登录 +100 钻石`；`XSceneMgr:LoadScene('Dungeon')` 返回 true；
  - 参数覆盖：C#→Lua `number:1.5|boolean:true|string:hello` 正确；Lua→C# 回调经 `UI_BindButton`（启动脚本 `ui_flow=True` 覆盖）；
  - 全局读写：`GetGlobal('UI_FLOW_VERSION')=1`，`SetGlobal/GetGlobal` 往返 `v123`；
  - 负向：`UIMgr:Open('UI/BagWindow', 4)`（数字枚举，生成 wrap Assignable 不认）→ `[Lua] ... invalid arguments` + Lua 堆栈，不崩溃；`error('lua boom')` 捕获带 traceback；
  - 运行约定：枚举参数必须传 `CS.NewFramework.UI.UILayer.Popup` userdata（生成 wrap `Assignable` 只认 userdata），枚举返回值为 userdata。
- 全量回归（重启 Play 干净跑）：error=0，`[Bootstrap] LuaScriptService OK (runtime=True) binder=4 types LuaUIBridge OK ui_flow=True`，热更 mock `lua_main` 下载 OK。
- Android IL2CPP/ARM64 构建验证（2026-11-23）：`Build/Android/FMK-android.apk` 构建成功（errors=0）；APK 内 `lib/arm64-v8a/libxlua.so`（993KB，ELF64/AArch64 校验通过），HybridCLR AOTDlls/Lua/bin 结构完整。
- Android 真机验证（MuMu 模拟器，x86_64 转 ARM64，2026-11-23）：xLua 运行时加载 OK（`[Lua] 运行时: XLuaLuaVM`）、`[LuaBinder] 4/4`、热更全链路走通（buildin-version 读取 → manifest 1.0.1 → 版本比较 → 下载确认 UI 点击 → 4 文件下载 → HybridCLR AOT 元数据 ok=4 fail=0 → TestEntrance.dll 热加载 → `LaunchGame OK → Finish → 进入游戏期`）。
- 真机验证中发现并修复 4 个缺陷：
  1. `Bootstrap.cs` manifest 联调 URL 在 Android 拼出 `file://jar:file://` 双协议 → 仅无 scheme 时补 `file://`；
  2. `XPath.ReadStreamingAssetsText` 在 Android 用 `File.ReadAllText` 读不到 APK 内文件（buildin 回退 0.0.0 → 版本比较失败）→ 改走 AssetManager（JNI 同步读，启动期小文件可接受）；
  3. **全工程缺 EventSystem**（UGUI 按钮永远无响应，Editor 下因验证未走真实点击而未暴露）→ `UIMgr.Initialize` 确保创建 EventSystem + StandaloneInputModule；
  4. `LoadingWindow.BindDialogs` 回调先 `HideConfirm()` 置空再 `_onConfirmOk?.Invoke()` → 确认下载后更新流程永远不推进 → 改为先取出回调再隐藏。
- MuMu 自动化经验：模拟器 `input tap` 注入的坐标经 rotation 变换，Unity（横屏 1920x1080 坐标系）收到 `(x, 1080-y)`；另发现模拟器空闲一段时间会误冻前台应用（cached apps freezer），表现为点击/日志全部无响应，重启应用即可恢复。

### P9-2.2 HotfixManager（脚本热修）

**背景**：原始 `Hotfix.cs` + `HotfixManager` 做远程 Lua 热修（URL + `PlayerPrefs["hotfixversion"]`）。

**验收标准**
1. 补丁清单（版本、URL、MD5、脚本列表）+ 本地缓存目录 + 版本落盘。
2. 下载→校验→加载→失败回滚（保留上一版可用脚本）。
3. 提供 `Lua_Reload` 之外的 `Hotfix_Apply(version)` / `Hotfix_Status()`。
4. 验收：修改 `ui_flow.txt` 文案 → 打补丁 → 运行时生效；MD5 错误时旧脚本继续可用且 warning 明确。
5. 补丁不影响 C# 编译产物，纯脚本层可回滚。

**验证**：Play + 本地静态服务器/StreamingAssets 补丁包；日志与 UI 文本断言。

**实现与验证（2026-11-23，已完成）**：
- `Framework/Lua/HotfixManager.cs`（Singleton + 协程状态机，Bootstrap 每帧驱动 `Update()`）：
  - 清单：JSON `{version, scripts:[{name, md5}]}`（JsonUtility，IL2CPP 安全），URL = `BaseUrl + manifest.{version}.json` / `BaseUrl + {name}`，支持 `file://` 本地目录与 http；
  - 缓存：`persistentDataPath/update/hotfix/{version}/manifest.json + 脚本文件`（按版本目录隔离）+ `version.txt` 版本落盘（路径用 `Caching.GetPersistentDataPath` 静态委托拼，避免 Bootstrap 中 Restore 先于 `Caching.Init` 的时序问题）；
  - 流程：下载清单 → 逐脚本下载 + `Caching.GetMD5` 校验 → 全部通过才提交（落盘 → 注入内存 overrides → `LuaScriptService.DoFile` 重执行）；任一步失败整体放弃，内存 overrides 与落盘旧版原样保留（回滚）；加载阶段失败还会还原 overrides 快照 + version.txt；
  - `Restore()`：启动时读 version.txt + 版本目录恢复 overrides（Bootstrap 在 `lua.DoFile("Lua/ui_flow.txt")` 之前调用，补丁优先于内置脚本）。
- `LuaScriptService`：`DoFile` 优先查热修 overrides（补丁 → bundle → Resources → 磁盘）；`Initialize` 注册全局函数 `Hotfix_Apply(version)`（异步启动，返回状态行）与 `Hotfix_Status()`。
- Play 验证（execute_code + file:// 本地补丁包，正向 2.0.0 / 负向 9.9.9）：
  - 正向：补丁脚本（`UI_FLOW_VERSION=99`、背包文案改"金币 x888(热修)"）下载 → MD5 通过 → `state=Done version=2.0.0 scripts=1`，`GetGlobal('UI_FLOW_VERSION')=99`，打开背包窗口 `UI_GetText('UI/BagWindow','Panel/Item1')` = `金币 x888(热修)`（原版 x999）→ 运行时生效；
  - 负向：MD5 错误 → `state=Error error=MD5 校验失败: Lua/ui_flow.txt expected=... actual=...`，AppliedVersion 仍 2.0.0、overrides 仍 1 个、`UI_FLOW_VERSION` 仍 99（旧脚本继续可用，error 日志明确）；
  - Lua 全局函数：`Hotfix_Status()` 返回完整状态行；`Hotfix_Apply('')` 空版本安全拒绝；
  - 版本落盘：重启 Play 后 `Restore()` 日志恢复（overrideCount=1 appliedVersion=2.0.0，未下载）+ `UI_FLOW_VERSION=99`；
  - 清理与回归：`ResetToClean()` 删 version.txt 回到无补丁态；干净重启 Play `luaAvail=True`、`ui_flow=True`、`UI_FLOW_VERSION=1`、error=0。
- 验证途中发现的两个环境级坑（已记入经验）：
  1. **MCP `refresh_unity` 假成功**（"recovered after disconnect/retry" 但编译实际未发生）→ 编译统一改走 `execute_code` 调 `AssetDatabase.Refresh() + CompilationPipeline.RequestScriptCompilation()`；
  2. **Play 期间 Editor domain reload 会清空全部托管状态**（`_shell=null` → 每帧 NRE、Lua VM 丢失、单例字段重置），表现为"BaseUrl 丢失/状态错乱"→ 遇到即 stop+play 重启再验；
  3. 代码坑复确认：手动 MoveNext 协程不展开嵌套 IEnumerator（P9-1.2 教训在 HotfixManager 同样适用），`yield return DownloadBytes(...)` 改为 `while (nested.MoveNext()) yield return null`（该 bug 导致清单下载协程一步未跑、回调均未调用）。

### P9-2.3 LuaUIManager（Lua 打开/销毁面板）

**背景**：原始 `LuaUIManager.Load/Hide/GetDlgObj/IDDestroy/Clear`；当前 Lua 只能 `UI_Open` 已注册窗口。

**验收标准**
1. 提供 `Lua_LoadUI(name)`、`Lua_HideUI(name)`、`Lua_DestroyUI(name)`、`Lua_GetUI(name)`。
2. 支持按名字加载未注册 Prefab（走资源层），并注册到 UIMgr。
3. 同一面板重复 Load 不重复实例化；Destroy 后实例真正销毁。
4. 验收：Lua 打开商店并绑定按钮 → Hide → 再显示 → Destroy，四步状态正确。

**验证**：Play + `execute_code` 断言 `UIMgr.GetInstance` 与 activeSelf。

**实现**（2026-11-23，completed）
- `UIMgr.DestroyWindow(key)`（[UIMgr.cs](../FMK/Assets/Scripts/Framework/UI/UIMgr.cs)）：关闭 + `Object.Destroy` 实例 + 从 `_windows/_instances` 反注册，同 key 下次 Open 重新实例化。
- `LuaUIManager`（[LuaUIManager.cs](../FMK/Assets/Scripts/Framework/Lua/LuaUIManager.cs)）：静态类，`Register(lua)` 注册 `Lua_LoadUI/Lua_HideUI/Lua_DestroyUI/Lua_GetUI` 四全局函数，语义对应原版 `Load/Hide/IDDestroy/GetDlgObj`。
  - `Load`：实例已存在 → 复用并 `UIMgr.Open` 恢复可见（不重复实例化）；否则 `XResourceLoaderMgr.GetData`（热更 bundle 优先）→ 失败回退 `Resources.Load` 全路径（GetData 内部回退会剥 "UI/" 前缀，故需补一次全路径）→ `RegisterPrefab` + `Open`。
  - `Hide`：`UIMgr.Close`（隐藏不销毁，实例保留）；`Destroy`：`UIMgr.DestroyWindow`（真销毁+反注册）；`Get`：`UIMgr.GetInstance`。
- `Bootstrap.cs` 在 `LuaUIBridge.Register` 后追加 `LuaUIManager.Register(lua)`。

**完成证据**（Play + execute_code，`luaAvail=True`）
1. 四函数就绪：Lua 侧 `lua.Call("Lua_LoadUI"/"Lua_GetUI"/"Lua_DestroyUI", ...)` 全部生效（C# 直调同样通过）。
2. 未注册 Prefab 走资源层：Load `"UI/ShopWindow"` → `load=True`，实例注册进 UIMgr（GetInstance 非 null、activeSelf=True、IsOpen=True），`UI_BindButton("Panel/CloseButton","on_shop_close")=True`。
3. 重复 Load 不重复实例化：第二次/第三次 Load 均 `sameRef=True`（同一 GameObject 引用），activeSelf 恢复 True。
4. Hide：`activeAfterHide=False`、`openAfterHide=False`、实例仍在（instStill=True）。
5. Destroy 真销毁：`destroy=True`，反注册后 GetInstance=null、IsOpen=False；跨帧场景查找 `GameObject.Find("UI/ShopWindow")=False`（Destroy 帧末生效，同帧检查需注意）。
6. 负向：`Load/Hide/Destroy("UI/NotExistPanel")` 全部 False，`Get`=null，无异常。
7. 无 CS 编译错误、无 NRE（仅既有 `LoadImm failed: UI err=Loading` 警告，bundle "UI" 不在清单属已知现象，Resources 回退已覆盖）。


### P9-2.4 Lua 网络/模态框/UI 工具接口

**背景**：原始 `ILuaNetwork/IModalDlg/IUiUtility/ILuaExtion`。

**验收标准**
1. `Lua_Rpc(type, bytes, callback)`：Lua 发起一次请求，回调收到 payload。
2. `Lua_Confirm(title, content, onOk, onCancel)`：确认框双按钮回调正确。
3. `Lua_Toast(msg)` / `Lua_OpenUI` / `Lua_CloseUI` 可用。
4. 验收：Lua 脚本完成“发请求 → 弹确认 → 回调里打开面板”一整条链。

**验证**：Play + DevLoginServer 返回固定包；日志断言。

**实现**（2026-11-23，completed）
- `ModalDlg` + `Toast`（[ModalDlg.cs](../FMK/Assets/Scripts/Framework/UI/ModalDlg.cs)）：运行时动态构建 UGUI（无 Prefab），挂在 UIMgr Popup / Toast 层；确认框全屏遮罩 + 确定/取消双按钮，点击自动关闭并回调；Toast 2 秒自动销毁。新增 `UIMgr.GetLayer(UILayer)` 提供层级挂点。
- `LuaExtBridge`（[LuaExtBridge.cs](../FMK/Assets/Scripts/Framework/Lua/LuaExtBridge.cs)）：注册 `Lua_Rpc`（NetManager.SendRpc，tag 自动配对，响应回调收 UTF8 payload 文本、错误回调收错误码；回调为 Lua 全局函数名，与 UI_BindButton 同款约定）、`Lua_Confirm`、`Lua_Toast`、`Lua_OpenUI`（等价 Lua_LoadUI）、`Lua_CloseUI`（等价 Lua_DestroyUI）。
- `DevLoginServer`：未知 RpcRequest 一律回显（同 tag + 原 payload），供 Lua_Rpc 链路验证。
- `Bootstrap.cs` 追加 `LuaExtBridge.Register(lua)`。

**完成证据**（Play + execute_code + lua.DoString，`connected=True`）
1. 全链（Lua 脚本一条道）：`Lua_Rpc(9001,"ping",...)` → `p24_sent=True`、DevLoginServer 回显 → 响应回调收到 `"resp:ping"` → 回调里弹 `Lua_Confirm`（`ModalDlg.IsShowing=True`）+ `Lua_Toast`。
2. 确认框 OK：点击 OkButton → `state=resp:ping|ok`，回调里 `Lua_OpenUI("UI/ShopWindow","Popup")` 打开商店（`shopOpen=True`），确认框自动关闭。
3. 确认框 Cancel：再次 `Lua_Confirm` → 点 CancelButton → `state=resp:ping|ok|cancel`，不触发开面板，商店保持原状态。
4. Toast：弹出瞬间 `GameObject.Find("[Toast]")=True`，2 秒后自动销毁（首次断言时已过期即证明自动消失）。
5. `Lua_CloseUI("UI/ShopWindow")` → `True`，实例销毁、IsOpen=False。
6. 无 CS 编译错误、无运行时错误。

---


