using System;
using System.Collections.Generic;

namespace NewFramework.Core
{
    /// <summary>
    /// 统一服务注册表（P6-2）：框架内服务定位的唯一入口（接口 → 实现）。
    /// 替代散落的双注册设施（Legacy XInterfaceMgr 的 hash 注册、AIMgrUtil 的独立静态字段——
    /// 后者已改为委托本注册表，调用方零改动）。组合根（Bootstrap/GameUICompositionRoot）负责注册。
    /// </summary>
    public sealed class ServiceRegistry
    {
        private readonly Dictionary<Type, object> _services = new Dictionary<Type, object>();

        /// <summary>进程默认注册表（过渡期：组合根接管前，ad-hoc 门面委托于此）。</summary>
        public static ServiceRegistry Default { get; } = new ServiceRegistry();

        /// <summary>注册/覆盖服务实现（同一接口后注册覆盖先注册）。</summary>
        public void Register<TInterface>(TInterface impl) where TInterface : class
        {
            if (impl == null) throw new ArgumentNullException("impl");
            _services[typeof(TInterface)] = impl;
        }

        /// <summary>按接口取服务（未注册返回 null）。</summary>
        public TInterface Get<TInterface>() where TInterface : class
        {
            object impl;
            return _services.TryGetValue(typeof(TInterface), out impl) ? impl as TInterface : null;
        }

        /// <summary>按接口取服务；Deprecated 实现视为未注册（与 AIMgrUtil 原语义一致）。</summary>
        public TInterface GetAlive<TInterface>() where TInterface : class
        {
            var impl = Get<TInterface>();
            return impl != null && !impl.GetType().Name.Contains("Deprecated") ? impl : null;
        }

        /// <summary>注销服务。</summary>
        public bool Unregister<TInterface>() where TInterface : class
        {
            return _services.Remove(typeof(TInterface));
        }

        /// <summary>是否已注册（含 Deprecated）。</summary>
        public bool IsRegistered<TInterface>() where TInterface : class
        {
            return _services.ContainsKey(typeof(TInterface));
        }

        /// <summary>清空（测试用）。</summary>
        public void Clear()
        {
            _services.Clear();
        }
    }
}
