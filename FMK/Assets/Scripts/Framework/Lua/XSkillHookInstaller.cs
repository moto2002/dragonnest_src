using UnityEngine;
using NewFramework.Combat;

namespace NewFramework.Lua
{
    /// <summary>
    /// P6-3b asmdef 拆分配套：XSkillScriptHooks（NewFramework.Runtime 程序集）
    /// 不再直接引用 LuaScriptService，默认脚本调用器由本程序集在场景加载前注入。
    /// 依赖方向保持单向：NewFramework.Lua → XLua + NewFramework.Runtime，无环。
    /// </summary>
    internal static class XSkillHookInstaller
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            XSkillScriptHooks.DefaultInvoker =
                (hook, args) => LuaScriptService.singleton.InvokeHook(hook, args);
        }
    }
}
