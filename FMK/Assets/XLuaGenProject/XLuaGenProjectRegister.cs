#if USE_UNI_LUA
using LuaAPI = UniLua.Lua;
using RealStatePtr = UniLua.ILuaState;
using LuaCSFunction = UniLua.CSharpFunctionDelegate;
#else
using LuaAPI = XLua.LuaDLL.Lua;
using RealStatePtr = System.IntPtr;
using LuaCSFunction = XLua.LuaDLL.lua_CSFunction;
#endif

using System;
using System.Collections.Generic;
using System.Reflection;

namespace XLua.CSObjectWrap
{
    /// <summary>
    /// P6-3b asmdef 拆分：XLua 生成代码注册器（原 Gen/XLuaGenAutoRegister.cs 的注册段）。
    ///
    /// 因其注册 GameUI_*Wrap（引用 GameUI 程序集类型），从 XLua 程序集移入
    /// Assembly-CSharp，避免 XLua → GameUI → NewFramework.Lua → XLua 循环依赖。
    /// 访问 XLua internal 成员依赖 XLua/Src/AssemblyInfo.cs 的 InternalsVisibleTo。
    /// NewFramework/UIMgr/XDebug 等框架 wrap 仍留在 XLua 程序集，由本类统一注册。
    /// </summary>
    public class XLua_Gen_Initer_Register__
	{


        static void wrapInit0(LuaEnv luaenv, ObjectTranslator translator)
        {

            translator.DelayWrapLoader(typeof(NewFramework.UI.UIMgr), NewFrameworkUIUIMgrWrap.__Register);


            translator.DelayWrapLoader(typeof(NewFramework.Scene.XSceneMgr), NewFrameworkSceneXSceneMgrWrap.__Register);


            translator.DelayWrapLoader(typeof(GameUI.TaskService), GameUITaskServiceWrap.__Register);


            translator.DelayWrapLoader(typeof(NewFramework.Core.XDebug), NewFrameworkCoreXDebugWrap.__Register);


            translator.DelayWrapLoader(typeof(NewFramework.UI.UIWindow), NewFrameworkUIUIWindowWrap.__Register);


            translator.DelayWrapLoader(typeof(NewFramework.UI.SimpleUIWindow), NewFrameworkUISimpleUIWindowWrap.__Register);


            translator.DelayWrapLoader(typeof(GameUI.BagWindow), GameUIBagWindowWrap.__Register);


            translator.DelayWrapLoader(typeof(GameUI.LoginWindow), GameUILoginWindowWrap.__Register);


            translator.DelayWrapLoader(typeof(GameUI.MainWindow), GameUIMainWindowWrap.__Register);


            translator.DelayWrapLoader(typeof(GameUI.ShopWindow), GameUIShopWindowWrap.__Register);


            translator.DelayWrapLoader(typeof(GameUI.TaskWindow), GameUITaskWindowWrap.__Register);


            translator.DelayWrapLoader(typeof(GameUI.DungeonWindow), GameUIDungeonWindowWrap.__Register);


            translator.DelayWrapLoader(typeof(GameUI.LoadingWindow), GameUILoadingWindowWrap.__Register);


            translator.DelayWrapLoader(typeof(NewFramework.UI.UILayer), NewFrameworkUIUILayerWrap.__Register);


            translator.DelayWrapLoader(typeof(UnityEngine.Vector3), UnityEngineVector3Wrap.__Register);



        }

        static void Init(LuaEnv luaenv, ObjectTranslator translator)
        {
            wrapInit0(luaenv, translator);
        }

	    static XLua_Gen_Initer_Register__()
		{
		    XLua.LuaEnv.AddIniter(Init);
		}
	}

    /// <summary>
    /// 注册触发器：原机制为 XLua 程序集内 ObjectTranslator 的 partial 静态哑字段
    /// （new XLua_Gen_Initer_Register__()）触发静态构造完成 AddIniter；
    /// 本类移入 Assembly-CSharp 后改用 RuntimeInitializeOnLoadMethod 强制类构造，
    /// 时机（BeforeSceneLoad）早于 Bootstrap.Awake 创建 LuaEnv，语义等价。
    /// </summary>
    internal static class XLuaGenRegisterTrigger
    {
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Trigger()
        {
            System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(
                typeof(XLua_Gen_Initer_Register__).TypeHandle);
        }
    }
}
