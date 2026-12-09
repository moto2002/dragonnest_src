using System;
using UnityEngine;
using NewFramework.Core;

namespace NewFramework.AssetBundle
{
    /// <summary>
    /// Loader 状态机——对应反编译工程里的 eLoaderState。
    /// </summary>
    public enum AssetBundleLoaderState
    {
        None,       // 未开始
        Loading,    // 正在加载
        Loaded,     // 加载成功
        Failed,     // 加载失败
        Unloaded,   // 已卸载
    }

    /// <summary>
    /// AssetBundle 异步加载器抽象基类。
    /// 状态机驱动：Load() → Loading → Loaded / Failed → Unloaded。
    /// Unity 侧继承时把真正的 UnityWebRequest / AssetBundle.LoadFromFileAsync 塞进去；
    /// 这里提供一个最小骨架，子类实现 LoadBundle 即可。
    /// </summary>
    public abstract class AssetBundleLoader
    {
        // —— 公共状态 ——

        public AssetBundleLoaderState State { get; protected set; } = AssetBundleLoaderState.None;

        /// <summary>要加载的 bundle 名称。</summary>
        public string BundleName { get; protected set; }

        /// <summary>bundle 路径（由 AssetBundlePathResolver 提供）。</summary>
        public string BundlePath { get; protected set; }

        /// <summary>版本号。</summary>
        public int Version { get; protected set; }

        /// <summary>加载成功后持有的句柄（子类在 LoadBundle 里创建）。</summary>
        public AssetBundleHandle Handle { get; protected set; }

        /// <summary>true：bundle 文件为 XBundleCipher 加密包，需先解密/校验再加载。</summary>
        public bool Encrypted { get; set; }

        // —— 回调 ——

        /// <summary>加载完成回调（成功时触发）。参数是 this。</summary>
        public Action<AssetBundleLoader> OnComplete { get; set; }

        /// <summary>加载失败回调。参数是错误消息。</summary>
        public Action<AssetBundleLoader, string> OnError { get; set; }

        // ============================================================
        //  公共 API
        // ============================================================

        /// <summary>
        /// 启动异步加载。返回 this 便于链式设置回调。
        /// </summary>
        public AssetBundleLoader Load(string name, string path, int version)
        {
            BundleName = name;
            BundlePath = path;
            Version = version;
            State = AssetBundleLoaderState.Loading;
            LoadBundle();
            return this;
        }

        /// <summary>
        /// 同步加载（阻塞直到完成或失败）。
        /// 反编译工程里用 LoadImm = Load Immediately，内部走同一条路径，只是等结果回来才返回。
        /// </summary>
        public AssetBundleLoader LoadImm(string name, string path, int version)
        {
            BundleName = name;
            BundlePath = path;
            Version = version;
            State = AssetBundleLoaderState.Loading;
            LoadBundle();
            // 骨架里子类会在 LoadBundle 内部就触发 Complete（假实现），Unity 侧可能需要 WaitFor...
            return this;
        }

        /// <summary>
        /// 强制卸载当前 loader 持有的 bundle。
        /// </summary>
        public void Unload()
        {
            if (Handle != null && State == AssetBundleLoaderState.Loaded)
            {
                Handle.Unload(false);
                Handle = null;
            }
            State = AssetBundleLoaderState.Unloaded;
        }

        // ============================================================
        //  子类实现
        // ============================================================

        /// <summary>
        /// 真正的平台相关加载逻辑。
        /// 子类应该在这里创建 AssetBundleHandle 并调用 Complete() 或 Fail()。
        /// 骨架实现里子类可以直接同步调用 Complete()（模拟同步加载完成）。
        /// </summary>
        protected abstract void LoadBundle();

        /// <summary>子类加载完成时调用。传入创建好的 Handle。</summary>
        protected void Complete(AssetBundleHandle handle)
        {
            Handle = handle;
            if (Handle != null) Handle.IsLoaded = true;
            State = AssetBundleLoaderState.Loaded;
            try { OnComplete?.Invoke(this); }
            catch (Exception ex) { GameDebug.singleton.Error("[AssetBundleLoader] OnComplete exception: ", ex.Message); }
        }

        /// <summary>子类加载失败时调用。</summary>
        protected void Fail(string error)
        {
            State = AssetBundleLoaderState.Failed;
            try { OnError?.Invoke(this, error); }
            catch (Exception ex) { GameDebug.singleton.Error("[AssetBundleLoader] OnError exception: ", ex.Message); }
        }
    }

    // ============================================================
    //  四个平台的假实现（Console.WriteLine + 模拟 Complete）
    // Unity 侧替换子类即可，这里只保证能编译并跑通状态机。
    // ============================================================

    /// <summary>Editor 平台——开发期直接走 File.ReadAllBytes，Unity 里会换成 AssetBundle.LoadFromFile。</summary>
    public class EditorAssetBundleLoader : AssetBundleLoader
    {
        protected override void LoadBundle()
        {
            Debug.Log($"[EditorAssetBundleLoader] Loading {BundleName} from {BundlePath}");
            // 假实现：立刻完成，句柄为 null（Unity 侧覆盖）
            Complete(null);
        }
    }

    /// <summary>Android 平台——用 StreamingAssets / OBB 路径加载。</summary>
    public class AndroidAssetBundleLoader : AssetBundleLoader
    {
        protected override void LoadBundle()
        {
            Debug.Log($"[AndroidAssetBundleLoader] Loading {BundleName} from {BundlePath}");
            Complete(null);
        }
    }

    /// <summary>iOS 平台——用 Application.persistentDataPath + streamingAssetsPath。</summary>
    public class IOSAssetBundleLoader : AssetBundleLoader
    {
        protected override void LoadBundle()
        {
            Debug.Log($"[IOSAssetBundleLoader] Loading {BundleName} from {BundlePath}");
            Complete(null);
        }
    }

    /// <summary>Standalone（PC/Mac）平台。</summary>
    public class StandaloneAssetBundleLoader : AssetBundleLoader
    {
        protected override void LoadBundle()
        {
            Debug.Log($"[StandaloneAssetBundleLoader] Loading {BundleName} from {BundlePath}");
            Complete(null);
        }
    }
}
