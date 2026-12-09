using System;
using UnityEngine;

namespace GameUI
{
    /// <summary>
    /// 业务组合根（P6-1）：游戏期业务装配收拢在此，框架侧 Bootstrap（场景根）只触发，
    /// 不再直接编排业务启动顺序。后续业务级注入（XBattleSession 输入、表现后端等）
    /// 的装配点统一收敛到本类，保证「框架可脱离业务启动」。
    ///
    /// P6-3 反向依赖修复：Bootstrap 的业务触发点改为静态钩子
    /// （OnRegisterLuaBridge/OnAttachUpdaterUI/OnDetachUpdaterUI/OnGameStartRequested），
    /// 本类经 <see cref="RuntimeInitializeOnLoadMethod"/> 在场景加载前订阅——
    /// Bootstrap 不再引用 GameUI 程序集，依赖方向固化为业务 → 框架。
    /// </summary>
    public static class GameUICompositionRoot
    {
        /// <summary>是否已启动（防重复装配）。</summary>
        public static bool Started { get; private set; }

        /// <summary>钩子是否已订阅（防重复）。</summary>
        public static bool HooksSubscribed { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void AutoSubscribe()
        {
            SubscribeHooks();
        }

        /// <summary>订阅 Bootstrap 业务流钩子（幂等；Lua 业务绑定同时注入）。</summary>
        public static void SubscribeHooks()
        {
            if (HooksSubscribed) return;
            HooksSubscribed = true;

            LuaBusinessBinding.Apply();

            Bootstrap.OnRegisterLuaBridge += lua => LuaGameBridge.Register(lua);
            Bootstrap.OnAttachUpdaterUI += updater => HotUpdateUIFlow.singleton.Attach(updater);
            Bootstrap.OnDetachUpdaterUI += () => HotUpdateUIFlow.singleton.Detach();
            Bootstrap.OnGameStartRequested += StartGame;
        }

        /// <summary>
        /// 热更完成进入游戏期：装配业务 UI 流程（登录 → 主界面 → 背包/副本）。
        /// 由 Bootstrap.OnStartGame 触发（原 Bootstrap 内联逻辑上移）。
        /// </summary>
        public static void StartGame()
        {
            if (Started) return;
            Started = true;
            GameUIFlow.singleton.Start();
        }

        /// <summary>重置标记（编辑态测试/回归热启动用）。</summary>
        public static void Reset()
        {
            Started = false;
        }
    }
}
