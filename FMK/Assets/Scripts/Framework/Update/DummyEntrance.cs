using System;
using NewFramework.Analytics;
using NewFramework.Core;
using NewFramework.Graphics;

namespace NewFramework.Update
{
    /// <summary>
    /// IEntrance 的空实现，所有方法只打日志。
    /// 用于更新期占位 / 单元测试 / 开发调试。
    /// </summary>
    public sealed class DummyEntrance : XInterfaceBase, IEntrance
    {
        private bool _awaked;

        public bool Awaked => _awaked;

        public void Awake()
        {
            _awaked = true;
            GameDebug.singleton.Log("[DummyEntrance] Awake");
        }

        public void Start()
        {
            GameDebug.singleton.Log("[DummyEntrance] Start");
        }

        public void NetUpdate()
        {
            // 空
        }

        public void PreUpdate()
        {
            // 空
        }

        public void Update()
        {
            // 空
        }

        public void PostUpdate()
        {
            // 空
        }

        public void FadeUpdate()
        {
            // 空
        }

        public void Quit()
        {
            GameDebug.singleton.Log("[DummyEntrance] Quit");
            XAnalyticsService.Instance.Log(XAnalyticsEvent.Exit, "reason", "quit");
            _awaked = false;
        }

        public void Authorization(string token)
        {
            GameDebug.singleton.Log("[DummyEntrance] Authorization: ", token ?? "null");
        }

        public void AuthorizationSignOut(string msg)
        {
            GameDebug.singleton.Log("[DummyEntrance] AuthorizationSignOut: ", msg ?? "null");
        }

        public void SetQualityLevel(int level)
        {
            GameDebug.singleton.Log("[DummyEntrance] SetQualityLevel: ", level.ToString());
            XQualityService.Instance.SetQualityLevel(level);
        }

        public void MonoObjectRegister(string key, object behavior)
        {
            GameDebug.singleton.Log("[DummyEntrance] MonoObjectRegister: ", key ?? "null");
        }
    }
}
