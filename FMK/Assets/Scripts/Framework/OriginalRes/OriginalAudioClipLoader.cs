using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace NewFramework.OriginalRes
{
    /// <summary>
    /// 原版音效加载器（P9-4.16）。
    ///
    /// 离线导出：tools/extract_original_assets.py --sound 从 FMOD bank（monster.bank 嵌入 FSB5）
    /// 提取 Vorbis 样本重建为 Ogg 文件，落到 StreamingAssets/OriginalRes/sounds/&lt;name&gt;.ogg。
    ///
    /// 运行期：用 UnityWebRequestMultimedia(AudioType.OGGVORBIS) 从文件路径加载为 AudioClip
    /// （Unity 原生 Vorbis 解码，Windows/Android 均支持），加载成功后
    /// AudioService.RegisterClip 注册，业务照常走 PlayOneShot/PlayOneShot2D。
    ///
    /// 加载是异步协程（UnityWebRequest 无法主线程同步等待）；Preloader 组件
    /// 在 Awake 启动批量预载，业务调用时 clip 未就绪则本次跳过。
    /// </summary>
    public static class OriginalAudioClipLoader
    {
        public const string SoundFolder = "sounds";
        public const string KeyPrefix = "Original/";

        private static readonly Dictionary<string, AudioClip> _cache =
            new Dictionary<string, AudioClip>(System.StringComparer.OrdinalIgnoreCase);

        public static string SoundPath(string name)
        {
            return Path.Combine(OriginalResLoader.Root, SoundFolder, name + ".ogg");
        }

        public static bool SoundExists(string name)
        {
            return !string.IsNullOrEmpty(name) && File.Exists(SoundPath(name));
        }

        /// <summary>
        /// 前缀族匹配（P9-4.53）：技能音常带变体后缀（_cry1/_shejian/_end 等），
        /// XSkillData.audioClip 只有主名。返回字典序最小（最稳定）的命中名；无命中 null。
        /// </summary>
        public static string SoundPrefixMatch(string prefix)
        {
            if (string.IsNullOrEmpty(prefix)) return null;
            var index = LoadSoundIndex();
            if (index == null) return null;
            string best = null;
            foreach (var key in index.Keys)
            {
                if (!key.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase)) continue;
                if (best == null || string.CompareOrdinal(key, best) < 0) best = key;
            }
            return best;
        }

        /// <summary>
        /// 前缀族全部命中（P9-4.60）：变体轮换用，字典序升序（稳定）。
        /// 直接枚举 sounds 目录（与 SoundExists 同源；index.json 只含批量导出批次，
        /// 会漏 player.bank 等单独批次条目）。含主名本身（若存在）；无命中返回空表。
        /// </summary>
        public static List<string> SoundVariants(string prefix)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(prefix)) return result;
            string dir = Path.Combine(OriginalResLoader.Root, SoundFolder);
            if (!Directory.Exists(dir)) return result;
            try
            {
                foreach (var f in Directory.GetFiles(dir, prefix + "*.ogg"))
                {
                    string name = Path.GetFileNameWithoutExtension(f);
                    if (!string.IsNullOrEmpty(name)) result.Add(name);
                }
            }
            catch (System.Exception e)
            {
                Debug.LogError("[OriginalRes] 变体枚举失败 " + prefix + ": " + e.Message);
            }
            result.Sort(System.StringComparer.Ordinal);
            return result;
        }

        public static bool IsLoaded(string name)
        {
            return _cache.TryGetValue(name, out var c) && c != null;
        }

        /// <summary>取已缓存的 clip；未加载返回 null。</summary>
        public static AudioClip GetLoaded(string name)
        {
            return _cache.TryGetValue(name, out var c) ? c : null;
        }

        /// <summary>协程加载一个 .ogg 并注册到 AudioService（key = "Original/&lt;name&gt;"）。</summary>
        public static IEnumerator LoadOgg(string name)
        {
            if (string.IsNullOrEmpty(name)) yield break;
            if (IsLoaded(name)) yield break;

            string path = SoundPath(name);
            if (!File.Exists(path))
            {
                Debug.LogWarning("[OriginalRes] 音效缺失: " + path);
                _cache[name] = null;
                yield break;
            }

            string url = "file:///" + path.Replace('\\', '/').Replace(" ", "%20");
            using (var req = UnityWebRequestMultimedia.GetAudioClip(url, AudioType.OGGVORBIS))
            {
                yield return req.SendWebRequest();
#if UNITY_2020_1_OR_NEWER
                if (req.result != UnityWebRequest.Result.Success)
#else
                if (req.isNetworkError || req.isHttpError)
#endif
                {
                    Debug.LogError("[OriginalRes] 音效加载失败 " + name + ": " + req.error);
                    _cache[name] = null;
                    yield break;
                }
                var clip = DownloadHandlerAudioClip.GetContent(req);
                if (clip == null)
                {
                    Debug.LogError("[OriginalRes] 音效解码为空 " + name);
                    _cache[name] = null;
                    yield break;
                }
                _cache[name] = clip;
                string key = KeyPrefix + name;
                NewFramework.Audio.AudioService.singleton.RegisterClip(key, clip);
                Debug.Log("[OriginalRes] 音效就绪 " + key + " len=" + clip.length.ToString("0.00") + "s");
            }
        }

        /// <summary>批量预载协程。</summary>
        public static IEnumerator LoadAll(IList<string> names)
        {
            if (names == null) yield break;
            foreach (var n in names)
            {
                yield return LoadOgg(n);
            }
        }

        // ===== 全量音效索引（P9-4.36）：sounds/index.json（批量导出清单） =====

        private static Dictionary<string, SoundIndexEntry> _soundIndex;

        /// <summary>索引条目（文件名/采样率/样本数）。</summary>
        public sealed class SoundIndexEntry
        {
            public string file;
            public int freq;
            public int samples;
        }

        /// <summary>加载 sounds/index.json（批量导出时生成）。缺失/失败返回 null。</summary>
        public static Dictionary<string, SoundIndexEntry> LoadSoundIndex()
        {
            if (_soundIndex != null) return _soundIndex;
            string path = Path.Combine(OriginalResLoader.Root, SoundFolder, "index.json");
            if (!File.Exists(path)) return null;
            try
            {
                // 大小写不敏感（bank 样本名大小写混乱：goblin 系大写/kobold、orc 全小写）
                var parsed = Newtonsoft.Json.JsonConvert.DeserializeObject<Dictionary<string, SoundIndexEntry>>(
                    File.ReadAllText(path));
                _soundIndex = new Dictionary<string, SoundIndexEntry>(System.StringComparer.OrdinalIgnoreCase);
                if (parsed != null)
                {
                    foreach (var kv in parsed) _soundIndex[kv.Key] = kv.Value;
                }
                return _soundIndex;
            }
            catch (System.Exception e)
            {
                Debug.LogError("[OriginalRes] 音效索引解析失败: " + e.Message);
                return null;
            }
        }
    }

    /// <summary>预载宿主：挂 DontDestroyOnLoad 根上跑协程。</summary>
    public sealed class OriginalAudioPreloader : MonoBehaviour
    {
        private IList<string> _names;

        public static void StartPreload(IList<string> names)
        {
            if (names == null || names.Count == 0) return;
            var host = new GameObject("[OriginalAudioPreloader]");
            UnityEngine.Object.DontDestroyOnLoad(host);
            var comp = host.AddComponent<OriginalAudioPreloader>();
            comp._names = names;
            comp.StartCoroutine(comp.Preload());
        }

        private IEnumerator Preload()
        {
            yield return OriginalAudioClipLoader.LoadAll(_names);
            Destroy(gameObject);
        }
    }
}
