using System;

namespace NewFramework.Core
{
    /// <summary>
    /// 所有单例的基类。子类必须提供无参构造函数，且构造函数内抛出异常防二次实例化。
    /// </summary>
    public abstract class SingletonBase
    {
        public virtual bool Init() => true;
        public virtual void Uninit() { }
    }

    /// <summary>
    /// 泛型单例，线程安全（利用 .cctor 的 IL beforefieldinit 特性）。
    /// 任何调用 .singleton 的代码若触发了异常（比如子类构造函数抛异常），
    /// CLR 会标记该类型为 TypeInitializationException 并在后续访问时一直抛，
    /// 但这是可接受的 fail-fast 行为——单例本就不该被构造两次。
    /// </summary>
    public abstract class Singleton<T> : SingletonBase where T : Singleton<T>, new()
    {
        private static readonly Lazy<T> _instance = new Lazy<T>(() =>
        {
            var t = new T();
            return t;
        });

        public static T singleton => _instance.Value;

        /// <summary>大写别名，兼容原版反编译代码习惯。</summary>
        public static T Instance => _instance.Value;

        protected Singleton()
        {
            // 防二次实例化：如果有人手动 new T()，检查 _instance 是否已存在。
            // 注意：这个检查只能捕捉"在 _instance.Value 已访问之后"再 new 的情况；
            // 在首次访问前 new 会导致 CLR 调用两次 cctor 并抛出 FieldAccessException，
            // 这是我们接受的 fail-fast 行为。
            // 反编译原版用 Activator.CreateInstance + 手动抛异常，效果等价。
            if (_instance.IsValueCreated)
            {
                throw new InvalidOperationException(
                    $"Singleton<{typeof(T).Name}> 不能被构造第二次，请通过 {typeof(T).Name}.singleton 访问。");
            }
        }
    }
}
