using System;
using UnityEngine;
using NewFramework.Update;

namespace XMainClient
{
    /// <summary>
    /// 测试入口程序集（模拟原版 XMainClient.XGameEntrance）。
    /// 由 tools/TestEntrance/TestEntrance.csproj 编译为 TestEntrance.dll，
    /// 放入 FMK/Assets/StreamingAssets/TestScripts/ 后由 XUpdater 在 LaunchGame 阶段热加载。
    ///
    /// 注意：该类不在 Unity 的 Assets 内，不会被 Assembly-CSharp 编译；
    /// 它引用 NewFramework.Runtime 里的 NewFramework.Update.IEntrance（框架已拆 asmdef，
    /// IEntrance 不在 Assembly-CSharp），运行时通过 Assembly.Load(byte[]) 接入。
    /// </summary>
    public static class XGameEntrance
    {
        /// <summary>原版入口钩子：XShell.MakeEntrance 反射调用。</summary>
        public static void Fire()
        {
            Debug.Log("[TestEntrance] XGameEntrance.Fire 被调用（脚本程序集热加载成功）");
        }
    }

    /// <summary>最小 IEntrance 实现，用于验证入口接管链路。</summary>
    public sealed class TestEntrance : IEntrance
    {
        public bool Deprecated { get; set; }
        public bool Awaked { get; private set; }

        public void OnAttach() { }
        public void OnDetach() { }

        public void Awake()
        {
            Awaked = true;
            Debug.Log("[TestEntrance] Awake（入口程序集已接管）");
        }

        public void Start()
        {
            Debug.Log("[TestEntrance] Start（入口程序集运行中）");
        }

        public void NetUpdate() { }
        public void PreUpdate() { }
        public void Update() { }
        public void PostUpdate() { }
        public void FadeUpdate() { }

        public void Quit()
        {
            Debug.Log("[TestEntrance] Quit");
        }

        public void Authorization(string token)
        {
            Debug.Log("[TestEntrance] Authorization token=" + (token ?? string.Empty));
        }

        public void AuthorizationSignOut(string msg)
        {
            Debug.Log("[TestEntrance] AuthorizationSignOut " + (msg ?? string.Empty));
        }

        public void SetQualityLevel(int level)
        {
            Debug.Log("[TestEntrance] SetQualityLevel " + level);
        }

        public void MonoObjectRegister(string key, object behavior)
        {
        }
    }
}
