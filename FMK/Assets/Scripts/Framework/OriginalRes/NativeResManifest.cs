using UnityEngine;

namespace NewFramework.OriginalRes
{
    /// <summary>
    /// P10-5 进包资源清单：把 Assets/Generated/OriginalRes 下的原生 prefab / AnimatorController
    /// 以直接引用的方式登记到一个位于 Resources 的资产里。
    ///
    /// 打包时 Resources 内资产的依赖会被一并打进包；运行时 NativeResProvider 通过
    /// Resources.Load&lt;NativeResManifest&gt;("NativeResManifest") 取到引用后即可实例化，
    /// 不再依赖 AssetDatabase（编辑器仍走 AssetDatabase，两者结果一致）。
    /// </summary>
    public sealed class NativeResManifest : ScriptableObject
    {
        [System.Serializable]
        public class ModelEntry
        {
            public string Key;
            public GameObject Prefab;
            public RuntimeAnimatorController Controller;
        }

        [System.Serializable]
        public class FxEntry
        {
            public string Key;
            public GameObject Prefab;
        }

        public ModelEntry[] Models;
        public FxEntry[] Fx;
    }
}
