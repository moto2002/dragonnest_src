# ADR：Lua 绑定选型与自动导出

- 状态：已采纳（P9-2.1；2026-11-23 修订：选型 B xLua，用户决策）
- 日期：2026-11-23
- 关联任务：P9-2.1（本 ADR）、P9-2.2 HotfixManager、P9-2.3 LuaUIManager、P9-2.4 Lua 网络/模态框接口

## 背景

- 原版（反编译 src/）使用 **ToLua**：`LuaScriptMgr` + 约 90 个机器生成的 `*Wrap.cs` + 71 个 `Lua_*.cs` 绑定文件，native Lua 库（LuaDLL）**不在反编译产物中**，无法直接复用。
- FMK 现状：`MoonSharpLuaVM`（MoonSharp 2.0 纯 C# 解释器，Preset_SoftSandbox）已接入 `LuaScriptService`，`Bootstrap` 已接线；脚本层为手写的 16 个 bridge 全局函数（`UI_*` / `Game_*`）。
- P9-1.5/P9-1.6 已验证 HybridCLR（IL2CPP）热更链路：AOT 环境对“动态代码生成/新增 native 插件”非常敏感。

## 备选方案

| 方案 | 内容 | 优点 | 缺点 |
|---|---|---|---|
| A | 继续 MoonSharp，做“类型注册表 + 反射自动导出” | 纯托管、零 native 依赖、IL2CPP/HybridCLR 链路已验证；软沙箱可控；框架已接线 | 解释执行性能低于 native Lua；与原版 ToLua 脚本 API 不兼容 |
| B | 引入 ToLua / xLua | 与原版脚本生态兼容（Wrap 机制相同） | 需重新引入 native 插件（源码不在产物中），AOT 下的 LuaDLL / link.xml / 桥接层全部重做；风险高、收益存疑（原版脚本依赖 NGUI，FMK 用 UGUI，脚本本来不可直接复用） |

## 决策

**选 A**：继续 MoonSharp，新增 `LuaTypeRegistry` + `LuaBinder`，基于反射自动导出 C# 类型（public 方法/属性/字段一次注册全部可用），并生成注册清单。

理由：
1. 原版 ToLua 的 native 库缺失，方案 B 需要凭空重做整条 native 链，且原版 Lua 脚本（NGUI + protobuf + sproto 生态）在 UGUI 框架下不可直接复用，兼容收益低。
2. P9-1.5/1.6 刚把热更链路收敛到“纯托管 + HybridCLR”，方案 B 重新引入 native 依赖会破坏该结论。
3. MoonSharp 反射描述符（`UserData.RegisterType`）天然满足“自动导出”：注册一个 Type，Lua 即可访问其全部 public 成员；代价只是首次注册的反射开销。

## 实现

- `LuaTypeRegistry`：声明导出清单（全局名 → Type + 导出形态），框架默认导出 `UIMgr / XSceneMgr / TaskService / XDebug`。
- `LuaBinder`：调用 `MoonSharp.UserData.RegisterType(Type)` 注入全局表；单例服务导出**实例** userdata（静态 userdata 拿不到泛型基类 `Singleton<T>.singleton` 属性，故 Lua 侧用 `UIMgr:Open(...)` 冒号调用）；提供 Lua 函数 → C# 委托的包装（回调参数）。
- `MoonSharpLuaVM`：错误路径补全——`ScriptRuntimeException` 输出 `DecoratedMessage` + CallStack（Lua 堆栈）。
- Editor 菜单 `Tools/Lua/导出绑定清单`：反射枚举注册类型的 public 成员，产出 `Assets/StreamingAssets/Lua/binding_manifest.txt`（无 BOM）。

## 代价与缓解

- **性能**：解释执行比 native Lua 慢数倍；缓解：热路径（网络、战斗数值结算）仍在 C#，Lua 只做编排/表现。
- **API 差异**：原版脚本写法（NGUI tolua 风格）不可用；缓解：绑定清单 + `Lua_*/UI_*/Game_*` bridge 层作为对外契约。
- **AOT**：MoonSharp 反射描述符依赖 System.Reflection；热更导出类型如有新增需进 `link.xml` 保留清单（当前导出均为框架 AOT 程序集，已在 AOT 清单内）。

## 迁移路径

- P9-2.2（HotfixManager）、P9-2.3（LuaUIManager）、P9-2.4（网络/模态框接口）全部构建在 `LuaScriptService + LuaBinder` 之上。
- 若未来确需兼容原版 ToLua 脚本，`ILuaVM` 抽象已保留切换点：实现 `ToLuaLuaVM` 注入即可，上层（bridge/热修/UI）无需改动；届时再评估 native 插件的 AOT 成本。

---

## 修订：选型 B xLua（2026-11-23，用户决策）

### 背景

P9-2.1 先按选型 A（MoonSharp）完成实现并验证。用户在了解利弊后明确要求改为 xLua（Tencent 官方，Lua 5.3 + C# 桥），执行替换。

### 决策

**选 B（xLua 2.1.15 完整包 + 反射自动导出 + Generate Code）**，替换 MoonSharp。理由（用户拍板，项目侧记录）：
1. 与业界 Unity Lua 热更生态一致，社区/文档/案例最全，长期维护成本最低；
2. 原生 Lua 5.3 解释执行，性能上限高于 MoonSharp 解释器；
3. 与后续 ToLua 脚本迁移的 API 风格（`CS.` 表访问、Wrap 机制）最接近。

代价（已接受）：重新引入 native 插件（xlua.dll / libxlua 等），IL2CPP 需 Generate Code + link.xml 保底；AOT/HybridCLR 链路需重新验证（P9-1.x 已验证的 HybridCLR 闭环不受影响，但后续出包需回归）。

### 实现（替换后现状）

- 插件：`Assets/XLua`（v2.1.15 完整包源码 + Gen 产物）+ `Assets/Plugins` 原生库（Windows Editor 必需的 xlua.dll 等）。
- `XLuaLuaVM : ILuaVM`：`LuaEnv` 封装（DoString/Call/SetGlobal/GetGlobal/SetGlobalFunction/SetGlobalType）。
  - `SetGlobalFunction`：原生 `lua_CSFunction` 包装（栈取参 → object[]），变长参数语义与实现无关，不需要 CSharpCallLua 代码生成；
  - `SetGlobalType`：实例导出 `Global.Set(name, instance)`；静态导出触发反射包装后 `LoadCSTable` 取类型静态成员表设为全局；反射模式下"只注册不导出"为 no-op。
- `LuaBinder`/`LuaTypeRegistry`：清单结构不变；`ToCallback` 改用 `LuaFunction.Call`；单例服务仍走实例导出（`UIMgr:Open(...)`）。
- `Editor/XLuaGenConfig.cs`：LuaCallCSharp/CSharpCallLua 数据源复用 `LuaTypeRegistry`（默认导出 + SupportTypes + UILayer/Vector3 参数类型），运行时绑定与代码生成清单一致。
- `Assets/link.xml`：XLua 运行时 + 导出类型保留清单（IL2CPP 裁剪保底）。
- Generate Code：Editor 菜单 `XLua/Generate Code`，产物在 `Assets/XLua/Gen`（UIMgr/XSceneMgr/TaskService/XDebug/UIWindow 派生类/UILayer 等 wrap）。
- MoonSharp 已移除：`MoonSharpLuaVM.cs` 与 `Assets/Plugins/MoonSharp` 删除。

### 运行约定（xLua 与 MoonSharp 的差异点）

1. **枚举参数**：生成 wrap 的 `Assignable` 对枚举只认 userdata —— Lua 侧传 `CS.NewFramework.UI.UILayer.Popup`（不能传数字/字符串）；枚举**返回值**为 userdata，`tostring(w.Layer)` 可读。
2. **数字**：Lua number ↔ C# double/int 转换正常；Lua 侧整数乘除注意浮点。
3. **C# 对象访问**：`CS.` 全局表（如 `CS.UnityEngine.Time.deltaTime`）+ 导出实例 userdata，public 成员均可用。
4. **错误**：`LuaException` 自带 `lua error: ... + stack traceback`，`LuaScriptService` 统一捕获上抛 `OnScriptError`。
5. **回调**：Lua function 经 `LuaBinder.ToCallback` 包装为 `Func<object[], object>`（多返回值取首个）。

### 验证（Play，Windows Editor Mono）

- 启动：`[Lua] 运行时: XLuaLuaVM`、`[LuaBinder] 自动导出完成: 4/4`、`LuaScriptService OK (runtime=True) binder=4 types LuaUIBridge OK ui_flow=True`，error=0。
- `UIMgr:Open/Close/IsOpen`（含 CS 枚举传参、返回 UIWindow userdata、属性 Key/Root/Layer）✓
- `TaskService:Claim(1)` 返回任务文本 ✓；`XSceneMgr:LoadScene('Dungeon')` 切场景 ✓
- 参数覆盖 number/boolean/string ✓；负向 `error('lua boom')` 捕获并带 Lua 堆栈 ✓
- 回归：LaunchGame 热更 mock 流程正常（lua_main 下载 OK），error=0。
