using System;
using System.Collections.Generic;
using System.Text;
using NewFramework.Combat.Presentation;
using NewFramework.Effect;
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>技能资源预加载报告（P9-4.12）。</summary>
    public sealed class XSkillResourceReport
    {
        public readonly List<string> Requested = new List<string>();
        public readonly List<string> Loaded = new List<string>();
        public readonly List<string> Missing = new List<string>();

        public int RequestedCount => this.Requested.Count;
        public int LoadedCount => this.Loaded.Count;
        public int MissingCount => this.Missing.Count;
        public bool AllLoaded => this.Missing.Count == 0;

        /// <summary>资源缺失不阻塞技能释放，只作为告警依据。</summary>
        public bool Blocking => false;
    }

    /// <summary>
    /// 技能资源预加载（P9-4.12）：从时间轴事件收集 Fx / Warning / 投射物 Prefab /
    /// 音效键与 PreLoadSkillRes，统一交给可注入的加载器。
    ///
    /// 默认加载器：先查 FxService 已注册模板，再查 Resources；缺失只记录在报告中，
    /// 不抛异常、不阻塞战斗（真正播放时表现层仍会再降级一次）。
    /// </summary>
    public static class XSkillResourcePreloader
    {
        public static List<string> CollectKeys(XSkillData data)
        {
            var keys = new List<string>();
            if (data == null) return keys;

            var seen = new HashSet<string>();

            if (data.PreLoadSkillRes != null)
                for (int i = 0; i < data.PreLoadSkillRes.Count; i++)
                    Add(keys, seen, data.PreLoadSkillRes[i]);

            if (data.Segments == null) return keys;

            for (int i = 0; i < data.Segments.Count; i++)
            {
                XSkillSegment segment = data.Segments[i];
                if (segment == null || segment.Events == null) continue;

                for (int e = 0; e < segment.Events.Count; e++)
                {
                    XSkillTimelineEvent evt = segment.Events[e];
                    if (evt == null) continue;

                    switch (evt.Type)
                    {
                        case XSkillEventType.Fx:
                            {
                                XFxData fx = evt.Fx;
                                if (fx != null) Add(keys, seen, fx.Fx);
                                break;
                            }
                        case XSkillEventType.Warning:
                            {
                                XWarningData warning = evt.Warning;
                                if (warning != null) Add(keys, seen, warning.Fx);
                                break;
                            }
                        case XSkillEventType.Result:
                            {
                                XResultData result = evt.Result;
                                if (result != null && result.LongAttackData != null)
                                {
                                    Add(keys, seen, result.LongAttackData.Prefab);
                                    Add(keys, seen, result.LongAttackData.HitGround_Fx);
                                    Add(keys, seen, result.LongAttackData.End_Fx);
                                }
                                break;
                            }
                    }
                }
            }

            return keys;
        }

        public static XSkillResourceReport Preload(XSkillData data, Func<string, bool> loader = null)
        {
            var report = new XSkillResourceReport();
            List<string> keys = CollectKeys(data);
            for (int i = 0; i < keys.Count; i++) report.Requested.Add(keys[i]);

            Func<string, bool> resolve = loader ?? DefaultLoader;
            for (int i = 0; i < keys.Count; i++)
            {
                bool ok;
                try
                {
                    ok = resolve(keys[i]);
                }
                catch (Exception)
                {
                    ok = false;
                }

                if (ok) report.Loaded.Add(keys[i]);
                else report.Missing.Add(keys[i]);
            }

            return report;
        }

        /// <summary>默认加载器：FxService 模板 → Resources（GameObject/AudioClip）。</summary>
        public static bool DefaultLoader(string key)
        {
            if (string.IsNullOrEmpty(key)) return true;

            FxService fx = FxService.singleton;
            if (fx != null && fx.HasTemplate(key)) return true;

            if (Resources.Load<GameObject>(key) != null) return true;
            if (Resources.Load<AudioClip>(key) != null) return true;
            return false;
        }

        private static void Add(List<string> keys, HashSet<string> seen, string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (seen.Add(key)) keys.Add(key);
        }
    }

    /// <summary>
    /// 技能脚本生成器（P9-4.12，可选）：按技能数据生成 C# 钩子桩文本。
    /// 只生成字符串供工具/编辑器落盘，运行时不依赖本类。
    /// </summary>
    public static class XSkillScriptGenerator
    {
        public static string Generate(XSkillData data)
        {
            if (data == null) return string.Empty;

            string className = "XSkillScript_" + data.Id;
            var builder = new StringBuilder();
            builder.AppendLine("// Auto-generated by XSkillScriptGenerator (P9-4.12)");
            builder.AppendLine("public static class " + className);
            builder.AppendLine("{");
            builder.AppendLine("    public static void Start(int skillId) { }");
            builder.AppendLine("    public static void Update(int skillId, float deltaTime) { }");
            builder.AppendLine("    public static void Result(int skillId, int segment, float damage) { }");
            builder.AppendLine("    public static void Stop(int skillId) { }");
            builder.AppendLine("}");
            return builder.ToString();
        }
    }
}
