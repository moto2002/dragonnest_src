using System;

namespace NewFramework.Version
{
    /// <summary>
    /// 启动模式。对应反编译工程 XUpdater.XLaunchMode（Live / PreProduct / Dev）。
    /// Dev 模式下任何版本检查失败直接跳过到 LaunchGame，方便本地调试。
    /// Test 模式保留给后续扩展（类似 PreProduct）。
    /// </summary>
    public enum LaunchMode
    {
        Live = 100,
        Test = 150,
        PreProduct = 150,  // 原版命名，和 Test 同值
        Dev = 200,
    }
}
