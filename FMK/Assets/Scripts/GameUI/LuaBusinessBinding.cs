using System;
using NewFramework.Lua;
using UnityEngine;

namespace GameUI
{
    /// <summary>
    /// 业务侧 Lua 绑定（P6-2 反向依赖修复）：原 LuaTypeRegistry 中的 GameUI 条目迁移至此，
    /// 经 <see cref="RuntimeInitializeOnLoadMethod"/> 在场景加载前自注册进
    /// <see cref="LuaTypeRegistry"/>（Extra 通道）——框架不再引用业务程序集，
    /// 业务 → 框架单向依赖。
    /// </summary>
    public static class LuaBusinessBinding
    {
        /// <summary>是否已注入（防重复）。</summary>
        public static bool Applied { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void AutoApply()
        {
            Apply();
        }

        /// <summary>把业务导出条目/支持类型注入框架注册表（幂等）。</summary>
        public static void Apply()
        {
            if (Applied) return;
            Applied = true;

            // 单例服务走实例导出（Lua 冒号调用）
            LuaTypeRegistry.AddExtra(new LuaTypeEntry("TaskService", typeof(TaskService),
                () => TaskService.singleton));

            // 支持类型：窗口派生类（UIMgr:Open 返回值可转 userdata）
            LuaTypeRegistry.AddExtraTypes(
                typeof(BagWindow),
                typeof(LoginWindow),
                typeof(MainWindow),
                typeof(ShopWindow),
                typeof(TaskWindow),
                typeof(DungeonWindow),
                typeof(LoadingWindow));
        }
    }
}
