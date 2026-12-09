using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using NewFramework.Core;
using NewFramework.UnityBridge;

namespace NewFramework.Audio
{
    /// <summary>
    /// P9-5.6 音效模块自测。
    ///
    /// Play 中：
    ///   NewFramework.Audio.AudioModuleTest.RunAll()    → 分类音量、零时长淡变、持久化、瞬时闪避
    ///   NewFramework.Audio.AudioModuleTest.RunAsync()  → 真实时长的交叉淡变、闪避恢复、淡出
    /// </summary>
    public static class AudioModuleTest
    {
        private const string Tag = "[P9-5.6]";
        private const string KeyBgmA = "p956_bgm_a";
        private const string KeyBgmB = "p956_bgm_b";
        private const string KeySfx = "p956_sfx";

        private static int _pass;
        private static int _total;
        private static readonly System.Collections.Generic.List<string> _failures =
            new System.Collections.Generic.List<string>();

        private static int _asyncPass;
        private static int _asyncTotal;
        private static readonly System.Collections.Generic.List<string> _asyncFailures =
            new System.Collections.Generic.List<string>();
        private static bool _asyncRunning;

        // ============================================================
        //  同步自测
        // ============================================================

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            _failures.Clear();

            AudioService svc = AudioService.singleton;
            if (!svc.IsInitialized) svc.Init(AudioService.DefaultVoiceCount);

            float oldMaster = svc.MasterVolume;
            float oldBgm = svc.BGMVolume;
            float oldSfx = svc.SFXVolume;
            float oldVoice = svc.VoiceVolume;
            float oldUi = svc.UIVolume;

            AudioClip clipA = MakeTone(KeyBgmA, 220f, 0.6f);
            AudioClip clipB = MakeTone(KeyBgmB, 330f, 0.6f);
            AudioClip clipSfx = MakeTone(KeySfx, 660f, 0.2f);
            svc.RegisterClip(KeyBgmA, clipA);
            svc.RegisterClip(KeyBgmB, clipB);
            svc.RegisterClip(KeySfx, clipSfx);

            try
            {
                TestCategories(svc, clipSfx);
                TestZeroDurationFades(svc, clipA, clipB);
                TestPersistence(svc);
                TestImmediateDuck(svc);
            }
            finally
            {
                svc.StopBgm();
                svc.StopAllSfx();
                svc.RestoreBgm(0f);
                svc.UnregisterClip(KeyBgmA);
                svc.UnregisterClip(KeyBgmB);
                svc.UnregisterClip(KeySfx);
                svc.SetMasterVolume(oldMaster);
                svc.SetBGMVolume(oldBgm);
                svc.SetSFXVolume(oldSfx);
                svc.SetVoiceVolume(oldVoice);
                svc.SetUIVolume(oldUi);
                svc.SaveVolumes();
                DestroyClip(clipA);
                DestroyClip(clipB);
                DestroyClip(clipSfx);
            }

            bool ok = _pass == _total;
            string summary = Tag + " 音效模块测试 " + (ok ? "PASS " : "FAIL ") + _pass + "/" + _total;
            XDebug.singleton.AddLog(summary);
            for (int i = 0; i < _failures.Count; i++)
                XDebug.singleton.AddErrorLog(Tag + " 失败: " + _failures[i]);
            return summary;
        }

        private static void TestCategories(AudioService svc, AudioClip clipSfx)
        {
            svc.SetMasterVolume(1f);
            svc.SetSFXVolume(1f);
            svc.SetVoiceVolume(0.5f);
            svc.SetUIVolume(0.4f);

            Check(Near(svc.GetCategoryVolume(AudioCategory.Voice), 0.5f), "Voice 分类音量 = 0.5");
            Check(Near(svc.GetCategoryVolume(AudioCategory.UI), 0.4f), "UI 分类音量 = 0.4");
            Check(Near(svc.GetBusVolume(AudioService.BusVoice), 0.5f), "Voice 总线查询同步");
            Check(Near(svc.GetBusVolume(AudioService.BusUI), 0.4f), "UI 总线查询同步");

            svc.PlayOneShot2D(KeySfx, AudioCategory.Voice, 0.5f);
            Check(svc.LastCategory == AudioCategory.Voice, "2D 播放使用 Voice 分类");
            Check(Near(svc.LastSfxVolume, 0.25f), "Voice 实际音量 1×0.5×0.5=0.25");

            svc.PlayOneShot2D(KeySfx, AudioCategory.UI);
            Check(svc.LastCategory == AudioCategory.UI, "2D 播放使用 UI 分类");
            Check(Near(svc.LastSfxVolume, 0.4f), "UI 实际音量 1×0.4=0.4");

            svc.PlayClip2D(clipSfx, AudioCategory.SFX, 0.5f);
            Check(Near(svc.LastSfxVolume, 0.5f), "SFX 实际音量 1×1×0.5=0.5");

            svc.SetCategoryVolume(AudioCategory.UI, 0.2f);
            Check(Near(svc.UIVolume, 0.2f), "SetCategoryVolume(UI) 生效");
            Check(Near(svc.GetBusVolume(AudioService.BusUI), 0.2f), "SetCategoryVolume 后总线同步");
        }

        private static void TestZeroDurationFades(AudioService svc, AudioClip clipA, AudioClip clipB)
        {
            svc.SetMasterVolume(1f);
            svc.SetBGMVolume(1f);

            Check(svc.CrossFadeBgm(KeyBgmA, 0f), "零时长淡变 A 返回成功");
            Check(svc.CurrentBgm == KeyBgmA, "零时长淡变后当前 BGM = A");
            Check(GetBgm(svc) != null && GetBgm(svc).clip == clipA, "BGM 声道挂载 A");

            Check(svc.CrossFadeBgm(KeyBgmB, 0f), "零时长淡变切换到 B");
            Check(svc.CurrentBgm == KeyBgmB && GetBgm(svc).clip == clipB, "BGM 声道切换到 B");

            svc.FadeOutBgm(0f);
            Check(svc.CurrentBgm == null, "零时长淡出清空当前曲目");
            Check(GetBgm(svc).clip == null, "零时长淡出清空 clip");
        }

        private static void TestPersistence(AudioService svc)
        {
            svc.SetMasterVolume(0.11f);
            svc.SetBGMVolume(0.22f);
            svc.SetSFXVolume(0.33f);
            svc.SetVoiceVolume(0.44f);
            svc.SetUIVolume(0.55f);
            svc.SaveVolumes();

            svc.SetMasterVolume(0.9f);
            svc.SetBGMVolume(0.9f);
            svc.SetSFXVolume(0.9f);
            svc.SetVoiceVolume(0.9f);
            svc.SetUIVolume(0.9f);

            svc.LoadVolumes();

            Check(Near(svc.MasterVolume, 0.11f), "持久化恢复 Master=0.11");
            Check(Near(svc.BGMVolume, 0.22f), "持久化恢复 BGM=0.22");
            Check(Near(svc.SFXVolume, 0.33f), "持久化恢复 SFX=0.33");
            Check(Near(svc.VoiceVolume, 0.44f), "持久化恢复 Voice=0.44");
            Check(Near(svc.UIVolume, 0.55f), "持久化恢复 UI=0.55");
            Check(Near(svc.GetBusVolume(AudioService.BusUI), 0.55f), "持久化后总线查询同步");
        }

        private static void TestImmediateDuck(AudioService svc)
        {
            svc.SetMasterVolume(1f);
            svc.SetBGMVolume(1f);
            svc.StartBgm(KeyBgmA);

            svc.DuckBgm(0.3f, 0f);
            Check(Near(svc.DuckScale, 0.3f), "瞬时闪避系数 = 0.3");
            Check(Near(GetBgm(svc).volume, 0.3f), "瞬时闪避后 BGM 音量 = 0.3");

            svc.RestoreBgm(0f);
            Check(Near(svc.DuckScale, 1f), "瞬时恢复闪避系数 = 1");
            Check(Near(GetBgm(svc).volume, 1f), "恢复后 BGM 音量 = 1");
        }

        // ============================================================
        //  异步自测（真实时长淡变/闪避）
        // ============================================================

        public static string RunAsync()
        {
            if (_asyncRunning) return Tag + " ASYNC 已在进行中";

            _asyncPass = 0;
            _asyncTotal = 0;
            _asyncFailures.Clear();
            _asyncRunning = true;

            FrameworkDispatcher.StartCoroutine(RunAsyncRoutine());
            return Tag + " ASYNC 已启动";
        }

        private static IEnumerator RunAsyncRoutine()
        {
            AudioService svc = AudioService.singleton;
            if (!svc.IsInitialized) svc.Init(AudioService.DefaultVoiceCount);

            float oldMaster = svc.MasterVolume;
            float oldBgm = svc.BGMVolume;
            float oldSfx = svc.SFXVolume;
            float oldVoice = svc.VoiceVolume;
            float oldUi = svc.UIVolume;

            AudioClip clipA = MakeTone(KeyBgmA, 220f, 0.8f);
            AudioClip clipB = MakeTone(KeyBgmB, 330f, 0.8f);
            svc.RegisterClip(KeyBgmA, clipA);
            svc.RegisterClip(KeyBgmB, clipB);

            try
            {
                svc.SetMasterVolume(1f);
                svc.SetBGMVolume(1f);
                svc.SetSFXVolume(1f);
                svc.StartBgm(KeyBgmA);

                bool fadeDone = false;
                bool crossStarted = svc.CrossFadeBgm(KeyBgmB, 0.25f, true, () => fadeDone = true);

                AsyncCheck(crossStarted, "交叉淡变启动");
                AsyncCheck(svc.IsBgmFading, "交叉淡变进行中");
                yield return WaitUntil(() => fadeDone, 3f);

                AsyncCheck(fadeDone, "交叉淡变回调已触发");
                AsyncCheck(!svc.IsBgmFading, "交叉淡变结束");
                AsyncCheck(svc.CurrentBgm == KeyBgmB, "交叉淡变后当前 BGM = B");
                AsyncCheck(GetBgm(svc).clip == clipB, "BGM 声道挂载 B");
                AsyncCheck(Near(GetBgm(svc).volume, 1f), "交叉淡变结束后音量恢复到 1");
                AsyncCheck(GetBgmB(svc).clip == null, "旧 BGM 声道已清空");

                svc.DuckBgm(0.2f, 0.15f);
                yield return WaitUntil(() => Near(svc.DuckScale, 0.2f), 2f);
                AsyncCheck(Near(svc.DuckScale, 0.2f), "渐隐闪避到 0.2");
                AsyncCheck(Near(GetBgm(svc).volume, 0.2f), "闪避期间 BGM 音量 = 0.2");

                svc.RestoreBgm(0.1f);
                yield return WaitUntil(() => Near(svc.DuckScale, 1f), 2f);
                AsyncCheck(Near(svc.DuckScale, 1f), "闪避恢复到 1");
                AsyncCheck(Near(GetBgm(svc).volume, 1f), "恢复后 BGM 音量 = 1");

                bool fadeOutDone = false;
                svc.FadeOutBgm(0.15f, () => fadeOutDone = true);
                yield return WaitUntil(() => fadeOutDone, 3f);

                AsyncCheck(fadeOutDone, "淡出回调已触发");
                AsyncCheck(svc.CurrentBgm == null, "淡出后当前曲目为空");
                AsyncCheck(!GetBgm(svc).isPlaying && GetBgm(svc).clip == null, "淡出后 BGM 停止并清空");
            }
            finally
            {
                svc.StopBgm();
                svc.RestoreBgm(0f);
                svc.UnregisterClip(KeyBgmA);
                svc.UnregisterClip(KeyBgmB);
                svc.SetMasterVolume(oldMaster);
                svc.SetBGMVolume(oldBgm);
                svc.SetSFXVolume(oldSfx);
                svc.SetVoiceVolume(oldVoice);
                svc.SetUIVolume(oldUi);
                svc.SaveVolumes();
                DestroyClip(clipA);
                DestroyClip(clipB);

                _asyncRunning = false;

                bool ok = _asyncPass == _asyncTotal;
                string summary = Tag + " ASYNC 音效测试 " + (ok ? "PASS " : "FAIL ")
                                 + _asyncPass + "/" + _asyncTotal;
                XDebug.singleton.AddLog(summary);
                for (int i = 0; i < _asyncFailures.Count; i++)
                    XDebug.singleton.AddErrorLog(Tag + " ASYNC 失败: " + _asyncFailures[i]);
            }
        }

        // ============================================================
        //  工具
        // ============================================================

        private static IEnumerator WaitUntil(Func<bool> condition, float timeoutSeconds)
        {
            float start = Time.realtimeSinceStartup;
            while (!condition() && Time.realtimeSinceStartup - start < timeoutSeconds)
                yield return null;
        }

        private static AudioClip MakeTone(string name, float frequency, float seconds)
        {
            const int sampleRate = 44100;
            int samples = Mathf.Max(1, Mathf.CeilToInt(sampleRate * seconds));
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
                data[i] = Mathf.Sin(2f * Mathf.PI * frequency * i / sampleRate) * 0.05f;

            AudioClip clip = AudioClip.Create(name, samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static void DestroyClip(AudioClip clip)
        {
            if (clip != null) UnityEngine.Object.DestroyImmediate(clip);
        }

        private static AudioSource GetBgm(AudioService svc)
        {
            return GetSource(svc, "_bgm");
        }

        private static AudioSource GetBgmB(AudioService svc)
        {
            return GetSource(svc, "_bgmB");
        }

        private static AudioSource GetSource(AudioService svc, string fieldName)
        {
            FieldInfo field = typeof(AudioService).GetField(fieldName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            return field != null ? field.GetValue(svc) as AudioSource : null;
        }

        private static bool Near(float a, float b)
        {
            return Mathf.Abs(a - b) < 0.002f;
        }

        private static void Check(bool condition, string label)
        {
            _total++;
            if (condition)
            {
                _pass++;
                XDebug.singleton.AddLog(Tag + " PASS " + label);
            }
            else
            {
                _failures.Add(label);
                XDebug.singleton.AddErrorLog(Tag + " FAIL " + label);
            }
        }

        private static void AsyncCheck(bool condition, string label)
        {
            _asyncTotal++;
            if (condition)
            {
                _asyncPass++;
                XDebug.singleton.AddLog(Tag + " ASYNC PASS " + label);
            }
            else
            {
                _asyncFailures.Add(label);
                XDebug.singleton.AddErrorLog(Tag + " ASYNC FAIL " + label);
            }
        }
    }
}
