using System.Collections.Generic;
using System.IO;
using NewFramework.Content;
using NewFramework.OriginalRes;
using UnityEditor;
using UnityEngine;

namespace NewFramework.EditorTools
{
    /// <summary>
    /// 技能清单导入器（P0，Strangler）：
    /// 扫描 OriginalRes/textassets/skillpackage/**.txt，复用运行时 SkillDataLoader 解析，
    /// 生成 Resources/Content/SkillManifest.asset（轻量索引，不改动运行时技能链路）。
    /// </summary>
    public static class SkillContentImporter
    {
        public const string AssetDir = "Assets/Resources/Content";
        public const string AssetPath = AssetDir + "/SkillManifest.asset";

        [MenuItem("Tools/DN/Content/Import Skill Manifest")]
        public static void ImportAll()
        {
            string root = Path.Combine(Application.streamingAssetsPath, "OriginalRes", "textassets", "skillpackage");
            ImportToAsset(root, AssetPath);
        }

        /// <summary>导入指定 skillpackage 根目录到资产（供菜单与自动化复用）。返回成功导入条数。</summary>
        public static int ImportToAsset(string skillRoot, string assetPath)
        {
            if (!Directory.Exists(skillRoot))
            {
                Debug.LogError("[Content] 技能目录不存在: " + skillRoot);
                return 0;
            }

            SkillDataLoader.Init();
            var entries = new List<SkillManifestEntry>();
            int failed = 0;

            string[] files = Directory.GetFiles(skillRoot, "*.txt", SearchOption.AllDirectories);
            for (int i = 0; i < files.Length; i++)
            {
                string name = Path.GetFileNameWithoutExtension(files[i]);
                SkillDataLoader.XSkillData raw = SkillDataLoader.Load(name);
                if (raw == null)
                {
                    failed++;
                    continue;
                }
                entries.Add(ToEntry(name, raw));
            }

            ContentValidationReport report = SkillManifestValidator.Validate(entries);

            if (!Directory.Exists(AssetDir)) Directory.CreateDirectory(AssetDir);
            SkillContentAsset asset = AssetDatabase.LoadAssetAtPath<SkillContentAsset>(assetPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<SkillContentAsset>();
                AssetDatabase.CreateAsset(asset, assetPath);
            }
            asset.Skills = entries;
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // 数据校验问题以警告输出，避免污染运行期 error=0 基线；详情交给校验窗口查看
            string summary = "[Content] 技能清单导入: " + entries.Count + " 条，失败 " + failed + "，" + report;
            if (report.HasErrors) Debug.LogWarning(summary);
            else Debug.Log(summary);
            return entries.Count;
        }

        private static SkillManifestEntry ToEntry(string fileName, SkillDataLoader.XSkillData raw)
        {
            return new SkillManifestEntry
            {
                Name = string.IsNullOrEmpty(raw.name) ? fileName : raw.name,
                ScriptKey = fileName,
                Clip = raw.clip,
                TypeToken = raw.typeToken,
                Time = raw.time,
                Cooldown = raw.coolDown,
                CastRangeUpper = raw.castRangeUpper,
                CastScope = raw.castScope,
                ResultCount = raw.results != null ? raw.results.Count : 0,
                FxCount = raw.fxs != null ? raw.fxs.Count : 0,
                HasWarning = raw.warningDuration > 0f || !string.IsNullOrEmpty(raw.warningFx),
                HasAudio = !string.IsNullOrEmpty(raw.audioClip),
                HasScript = raw.script != null && raw.script.Enabled,
                HasCombined = raw.combined != null && raw.combined.Count > 0,
                HasCharge = raw.charges != null && raw.charges.Count > 0,
                HasMob = raw.mobs != null && raw.mobs.Count > 0,
                HasManipulation = raw.manipulations != null && raw.manipulations.Count > 0,
                ForCombinedOnly = raw.forCombinedOnly,
                NeedTarget = raw.needTarget,
                // P7-1 校验基座：FX/音效引用与时间轴最大事件时刻
                FxPaths = raw.fxs != null && raw.fxs.Count > 0 ? raw.fxs.ToArray() : null,
                AudioClips = string.IsNullOrEmpty(raw.audioClip) ? null : new[] { raw.audioClip },
                MaxEventTime = ComputeMaxEventTime(raw),
            };
        }

        /// <summary>时间轴最大事件时刻：resultAt（命中判定）/ fxAts / fxEnds / warningAt / jaEnd 的最大值。</summary>
        private static float ComputeMaxEventTime(SkillDataLoader.XSkillData raw)
        {
            float max = 0f;
            if (raw.resultAt > max) max = raw.resultAt;
            if (raw.fxAts != null)
                for (int i = 0; i < raw.fxAts.Count; i++)
                    if (raw.fxAts[i] > max) max = raw.fxAts[i];
            if (raw.fxEnds != null)
                for (int i = 0; i < raw.fxEnds.Count; i++)
                    if (raw.fxEnds[i] > max) max = raw.fxEnds[i];
            if (raw.warningAt > max) max = raw.warningAt;
            if (raw.jaEnd > max) max = raw.jaEnd;
            return max;
        }
    }
}
