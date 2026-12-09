using System.Collections.Generic;
using UnityEngine;
using NewFramework.Core;

namespace NewFramework.Audio
{
    /// <summary>
    /// P9-4.86 AudioService 通道播放自测（对齐原版 XFmod：每个 AudioChannel 一个 emitter，
    /// 同通道新音会停掉上一条）。
    ///
    /// 运行环境：
    ///   - Play 模式 Bootstrap 已初始化 → 复用现有服务，只创建测试用通道音源（静音），不 Shutdown；
    ///   - 编辑模式未初始化 → 临时 Init(4)，测试结束 Shutdown 回收。
    /// 调用：NewFramework.Audio.AudioServiceTest.RunAll()
    /// </summary>
    public static class AudioServiceTest
    {
        private static int _pass;
        private static int _total;
        private static readonly List<string> _failures = new List<string>();

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            _failures.Clear();

            // 编辑模式自行 Init 会残留 [AudioService] 根节点（Destroy 在编辑模式不生效），统一只在 Play 跑
            if (!Application.isPlaying)
            {
                string skip = "[P9-4.86] AudioService 通道测试 SKIP（需 Play 模式）";
                XDebug.singleton.AddLog(skip);
                return skip;
            }

            AudioService svc = AudioService.singleton;
            bool owned = !svc.IsInitialized;
            if (owned) svc.Init(4);

            AudioClip clip = null;
            try
            {
                clip = AudioClip.Create("__audio_test_tone", 4410, 1, 44100, false);
                Check(clip != null, "通道：测试 AudioClip 创建");
                if (clip == null) return Summarize();

                int before = svc.ChannelSourceCount;

                // 第一次 Skill 通道：新会话创建音源；重复执行时复用已存在的通道（count 不变）
                svc.PlayClip2DOnChannel(clip, "Skill", AudioCategory.SFX, 0f);
                int afterSkill = svc.ChannelSourceCount;
                Check(svc.LastChannel == "Skill", "通道：LastChannel=Skill");
                Check(afterSkill == before || afterSkill == before + 1, "通道：Skill 音源创建或复用");
                Check(Mathf.Abs(svc.LastSfxVolume) < 0.0001f, "通道：volumeScale=0 静音");

                // 同通道复用同一音源（新音停旧音）
                svc.PlayClip2DOnChannel(clip, "Skill", AudioCategory.SFX, 0f);
                Check(svc.ChannelSourceCount == afterSkill, "通道：同通道复用音源");

                // 不同通道：独立音源（已存在时 count 不变）
                svc.PlayClip2DOnChannel(clip, "SkillCombine", AudioCategory.SFX, 0f);
                int afterCombine = svc.ChannelSourceCount;
                Check(svc.LastChannel == "SkillCombine"
                      && (afterCombine == afterSkill || afterCombine == afterSkill + 1),
                      "通道：SkillCombine 独立通道");

                // 空通道名归一 Default（是否新建取决于本次会话是否已有 Default）
                svc.PlayClip2DOnChannel(clip, "", AudioCategory.SFX, 0f);
                Check(svc.LastChannel == "Default", "通道：空通道名归一 Default");

                // null clip 安全忽略（不新建音源）
                int beforeNull = svc.ChannelSourceCount;
                svc.PlayClip2DOnChannel(null, "Skill");
                Check(svc.ChannelSourceCount == beforeNull, "通道：null clip 安全忽略");
            }
            finally
            {
                if (clip != null) Object.Destroy(clip);
                // 只回收测试自己初始化的服务；Play 下停掉会破坏正在运行的游戏音频
                if (owned) svc.Shutdown();
            }

            return Summarize();
        }

        private static string Summarize()
        {
            bool ok = _pass == _total;
            string summary = "[P9-4.86] AudioService 通道测试 " + (ok ? "PASS " : "FAIL ") + _pass + "/" + _total;
            XDebug.singleton.AddLog(summary);
            for (int i = 0; i < _failures.Count; i++)
                XDebug.singleton.AddErrorLog("[P9-4.86] 失败: " + _failures[i]);
            return summary;
        }

        private static void Check(bool condition, string label)
        {
            _total++;
            if (condition)
            {
                _pass++;
                XDebug.singleton.AddLog("[P9-4.86] PASS " + label);
            }
            else
            {
                _failures.Add(label);
                XDebug.singleton.AddErrorLog("[P9-4.86] FAIL " + label);
            }
        }
    }
}
