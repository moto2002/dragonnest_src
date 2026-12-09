using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace NewFramework.Core
{
    /// <summary>
    /// 服务定位器：按 uint hash（由 HashUtil.Hash("接口类名") 生成）注册 IXInterface 实现。
    ///
    /// 设计：
    ///   1. 替换接口时不销毁旧对象，只标记 Deprecated=true，让持有旧缓存的调用方下次 Get 时刷新。
    ///   2. 查找失败返回 null（由调用方判空），与原工程 XInterfaceMgr 一致。
    ///   3. Debug.Assert 保证同一个 key 不会被重复注册同名接口（Hash 碰撞检测的最后防线）。
    ///
    /// 生命周期钩子：
    ///   Register / Unregister 会调用 IXInterface.OnAttach / OnDetach（新代码推荐用）。
    ///   原版 XInterfaceMgr.AttachInterface / DetachInterface 不触发钩子（原版接口没有 OnAttach/OnDetach）。
    ///   见 Register(..., skipLifecycle:true) 重载。
    /// </summary>
    public sealed class InterfaceRegistry : Singleton<InterfaceRegistry>
    {
        private readonly Dictionary<uint, IXInterface> _registry = new Dictionary<uint, IXInterface>();
        // 记录 hash → 原始接口类名，Debug 时定位
        private readonly Dictionary<uint, string> _names = new Dictionary<uint, string>();

        public override bool Init()
        {
            _registry.Clear();
            _names.Clear();
            return true;
        }

        public override void Uninit()
        {
            foreach (var kv in _registry)
            {
                try { kv.Value.OnDetach(); } catch { /* detach 阶段不允许再抛 */ }
            }
            _registry.Clear();
            _names.Clear();
        }

        // ============================================================
        //  Register 家族
        // ============================================================

        /// <summary>
        /// 注册接口实现。key 通常是 HashUtil.Hash("接口类名")。
        /// 已存在则替换旧实现并标记 Deprecated。
        /// skipLifecycle=true 时不调用 OnAttach/OnDetach（原版兼容路径）。
        /// </summary>
        public T Register<T>(uint key, T implementation, bool skipLifecycle = false) where T : class, IXInterface
        {
            if (_registry.TryGetValue(key, out var existing))
            {
                Debug.Assert(
                    existing.GetType() != implementation.GetType(),
                    $"InterfaceRegistry 警告：key=0x{key:X} 重复注册了同类型 {existing.GetType().Name}，可能是 Hash 碰撞。");
                existing.Deprecated = true;
                if (!skipLifecycle) try { existing.OnDetach(); } catch { }
            }

            implementation.Deprecated = false;
            _registry[key] = implementation;
            _names[key] = typeof(T).Name;

            if (!skipLifecycle) try { implementation.OnAttach(); } catch { }
            return implementation;
        }

        /// <summary>便捷重载：从接口类名自动 Hash。</summary>
        public T Register<T>(T implementation, bool skipLifecycle = false) where T : class, IXInterface
        {
            return Register(HashUtil.Hash(typeof(T).Name), implementation, skipLifecycle);
        }

        // ============================================================
        //  Get 家族
        // ============================================================

        /// <summary>
        /// 获取接口。若已 Deprecated 或不存在，返回 null；调用方需要判空并决定是否重新从 Registry 取。
        /// 这是原工程"让旧缓存自然失效"的关键设计。
        /// </summary>
        public T Get<T>(uint key) where T : class, IXInterface
        {
            if (_registry.TryGetValue(key, out var iface) && !iface.Deprecated)
            {
                var typed = iface as T;
                if (typed == null)
                {
                    Debug.Assert(false,
                        $"InterfaceRegistry.Get<{typeof(T).Name}>(key=0x{key:X}) 返回的类型是 {iface.GetType().Name}，可能是 Hash 碰撞或 key 错误。");
                }
                return typed;
            }
            return null;
        }

        public T Get<T>() where T : class, IXInterface => Get<T>(HashUtil.Hash(typeof(T).Name));

        // ============================================================
        //  Unregister
        // ============================================================

        public void Unregister(uint key, bool skipLifecycle = false)
        {
            if (_registry.TryGetValue(key, out var iface))
            {
                iface.Deprecated = true;
                if (!skipLifecycle) try { iface.OnDetach(); } catch { }
                _registry.Remove(key);
                _names.Remove(key);
            }
        }

        public void Unregister<T>(bool skipLifecycle = false) where T : class, IXInterface
            => Unregister(HashUtil.Hash(typeof(T).Name), skipLifecycle);

        public bool IsRegistered(uint key) => _registry.TryGetValue(key, out var i) && !i.Deprecated;
        public bool IsRegistered<T>() => IsRegistered(HashUtil.Hash(typeof(T).Name));

        // ============================================================
        //  原版 XInterfaceMgr 方法名兼容层（不触发 OnAttach/OnDetach）
        // ============================================================

        /// <summary>原版 XInterfaceMgr.AttachInterface。[Obsolete] 仅为对齐原版业务代码调用签名。</summary>
        [Obsolete("Use Register<T> instead. Kept for original-project compatibility.")]
        public T AttachInterface<T>(uint key, T value) where T : class, IXInterface
            => Register(key, value, skipLifecycle: true);

        /// <summary>原版 XInterfaceMgr.GetInterface。[Obsolete] 仅为对齐原版业务代码调用签名。</summary>
        [Obsolete("Use Get<T> instead. Kept for original-project compatibility.")]
        public T GetInterface<T>(uint key) where T : class, IXInterface
            => Get<T>(key);

        /// <summary>原版 XInterfaceMgr.DetachInterface。[Obsolete] 仅为对齐原版业务代码调用签名。</summary>
        [Obsolete("Use Unregister instead. Kept for original-project compatibility.")]
        public void DetachInterface(uint key)
            => Unregister(key, skipLifecycle: true);
    }
}
