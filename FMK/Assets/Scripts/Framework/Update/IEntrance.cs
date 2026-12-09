using NewFramework.Core;

namespace NewFramework.Update
{
    /// <summary>
    /// 游戏主入口接口，管理 Awake → Start → Update → Quit 全生命周期，
    /// 以及登录授权、画质等级调整、Mono 对象注册等辅助能力。
    /// 对应原工程 XUtliPoolLib.IEntrance。
    /// 注意：原工程 MonoObjectRegister 接收 UnityEngine.MonoBehaviour，
    /// 为保持独立可编译这里改为 object，运行时再做类型转换。
    /// </summary>
    public interface IEntrance : IXInterface
    {
        bool Awaked { get; }

        void Awake();
        void Start();

        void NetUpdate();
        void PreUpdate();
        void Update();
        void PostUpdate();
        void FadeUpdate();

        void Quit();

        void Authorization(string token);
        void AuthorizationSignOut(string msg);

        void SetQualityLevel(int level);

        void MonoObjectRegister(string key, object behavior);
    }
}
