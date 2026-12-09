using System;
using System.Collections.Generic;
using XLua;
using NewFramework.Core;

namespace NewFramework.Lua
{
    /// <summary>
    /// Lua 绑定器（选型 B：xLua + 反射自动导出，见 docs/adr/lua-binding.md 修订）。
    ///
    /// 职责：
    ///   1. 把 <see cref="LuaTypeRegistry"/> 里的 C# 类型批量导出为 Lua 全局对象
    ///      （public 方法/属性/字段由 xLua 反射包装自动导出，无需手写 Wrap；
    ///       Editor 侧可跑 XLua/Generate Code 生成本地 wrap，接口不变）；
    ///   2. 提供 Lua 函数 → C# 委托（<see cref="ToCallback"/>）与参数转换工具，
    ///      bridge 层（UI_*/Game_* 等）直接复用。
    ///
    /// Lua 调用形态（单例服务为实例导出，冒号调用）：
    ///   UIMgr:Open("UI/MainWindow")
    ///   XSceneMgr:LoadScene("core_main")
    ///   TaskService:Claim(1)
    /// </summary>
    public static class LuaBinder
    {
        /// <summary>
        /// 注册类型清单到 Lua 全局表。需在 VM 初始化之后、业务脚本执行之前调用。
        /// 单个类型注册失败只告警跳过，不中断其它类型。
        /// </summary>
        /// <returns>成功导出的类型个数</returns>
        public static int Register(LuaScriptService lua, LuaTypeEntry[] entries = null)
        {
            if (lua == null || !lua.IsAvailable) return 0;
            // P6-2：默认走框架 + 业务（Extra）合并条目；显式传 entries 时只注册传入清单
            if (entries == null)
            {
                var list = new List<LuaTypeEntry>();
                foreach (LuaTypeEntry e in LuaTypeRegistry.AllEntries) list.Add(e);
                entries = list.ToArray();
            }

            // 支持类型先注册（不导出全局）：保证导出方法的返回值能转 userdata
            foreach (Type support in LuaTypeRegistry.AllSupportTypes)
            {
                try { lua.VM.SetGlobalType(null, support); }
                catch (Exception ex)
                {
                    XDebug.singleton.AddErrorLog("[LuaBinder] 支持类型注册失败: ",
                        support.Name, " —— ", ex.Message);
                }
            }

            int ok = 0;
            foreach (LuaTypeEntry entry in entries)
            {
                if (entry == null || entry.Type == null || string.IsNullOrEmpty(entry.GlobalName)) continue;

                try
                {
                    object instance = entry.InstanceGetter != null ? entry.InstanceGetter() : null;
                    lua.VM.SetGlobalType(entry.GlobalName, entry.Type, instance);
                    ok++;
                }
                catch (Exception ex)
                {
                    XDebug.singleton.AddErrorLog("[LuaBinder] 注册失败: ", entry.GlobalName, " —— ", ex.Message);
                }
            }

            XDebug.singleton.AddLog("[LuaBinder] 自动导出完成: ", ok.ToString(),
                "/", entries.Length.ToString(), " 个类型");
            return ok;
        }

        /// <summary>
        /// 把脚本传入的"函数"参数包装成 C# 委托（回调参数覆盖）。
        /// 传入 <see cref="LuaFunction"/> 均可；非函数返回 null。
        /// </summary>
        public static Func<object[], object> ToCallback(ILuaVM vm, object luaFunction)
        {
            if (luaFunction == null || vm == null) return null;
            if (luaFunction is Func<object[], object> managed) return managed;

            XLuaLuaVM xlua = vm as XLuaLuaVM;
            if (xlua == null) return null;
            if (!(luaFunction is LuaFunction fn)) return null;

            // LuaFunction 生命周期与绑定同长，不 Dispose（GC 侧由 xLua 引用表托管）
            return args =>
            {
                object[] result = fn.Call(args ?? Array.Empty<object>());
                return result != null && result.Length > 0 ? result[0] : null;
            };
        }

        // ============================================================
        //  参数转换工具（bridge 层通用：Lua 数字是 double，类型错返回默认值）
        // ============================================================

        public static string ArgString(object[] args, int index)
        {
            if (args == null || index < 0 || index >= args.Length || args[index] == null)
                return string.Empty;
            return args[index] as string ?? args[index].ToString();
        }

        public static int ArgInt(object[] args, int index)
        {
            if (args == null || index < 0 || index >= args.Length || args[index] == null)
                return 0;
            try { return Convert.ToInt32(args[index]); }
            catch { return 0; }
        }

        public static bool ArgBool(object[] args, int index)
        {
            if (args == null || index < 0 || index >= args.Length || args[index] == null)
                return false;
            if (args[index] is bool b) return b;
            try { return Convert.ToBoolean(args[index]); }
            catch { return false; }
        }

        /// <summary>收集所有函数参数为 C# 委托（回调个数不限），失败的跳过。</summary>
        public static List<Func<object[], object>> ArgCallbacks(ILuaVM vm, object[] args)
        {
            var list = new List<Func<object[], object>>();
            if (args == null || vm == null) return list;

            foreach (object arg in args)
            {
                Func<object[], object> callback = ToCallback(vm, arg);
                if (callback != null) list.Add(callback);
            }
            return list;
        }
    }
}
