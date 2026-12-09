using System;
using System.Collections.Generic;

namespace NewFramework.Resource
{
    /// <summary>
    /// 资源模块抽象（P5-1 实例化）：框架资源加载的统一入口，去除 static 全局的路径起点。
    /// 语义：模块层引用计数合并——同一 key 多次 Acquire 只向底层 Adapter 加载一次，
    /// Release 归零才真正释放；调用方无需手工平衡底层计数（原 XResourceLoaderMgr.GetData
    /// 是「每次 RefCount++ / Release 减」的调用方自平衡语义，由本模块收口）。
    /// bundle/OriginalRes/native 三类后端由 <see cref="IResourceAdapter"/> 注入，测试可换假 Adapter。
    /// </summary>
    public interface IResourceModule
    {
        /// <summary>获取资源（计数 +1）；所有 Adapter 均未命中时返回 null（不缓存、不计数）。</summary>
        object Acquire(string key, Type type);

        /// <summary>释放一次持有（计数 -1，归零才向 Adapter 卸载；未持有/超额调用安全 no-op）。</summary>
        void Release(string key);

        /// <summary>当前持有计数（未持有 = 0）。</summary>
        int RefCountOf(string key);

        /// <summary>是否已有缓存（含计数中条目）。</summary>
        bool IsCached(string key);

        /// <summary>已缓存 key 列表（调试/测试用）。</summary>
        IReadOnlyCollection<string> CachedKeys { get; }

        /// <summary>释放全部缓存（场景切换/测试清理用）。</summary>
        void Clear();
    }

    /// <summary>
    /// 底层资源适配器（P5-1）：bundle / OriginalRes / native 各自实现一个；
    /// 按 <see cref="Handles"/> 路由谓词顺序匹配，首个命中者负责 Load/Unload。
    /// </summary>
    public interface IResourceAdapter
    {
        /// <summary>适配器名（调试/日志用）。</summary>
        string Name { get; }

        /// <summary>是否处理该 key/type（null 判定前的路由谓词）。</summary>
        bool Handles(string key, Type type);

        /// <summary>加载；未命中返回 null（交给下一个 Adapter / 模块返回 null）。</summary>
        object Load(string key, Type type);

        /// <summary>卸载（仅当模块层计数归零时调用一次）。</summary>
        void Unload(string key, object asset);
    }
}
