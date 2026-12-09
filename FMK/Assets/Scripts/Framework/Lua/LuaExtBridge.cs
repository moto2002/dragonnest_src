using System;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using NewFramework.Core;
using NewFramework.Net;
using NewFramework.UI;

namespace NewFramework.Lua
{
    /// <summary>
    /// Lua 网络 / 模态框 / UI 工具桥接（对应原版 ILuaNetwork + IModalDlg + IUiUtility，P9-2.4）。
    ///
    ///   Lua_Rpc(type, payload, onRespond[, onError]) → bool
    ///       发起一次 RPC 请求（NetManager.SendRpc，tag 自动配对）；
    ///       响应回调收到 payload 文本（UTF8），错误回调收到错误码数字。
    ///       回调为 Lua 全局函数名（与 UI_BindButton 同款约定）。
    ///   Lua_Confirm(title, content, onOk, onCancel)  → 弹模态确认框，点击按钮回调对应全局函数
    ///   Lua_Toast(msg)                               → Toast 轻提示（2 秒自动消失）
    ///   Lua_OpenUI(name[, layer])                    → 加载并打开面板（等价 Lua_LoadUI）
    ///   Lua_CloseUI(name)                            → 真销毁面板（等价 Lua_DestroyUI）
    ///   Lua_SetList(name, count, fillFunc)           → 循环列表（WrapContent）：设置条数并绑定填充回调；
    ///                                                  fillFunc 为 Lua 全局函数名，入参 index（number），返回行文本 string
    ///   Lua_UpdateList(name, count)                  → 只改条数（数据增删，节点复用不重建）
    ///   Lua_RefreshList(name)                        → 条数不变、内容变化时强制重填可见节点
    ///
    /// 常用控件绑定（P9-3.4，name 为窗口实例内控件节点名，回调均为 Lua 全局函数名）：
    ///   Lua_CtlCheck(name, func)                     → 勾选框绑定回调 func(on: bool)
    ///   Lua_CtlCheckSet(name, on)                    → 程序赋值（触发回调）
    ///   Lua_CtlCombo(name, func)                     → 下拉框绑定回调 func(index: number, text: string)
    ///   Lua_CtlComboSelect(name, index)              → 程序选中（触发回调）
    ///   Lua_CtlSlider(name, func)                    → 滑块绑定回调 func(value: number)
    ///   Lua_CtlSliderSet(name, value)                → 程序赋值（触发回调）
    ///   Lua_CtlProgressBind(name, func)              → 进度条绑定回调 func(value: number)
    ///   Lua_CtlProgress(name, value)                 → 程序赋值（触发回调）
    ///   Lua_CtlTextBind(name, func)                  → 文本列表绑定回调 func(line: string)
    ///   Lua_CtlTextAppend(name, line)                → 追加一行（触发回调）
    ///   Lua_TweenBind(name, func)                    → Tween 组绑定完成回调 func()
    ///   Lua_TweenPlay(name) / Lua_TweenStop(name)    → 播放 / 停止
    /// </summary>
    public static class LuaExtBridge
    {
        /// <summary>把网络/模态框/UI 工具函数注册到 Lua 全局表。需在 Lua 运行时初始化之后调用。</summary>
        public static void Register(LuaScriptService lua)
        {
            if (lua == null) return;

            lua.SetGlobalFunction("Lua_Rpc", args =>
            {
                uint type = ArgU32(args, 0);
                byte[] payload = ArgBytes(args, 1);
                string onRespond = Arg(args, 2);
                string onError = args != null && args.Length > 3 ? Arg(args, 3) : null;

                return NetManager.singleton.SendRpc(type, payload,
                    (buffer, length) => // 主线程（NetManager.Update 轮询分发）
                    {
                        string text = Encoding.UTF8.GetString(buffer, 0, length);
                        XDebug.singleton.AddLog("[LuaRPC] 响应 type=", type.ToString(), " text=", text);
                        if (!string.IsNullOrEmpty(onRespond)) lua.Call(onRespond, text);
                    },
                    code =>
                    {
                        XDebug.singleton.AddWarningLog("[LuaRPC] 错误 code=", code.ToString());
                        if (!string.IsNullOrEmpty(onError)) lua.Call(onError, Convert.ToDouble(code));
                    });
            });

            lua.SetGlobalFunction("Lua_Confirm", args =>
            {
                string title = Arg(args, 0);
                string content = Arg(args, 1);
                string onOk = Arg(args, 2);
                string onCancel = Arg(args, 3);

                ModalDlg.Show(title, content,
                    delegate { if (!string.IsNullOrEmpty(onOk)) lua.Call(onOk); },
                    delegate { if (!string.IsNullOrEmpty(onCancel)) lua.Call(onCancel); });
                return null;
            });

            lua.SetGlobalFunction("Lua_Toast", args =>
            {
                Toast.Show(Arg(args, 0));
                return null;
            });

            lua.SetGlobalFunction("Lua_OpenUI", args =>
            {
                string name = Arg(args, 0);
                UILayer layer = UILayer.Window;
                if (!string.IsNullOrEmpty(Arg(args, 1))) Enum.TryParse(Arg(args, 1), true, out layer);
                return LuaUIManager.Load(name, layer);
            });

            lua.SetGlobalFunction("Lua_CloseUI", args =>
            {
                return LuaUIManager.Destroy(Arg(args, 0));
            });

            lua.SetGlobalFunction("Lua_SetList", args =>
            {
                string name = Arg(args, 0);
                int count = ArgInt(args, 1);
                string fillFunc = Arg(args, 2);

                WrapContent wrap = FindWrap(name);
                if (wrap == null) return false;

                wrap.onFillItem = delegate (RectTransform node, int index)
                {
                    object[] result = lua.Call(fillFunc, Convert.ToDouble(index));
                    string text = result != null && result.Length > 0 && result[0] != null
                        ? result[0].ToString()
                        : string.Empty;
                    Text label = node.GetComponentInChildren<Text>();
                    if (label != null) label.text = text;
                };
                wrap.SetCount(count);
                return true;
            });

            lua.SetGlobalFunction("Lua_UpdateList", args =>
            {
                WrapContent wrap = FindWrap(Arg(args, 0));
                if (wrap == null) return false;
                wrap.SetCount(ArgInt(args, 1));
                return true;
            });

            lua.SetGlobalFunction("Lua_RefreshList", args =>
            {
                WrapContent wrap = FindWrap(Arg(args, 0));
                if (wrap == null) return false;
                wrap.RefreshAll();
                return true;
            });

            // ---------- 常用控件（P9-3.4） ----------

            lua.SetGlobalFunction("Lua_CtlCheck", args =>
            {
                UICheckBox ctl = FindCtl<UICheckBox>(Arg(args, 0));
                if (ctl == null) return false;
                string func = Arg(args, 1);
                ctl.onValueChanged += on => lua.Call(func, Convert.ToDouble(on));
                return true;
            });

            lua.SetGlobalFunction("Lua_CtlCheckSet", args =>
            {
                UICheckBox ctl = FindCtl<UICheckBox>(Arg(args, 0));
                if (ctl == null) return false;
                ctl.SetIsOn(ArgBool(args, 1));
                return true;
            });

            lua.SetGlobalFunction("Lua_CtlCombo", args =>
            {
                UIComboBox ctl = FindCtl<UIComboBox>(Arg(args, 0));
                if (ctl == null) return false;
                string func = Arg(args, 1);
                ctl.onValueChanged += (index, text) => lua.Call(func, Convert.ToDouble(index), text);
                return true;
            });

            lua.SetGlobalFunction("Lua_CtlComboSelect", args =>
            {
                UIComboBox ctl = FindCtl<UIComboBox>(Arg(args, 0));
                if (ctl == null) return false;
                ctl.SelectIndex(ArgInt(args, 1));
                return true;
            });

            lua.SetGlobalFunction("Lua_CtlSlider", args =>
            {
                UISlider ctl = FindCtl<UISlider>(Arg(args, 0));
                if (ctl == null) return false;
                string func = Arg(args, 1);
                ctl.onValueChanged += v => lua.Call(func, Convert.ToDouble(v));
                return true;
            });

            lua.SetGlobalFunction("Lua_CtlSliderSet", args =>
            {
                UISlider ctl = FindCtl<UISlider>(Arg(args, 0));
                if (ctl == null) return false;
                ctl.SetValue((float)ArgDouble(args, 1));
                return true;
            });

            lua.SetGlobalFunction("Lua_CtlProgressBind", args =>
            {
                UIProgress ctl = FindCtl<UIProgress>(Arg(args, 0));
                if (ctl == null) return false;
                string func = Arg(args, 1);
                ctl.onValueChanged += v => lua.Call(func, Convert.ToDouble(v));
                return true;
            });

            lua.SetGlobalFunction("Lua_CtlProgress", args =>
            {
                UIProgress ctl = FindCtl<UIProgress>(Arg(args, 0));
                if (ctl == null) return false;
                ctl.SetProgress((float)ArgDouble(args, 1));
                return true;
            });

            lua.SetGlobalFunction("Lua_CtlTextBind", args =>
            {
                UITextList ctl = FindCtl<UITextList>(Arg(args, 0));
                if (ctl == null) return false;
                string func = Arg(args, 1);
                ctl.onLineAppended += line => lua.Call(func, line);
                return true;
            });

            lua.SetGlobalFunction("Lua_CtlTextAppend", args =>
            {
                UITextList ctl = FindCtl<UITextList>(Arg(args, 0));
                if (ctl == null) return false;
                ctl.AppendLine(Arg(args, 1));
                return true;
            });

            lua.SetGlobalFunction("Lua_TweenBind", args =>
            {
                TweenGroup ctl = FindCtl<TweenGroup>(Arg(args, 0));
                if (ctl == null) return false;
                string func = Arg(args, 1);
                ctl.onFinished += delegate { lua.Call(func); };
                return true;
            });

            lua.SetGlobalFunction("Lua_TweenPlay", args =>
            {
                TweenGroup ctl = FindCtl<TweenGroup>(Arg(args, 0));
                if (ctl == null) return false;
                ctl.Play();
                return true;
            });

            lua.SetGlobalFunction("Lua_TweenStop", args =>
            {
                TweenGroup ctl = FindCtl<TweenGroup>(Arg(args, 0));
                if (ctl == null) return false;
                ctl.Stop();
                return true;
            });
        }

        /// <summary>从已打开的面板实例中找 WrapContent（实例根 → 递归子节点）。</summary>
        private static WrapContent FindWrap(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;

            GameObject instance = UIMgr.singleton.GetInstance(name);
            if (instance == null)
            {
                XDebug.singleton.AddWarningLog("[LuaList] 窗口未打开: ", name);
                return null;
            }

            WrapContent wrap = instance.GetComponentInChildren<WrapContent>(true);
            if (wrap == null)
                XDebug.singleton.AddWarningLog("[LuaList] 面板内找不到 WrapContent: ", name);
            return wrap;
        }

        /// <summary>从已打开的面板实例中找控件（实例根 → 递归子节点，P9-3.4）。</summary>
        private static T FindCtl<T>(string name) where T : Component
        {
            if (string.IsNullOrEmpty(name)) return null;

            GameObject instance = UIMgr.singleton.GetInstance(name);
            if (instance == null)
            {
                XDebug.singleton.AddWarningLog("[LuaCtl] 窗口未打开: ", name);
                return null;
            }

            T ctl = instance.GetComponentInChildren<T>(true);
            if (ctl == null)
                XDebug.singleton.AddWarningLog("[LuaCtl] 面板内找不到控件: ", typeof(T).Name, " ", name);
            return ctl;
        }

        // ============================================================
        //  参数转换（Lua number → Int64/Double；payload 支持 string / byte[]）
        // ============================================================

        private static uint ArgU32(object[] args, int index)
        {
            if (args == null || index < 0 || index >= args.Length || args[index] == null) return 0;
            return Convert.ToUInt32(Convert.ToDouble(args[index]));
        }

        private static int ArgInt(object[] args, int index)
        {
            if (args == null || index < 0 || index >= args.Length || args[index] == null) return 0;
            return Convert.ToInt32(Convert.ToDouble(args[index]));
        }

        private static double ArgDouble(object[] args, int index)
        {
            if (args == null || index < 0 || index >= args.Length || args[index] == null) return 0;
            return Convert.ToDouble(args[index]);
        }

        private static bool ArgBool(object[] args, int index)
        {
            if (args == null || index < 0 || index >= args.Length || args[index] == null) return false;
            if (args[index] is bool b) return b;
            try { return Convert.ToBoolean(args[index]); }
            catch { return false; }
        }

        private static byte[] ArgBytes(object[] args, int index)
        {
            if (args == null || index < 0 || index >= args.Length || args[index] == null) return Array.Empty<byte>();

            if (args[index] is byte[]) return (byte[])args[index];
            return Encoding.UTF8.GetBytes(args[index].ToString());
        }

        private static string Arg(object[] args, int index)
        {
            if (args == null || index < 0 || index >= args.Length || args[index] == null) return string.Empty;
            return args[index] as string ?? args[index].ToString();
        }
    }
}
