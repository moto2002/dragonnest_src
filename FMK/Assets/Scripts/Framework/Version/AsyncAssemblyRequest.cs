using System.Reflection;

namespace NewFramework.Version
{
    /// <summary>
    /// 热更脚本/程序集加载结果。原版 XUpdater.AsyncAssemblyRequest → LaunchGame()。
    /// 把 bundle 里的 XMainClient.dll / script.bytes 加载进 AppDomain。
    /// Main 字段被 XShell.MakeEntrance 消费。
    /// </summary>
    public class AsyncAssemblyRequest : AsyncRequestBase
    {
        public Assembly Main { get; set; }
    }
}
