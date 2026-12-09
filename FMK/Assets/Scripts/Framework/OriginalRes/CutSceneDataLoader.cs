using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
using UnityEngine;
using NewFramework.Core;

namespace NewFramework.OriginalRes
{
    /// <summary>
    /// P9-4.45 XCutSceneData 过场解析器：读原版过场脚本（textassets/cutscene/**.txt）。
    /// 原版 XML 结构：CameraClip 镜头动画 / Actors 角色出场（动画+出生点+职业 Tag）/
    /// Fxs 特效时间轴 / Audios 音效时间轴 / SubTitle 字幕 / TotalFrame 总帧数。
    /// 调用：CutSceneDataLoader.Load("character_select_archer")。
    /// </summary>
    public static class CutSceneDataLoader
    {
        /// <summary>角色出场条目（Actors/XActorDataClip）。</summary>
        public sealed class ActorEntry
        {
            public string clip;        // 动画 Clip 末段 → 动画库
            public string clipPath;    // Clip 原文（Animation/<rig>/<clip>）
            public float appearX, appearY, appearZ;  // 出生点
            public int tag;            // 职业/角色标识（StatisticsID）
            public float timelineAt;   // 出场时刻（帧）
        }

        /// <summary>特效条目（Fxs/XFxDataClip）。</summary>
        public sealed class FxEntry
        {
            public string fx;          // 特效路径原文
            public string key;         // 路径末段 = 原版 FX 模板键
            public float timelineAt;   // 触发时刻（帧）
            public int bindIdx;        // 绑定角色索引（-1=世界坐标）
            public string bone;        // 绑定骨骼名
            public float x, y, z;      // 世界坐标（bindIdx=-1 时）/ 骨骼局部偏移
            public float scale = 1f;   // 统一缩放（原版 Scale）
            public bool follow;        // 跟随绑定目标（原版 Follow）
            public float face;         // 朝向角（原版 Face，度）
            public float destroyDelay; // 自动回收延迟（原版 Destroy_Delay，0=随过场生命周期）
        }

        /// <summary>音效条目（Audios/XAudioDataClip）。</summary>
        public sealed class AudioEntry
        {
            public string clip;        // Clip 末段 → 音效索引
            public string channel;     // Motion/...
            public float timelineAt;   // 触发时刻（帧）
        }

        /// <summary>XCutSceneData 扁平化解析结果。</summary>
        public sealed class XCutSceneData
        {
            public string name;
            public float totalFrame;   // <TotalFrame>
            public float length;       // <Length>
            public string cameraClip;  // CameraClip 末段 → 动画库
            public string scene;       // 场景资源路径
            public string script;      // 脚本钩子名
            public string trigger;     // 触发器名
            public int fieldOfView;    // 镜头 FOV
            public List<ActorEntry> actors;
            public List<FxEntry> fxs;
            public List<AudioEntry> audios;
        }

        static Dictionary<string, string> _index;   // 过场名小写 → 文件路径
        static readonly Dictionary<string, XCutSceneData> _cache = new Dictionary<string, XCutSceneData>();

        /// <summary>扫描 cutscene 树建索引（key=文件名不含扩展名，小写）。返回条目数。</summary>
        public static int Init()
        {
            if (_index != null) return _index.Count;
            _index = new Dictionary<string, string>();
            string root = Path.Combine(OriginalResLoader.Root, "textassets", "cutscene");
            if (!Directory.Exists(root)) return 0;
            foreach (var f in Directory.GetFiles(root, "*.txt", SearchOption.AllDirectories))
            {
                string key = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                _index[key] = f;
            }
            return _index.Count;
        }

        public static bool Exists(string cutscene)
        {
            Init();
            return cutscene != null && _index.ContainsKey(cutscene.ToLowerInvariant());
        }

        /// <summary>按过场名加载解析（含缓存）；不存在返回 null。</summary>
        public static XCutSceneData Load(string cutscene)
        {
            Init();
            if (cutscene == null) return null;
            string key = cutscene.ToLowerInvariant();
            if (_cache.TryGetValue(key, out var cached)) return cached;
            if (!_index.TryGetValue(key, out var path)) return null;
            var data = ParseFile(path);
            if (data != null) _cache[key] = data;
            return data;
        }

        static XCutSceneData ParseFile(string path)
        {
            try
            {
                var doc = new XmlDocument();
                doc.Load(path);
                var rootEl = doc.SelectSingleNode("XCutSceneData") as XmlElement;
                if (rootEl == null) return null;

                var d = new XCutSceneData();
                d.name = Text(rootEl, "Name");
                d.totalFrame = Float(rootEl, "TotalFrame");
                d.length = Float(rootEl, "Length");
                d.cameraClip = LastSeg(Text(rootEl, "CameraClip"));
                d.scene = Text(rootEl, "Scene");
                d.script = Text(rootEl, "Script");
                d.trigger = Text(rootEl, "Trigger");
                d.fieldOfView = Int(rootEl, "FieldOfView");

                d.actors = new List<ActorEntry>();
                foreach (XmlNode n in rootEl.SelectNodes("Actors/XActorDataClip"))
                {
                    var e = n as XmlElement;
                    if (e == null) continue;
                    d.actors.Add(new ActorEntry
                    {
                        clipPath = Text(e, "Clip"),
                        clip = LastSeg(Text(e, "Clip")),
                        appearX = Float(e, "AppearX"),
                        appearY = Float(e, "AppearY"),
                        appearZ = Float(e, "AppearZ"),
                        tag = Int(e, "Tag"),
                        timelineAt = Float(e, "TimeLineAt"),
                    });
                }

                d.fxs = new List<FxEntry>();
                foreach (XmlNode n in rootEl.SelectNodes("Fxs/XFxDataClip"))
                {
                    var e = n as XmlElement;
                    if (e == null) continue;
                    string fxPath = Text(e, "Fx");
                    float fxScale = Float(e, "Scale");
                    d.fxs.Add(new FxEntry
                    {
                        fx = fxPath,
                        key = LastSeg(fxPath),
                        timelineAt = Float(e, "TimeLineAt"),
                        bindIdx = Int(e, "BindIdx"),
                        bone = Text(e, "Bone"),
                        x = Float(e, "AppearX"),
                        y = Float(e, "AppearY"),
                        z = Float(e, "AppearZ"),
                        scale = fxScale > 0f ? fxScale : 1f,
                        follow = Bool(e, "Follow"),
                        face = Float(e, "Face"),
                        destroyDelay = Float(e, "Destroy_Delay"),
                    });
                }

                d.audios = new List<AudioEntry>();
                foreach (XmlNode n in rootEl.SelectNodes("Audios/XAudioDataClip"))
                {
                    var e = n as XmlElement;
                    if (e == null) continue;
                    d.audios.Add(new AudioEntry
                    {
                        clip = LastSeg(Text(e, "Clip")),
                        channel = Text(e, "Channel"),
                        timelineAt = Float(e, "TimeLineAt"),
                    });
                }
                return d;
            }
            catch (System.Exception ex)
            {
                XDebug.singleton.AddErrorLog("[CutScene] 解析失败 " + path + " : " + ex.Message);
                return null;
            }
        }

        static string Text(XmlElement el, string tag)
        {
            var n = el != null ? el.SelectSingleNode(tag) : null;
            return n?.InnerText;
        }

        static string LastSeg(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            int i = path.LastIndexOf('/');
            return i >= 0 ? path.Substring(i + 1) : path;
        }

        static float Float(XmlElement el, string tag)
        {
            var s = Text(el, tag);
            float v;
            return s != null && float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0f;
        }

        static int Int(XmlElement el, string tag)
        {
            var s = Text(el, tag);
            int v;
            return s != null && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : 0;
        }

        static bool Bool(XmlElement el, string tag)
        {
            var s = Text(el, tag);
            return s != null && bool.TryParse(s.Trim(), out var v) && v;
        }
    }
}
