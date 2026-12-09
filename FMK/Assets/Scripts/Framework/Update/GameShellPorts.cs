using System;
using NewFramework.AssetBundle;
using NewFramework.Core;
using NewFramework.Net;
using NewFramework.Scene;

namespace NewFramework.Update
{
    /// <summary>
    /// GameShell 主循环端口组（P6-1）：Tick/Net/Scene/Resource/Save 五条管线抽成接口，
    /// GameShell 只消费端口；生产 Adapter 桥既有单例（行为等价），组合根（业务侧 GameUI）
    /// 负责显式装配。测试可注入假端口验证主循环时序。
    /// </summary>
    public sealed class GameShellPorts
    {
        /// <summary>集中 Tick 端口（order/interval 调度；默认 TickManager）。</summary>
        public ITickPort Tick;

        /// <summary>网络推进端口（心跳/超时/收包分发；默认 NetManager）。</summary>
        public INetPort Net;

        /// <summary>场景加载推进端口（默认 XSceneMgr）。</summary>
        public IScenePort Scene;

        /// <summary>资源预加载/后置推进端口（默认 XResourceLoaderMgr）。</summary>
        public IResourcePort Resource;

        /// <summary>存档端口（用户设置等退出/切页保存；默认 XUserSettings.Save）。</summary>
        public ISavePort Save;

        /// <summary>生产装配：五端口全部桥既有单例（缺省构造用）。</summary>
        public static GameShellPorts CreateDefault()
        {
            return new GameShellPorts
            {
                Tick = new TickManagerPort(),
                Net = new NetManagerPort(),
                Scene = new SceneMgrPort(),
                Resource = new ResourceLoaderPort(),
                Save = new UserSettingsSavePort(),
            };
        }

        /// <summary>逐端口补缺（组合根只覆写关心的端口时用）。</summary>
        public void FillMissing()
        {
            var d = CreateDefault();
            if (Tick == null) Tick = d.Tick;
            if (Net == null) Net = d.Net;
            if (Scene == null) Scene = d.Scene;
            if (Resource == null) Resource = d.Resource;
            if (Save == null) Save = d.Save;
        }
    }

    /// <summary>集中 Tick 端口。</summary>
    public interface ITickPort { void Tick(float deltaTime); }

    /// <summary>网络推进端口。</summary>
    public interface INetPort { void Update(float deltaTime); }

    /// <summary>场景推进端口。</summary>
    public interface IScenePort { void Update(float deltaTime); }

    /// <summary>资源预加载/后置推进端口。</summary>
    public interface IResourcePort
    {
        void PreloadUpdate();
        void PostUpdate(float deltaTime);
    }

    /// <summary>存档端口。</summary>
    public interface ISavePort { void Save(); }

    // ============================================================
    //  生产 Adapter：桥既有单例（P6-1，行为等价）
    // ============================================================

    /// <summary>集中 Tick 生产 Adapter（TickManager.singleton）。</summary>
    public sealed class TickManagerPort : ITickPort
    {
        public void Tick(float deltaTime) { TickManager.singleton.Tick(deltaTime); }
    }

    /// <summary>网络推进生产 Adapter（NetManager.singleton）。</summary>
    public sealed class NetManagerPort : INetPort
    {
        public void Update(float deltaTime) { NetManager.singleton.Update(deltaTime); }
    }

    /// <summary>场景推进生产 Adapter（XSceneMgr.singleton）。</summary>
    public sealed class SceneMgrPort : IScenePort
    {
        public void Update(float deltaTime) { XSceneMgr.singleton.Update(deltaTime); }
    }

    /// <summary>资源管线生产 Adapter（XResourceLoaderMgr 预加载队列 + 异步/延迟推进）。</summary>
    public sealed class ResourceLoaderPort : IResourcePort
    {
        public void PreloadUpdate() { XResourceLoaderMgr.PreloadUpdate(); }
        public void PostUpdate(float deltaTime) { XResourceLoaderMgr.PostUpdate(deltaTime); }
    }

    /// <summary>存档生产 Adapter（XUserSettings.Save：限帧/音量等用户设置落盘）。</summary>
    public sealed class UserSettingsSavePort : ISavePort
    {
        public void Save()
        {
            if (!XUserSettings.Save())
            {
                GameDebug.singleton.Error("[GameShellPorts] 用户设置保存失败");
            }
        }
    }
}
