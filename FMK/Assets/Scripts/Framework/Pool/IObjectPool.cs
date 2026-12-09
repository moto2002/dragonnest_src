using System;

namespace NewFramework.Pool
{
    /// <summary>
    /// 对象池通用接口。只暴露统计属性，不暴露具体存取行为——
    /// 因为不同类型的池（泛型 ObjectPool 与 ListPool 等静态包装）
    /// 的存取签名差异很大，用具体类型各自处理更清晰。
    /// </summary>
    public interface IObjectPool
    {
        /// <summary>池中总对象数（活跃 + 闲置）。</summary>
        int TotalCount { get; }

        /// <summary>当前被借出、处于活跃状态的对象数。</summary>
        int ActiveCount { get; }

        /// <summary>池中等待被借用的闲置对象数。</summary>
        int InactiveCount { get; }
    }
}
