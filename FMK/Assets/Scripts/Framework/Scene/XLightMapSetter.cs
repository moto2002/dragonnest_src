using UnityEngine;
using NewFramework.Core;

namespace NewFramework.Scene
{
    /// <summary>
    /// 场景内挂载的光照贴图组件（对齐原版 LightMapSetter）。
    /// 挂到场景根节点，填好 color/dir 贴图，场景激活时自动注册并应用；
    /// 也可以由 XSceneOperation 之类的业务组件显式调用 SetLightMap()。
    /// </summary>
    public sealed class XLightMapSetter : MonoBehaviour
    {
        [Tooltip("光照集名称；为空时使用场景名")]
        public string SetName;

        [Tooltip("光照贴图颜色（原版 LightMapFar）")]
        public Texture2D[] LightMapColor;

        [Tooltip("光照贴图方向（原版 LightMapNear）")]
        public Texture2D[] LightMapDir;

        [Tooltip("场景激活时自动注册到 XLightMapService")]
        public bool RegisterOnAwake = true;

        [Tooltip("场景激活时自动应用到 LightmapSettings")]
        public bool ApplyOnAwake = true;

        public string ResolvedSetName =>
            string.IsNullOrEmpty(SetName) ? gameObject.scene.name : SetName;

        private void Awake()
        {
            if (RegisterOnAwake) RegisterSelf();
            if (ApplyOnAwake) SetLightMap();
        }

        public bool RegisterSelf()
        {
            string name = ResolvedSetName;
            if (string.IsNullOrEmpty(name)) return false;
            return XLightMapService.Instance.Register(name, LightMapColor, LightMapDir);
        }

        /// <summary>原版 SetLightMap：把本组件的光照贴图写入全局 LightmapSettings。</summary>
        public bool SetLightMap()
        {
            string name = ResolvedSetName;
            if (string.IsNullOrEmpty(name))
            {
                XDebug.singleton.AddWarningLog("[XLightMapSetter] 场景名为空，无法应用光照贴图");
                return false;
            }

            if (RegisterOnAwake) RegisterSelf();
            return XLightMapService.Instance.SetLightMap(name);
        }
    }
}
