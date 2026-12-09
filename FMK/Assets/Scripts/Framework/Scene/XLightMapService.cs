using System;
using System.Collections.Generic;
using UnityEngine;
using NewFramework.Core;

namespace NewFramework.Scene
{
    /// <summary>
    /// 场景光照贴图切换（原版 LightMapSetter / IXSceneOperation.SetLightMap 的框架化实现）。
    ///
    /// 用法：
    ///   1. 关卡配置里 Register("Dungeon", colorMaps, dirMaps)；
    ///   2. 场景 → 光照集映射 MapScene("Dungeon", "Dungeon")；
    ///   3. XSceneMgr 激活场景后自动 ApplyForScene(sceneName)，也可手动 SetLightMap(name)。
    ///
    /// 现代 Unity 的 LightmapData 用 lightmapColor + lightmapDir（对应原版 Far/Near），
    /// 两者数量可以不同，按索引各自填充，缺失一侧留空。
    /// </summary>
    public sealed class XLightMapService : Singleton<XLightMapService>
    {
        public sealed class LightMapSet
        {
            public readonly string Name;
            public readonly Texture2D[] ColorMaps;
            public readonly Texture2D[] DirMaps;

            public LightMapSet(string name, Texture2D[] colorMaps, Texture2D[] dirMaps)
            {
                Name = name;
                ColorMaps = colorMaps ?? new Texture2D[0];
                DirMaps = dirMaps ?? new Texture2D[0];
            }

            public int Count => Mathf.Max(ColorMaps.Length, DirMaps.Length);
        }

        private readonly Dictionary<string, LightMapSet> _sets =
            new Dictionary<string, LightMapSet>(StringComparer.OrdinalIgnoreCase);

        private readonly Dictionary<string, string> _sceneToSet =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>当前已应用的光照集名（未应用为 null）。</summary>
        public string CurrentSet { get; private set; }

        /// <summary>注册一套光照贴图。至少需要一张 color 或 dir。</summary>
        public bool Register(string name, Texture2D[] colorMaps, Texture2D[] dirMaps)
        {
            if (string.IsNullOrEmpty(name)) return false;

            var set = new LightMapSet(name, colorMaps, dirMaps);
            if (set.Count == 0)
            {
                XDebug.singleton.AddWarningLog("[XLightMap] 注册失败（空集合）: ", name);
                return false;
            }

            _sets[name] = set;
            XDebug.singleton.AddLog("[XLightMap] 注册: ", name,
                                    " color=", set.ColorMaps.Length.ToString(),
                                    " dir=", set.DirMaps.Length.ToString());
            return true;
        }

        public bool Unregister(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return _sets.Remove(name);
        }

        /// <summary>场景名 → 光照集名。sceneName 为空表示默认映射。</summary>
        public void MapScene(string sceneName, string setName)
        {
            if (string.IsNullOrEmpty(sceneName) || string.IsNullOrEmpty(setName)) return;
            _sceneToSet[sceneName] = setName;
        }

        public string GetSetForScene(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return null;
            return _sceneToSet.TryGetValue(sceneName, out string setName) ? setName : null;
        }

        /// <summary>应用指定光照集（原版 SetLightMap）。</summary>
        public bool SetLightMap(string setName)
        {
            if (string.IsNullOrEmpty(setName)) return false;
            if (!_sets.TryGetValue(setName, out LightMapSet set))
            {
                XDebug.singleton.AddWarningLog("[XLightMap] 光照集不存在: ", setName);
                return false;
            }

            LightmapSettings.lightmaps = BuildLightmapData(set);
            CurrentSet = setName;
            XDebug.singleton.AddLog("[XLightMap] 已应用: ", setName,
                                    " maps=", set.Count.ToString(),
                                    " color=", set.ColorMaps.Length.ToString(),
                                    " dir=", set.DirMaps.Length.ToString());
            return true;
        }

        /// <summary>切场景后按映射自动应用；无映射时静默跳过（返回 false）。</summary>
        public bool ApplyForScene(string sceneName)
        {
            string setName = GetSetForScene(sceneName);
            if (string.IsNullOrEmpty(setName)) return false;
            return SetLightMap(setName);
        }

        /// <summary>把 LightMapSet 转为 Unity 的 LightmapData 数组。</summary>
        public static LightmapData[] BuildLightmapData(LightMapSet set)
        {
            if (set == null || set.Count == 0) return new LightmapData[0];

            var data = new LightmapData[set.Count];
            for (int i = 0; i < data.Length; i++)
            {
                data[i] = new LightmapData
                {
                    lightmapColor = i < set.ColorMaps.Length ? set.ColorMaps[i] : null,
                    lightmapDir = i < set.DirMaps.Length ? set.DirMaps[i] : null,
                };
            }
            return data;
        }

        public void Clear()
        {
            _sets.Clear();
            _sceneToSet.Clear();
            CurrentSet = null;
        }
    }
}
