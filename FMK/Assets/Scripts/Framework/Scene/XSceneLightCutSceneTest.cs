using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;
using NewFramework.AssetBundle;
using NewFramework.Core;
using NewFramework.CutScene;
using NewFramework.UnityBridge;

namespace NewFramework.Scene
{
    /// <summary>
    /// P9-5.5 场景光照 / 过场 / bundle 加密自测。
    ///
    /// Play 中：
    ///   XSceneLightCutSceneTest.RunAll()    → 光照 2 套、Timeline 5 段、加密/篡改正负例（同步）
    ///   XSceneLightCutSceneTest.RunAsync()  → bundle 场景加载/卸载、加密 bundle 实际加载（协程）
    /// 运行前需先执行菜单 Tools/P9-5.5/Build Fixtures。
    /// </summary>
    public static class XSceneLightCutSceneTest
    {
        private const string Tag = "[P9-5.5]";

        private static int _pass;
        private static int _total;
        private static readonly List<string> _failures = new List<string>();

        private static int _asyncPass;
        private static int _asyncTotal;
        private static readonly List<string> _asyncFailures = new List<string>();
        private static bool _asyncRunning;

        private static readonly List<UnityEngine.Object> _tempObjects = new List<UnityEngine.Object>();

        // ============================================================
        //  同步自测
        // ============================================================

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            _failures.Clear();
            _tempObjects.Clear();

            LightmapData[] oldLightmaps = LightmapSettings.lightmaps;

            try
            {
                TestLightMaps();
                TestCipher();
                TestPlayerClipTimeline();
            }
            finally
            {
                LightmapSettings.lightmaps = oldLightmaps;
                XLightMapService.Instance.Clear();
                XCutSceneClipLibrary.Clear();

                for (int i = 0; i < _tempObjects.Count; i++)
                {
                    if (_tempObjects[i] != null) UnityEngine.Object.DestroyImmediate(_tempObjects[i]);
                }
                _tempObjects.Clear();
            }

            bool ok = _pass == _total;
            string summary = Tag + " 光照/过场/加密测试 " + (ok ? "PASS " : "FAIL ") + _pass + "/" + _total;
            XDebug.singleton.AddLog(summary);
            for (int i = 0; i < _failures.Count; i++)
                XDebug.singleton.AddErrorLog(Tag + " 失败: " + _failures[i]);
            return summary;
        }

        // ============================================================
        //  异步自测（bundle 场景 / 加密包真实加载）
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
            try
            {
                yield return TestABScene();
                yield return TestEncryptedBundleLoading();
            }
            finally
            {
                _asyncRunning = false;

                bool ok = _asyncPass == _asyncTotal;
                string summary = Tag + " ASYNC bundle 测试 " + (ok ? "PASS " : "FAIL ")
                                 + _asyncPass + "/" + _asyncTotal;
                XDebug.singleton.AddLog(summary);
                for (int i = 0; i < _asyncFailures.Count; i++)
                    XDebug.singleton.AddErrorLog(Tag + " ASYNC 失败: " + _asyncFailures[i]);
            }
        }

        // ============================================================
        //  光照贴图
        // ============================================================

        private static void TestLightMaps()
        {
            XLightMapService svc = XLightMapService.Instance;
            svc.Clear();

            Texture2D a1 = MakeTexture("P955_A1");
            Texture2D a2 = MakeTexture("P955_A2");
            Texture2D d1 = MakeTexture("P955_D1");
            Texture2D d2 = MakeTexture("P955_D2");
            Texture2D b1 = MakeTexture("P955_B1");
            Texture2D bd1 = MakeTexture("P955_BD1");

            Check(svc.Register("SetA", new[] { a1, a2 }, new[] { d1, d2 }), "注册光照集 A（2 张）");
            Check(svc.Register("SetB", new[] { b1 }, new[] { bd1 }), "注册光照集 B（1 张）");
            Check(!svc.Register("Empty", null, null), "空光照集注册被拒绝");

            svc.MapScene("SampleScene", "SetA");
            svc.MapScene("Dungeon", "SetB");

            Check(svc.SetLightMap("SetA"), "SetLightMap(SetA) 成功");
            LightmapData[] maps = LightmapSettings.lightmaps;
            Check(maps != null && maps.Length == 2, "SetA 应用 2 张 lightmap");
            Check(maps != null && maps.Length == 2
                  && maps[0].lightmapColor == a1 && maps[0].lightmapDir == d1,
                  "SetA[0] color/dir 与注册一致");

            Check(svc.ApplyForScene("Dungeon"), "切到 Dungeon 自动命中 SetB");
            maps = LightmapSettings.lightmaps;
            Check(maps != null && maps.Length == 1 && maps[0].lightmapColor == b1,
                  "SetB 应用 1 张 lightmap");
            Check(svc.CurrentSet == "SetB", "CurrentSet 更新为 SetB");

            Check(!svc.ApplyForScene("UnknownScene"), "无映射场景静默跳过");
            Check(LightmapSettings.lightmaps.Length == 1, "无映射不改变当前 lightmap");
            Check(!svc.SetLightMap("Missing"), "不存在的光照集返回 false");
        }

        // ============================================================
        //  加密 / 篡改
        // ============================================================

        private static void TestCipher()
        {
            byte[] plain = Encoding.UTF8.GetBytes("P9-5.5 bundle cipher payload");
            byte[] encrypted = XBundleCipher.Encrypt(plain);

            Check(encrypted.Length == plain.Length + XBundleCipher.HeaderSize, "加密包长度 = 头 + 明文");
            Check(encrypted[XBundleCipher.HeaderSize] == (byte)(plain[0] ^ XBundleCipher.XorKey),
                  "载荷按 0x99 异或");
            Check(XBundleCipher.IsEncrypted(encrypted), "IsEncrypted 识别 magic");

            Check(XBundleCipher.TryDecrypt(encrypted, out byte[] decrypted, out _),
                  "正常包解密成功");
            Check(decrypted != null && BytesEqual(decrypted, plain), "解密结果与明文一致");

            byte[] tampered = (byte[])encrypted.Clone();
            tampered[tampered.Length - 1] ^= 0x01;
            Check(!XBundleCipher.TryDecrypt(tampered, out _, out string tamperError),
                  "篡改载荷被拒绝");
            Check(tamperError != null && tamperError.Contains("校验失败"),
                  "篡改包提示校验失败: " + tamperError);

            byte[] badMagic = (byte[])encrypted.Clone();
            badMagic[0] = (byte)'Z';
            Check(!XBundleCipher.TryDecrypt(badMagic, out _, out string magicError),
                  "magic 错误被拒绝");
            Check(magicError != null && magicError.Contains("magic"),
                  "magic 错误提示可定位: " + magicError);

            byte[] truncated = new byte[encrypted.Length - 3];
            Array.Copy(encrypted, truncated, truncated.Length);
            Check(!XBundleCipher.TryDecrypt(truncated, out _, out string truncError),
                  "截断包被拒绝");
            Check(truncError != null && truncError.Contains("截断"),
                  "截断包提示可定位: " + truncError);
        }

        // ============================================================
        //  XPlayerDataClip → Timeline
        // ============================================================

        private static void TestPlayerClipTimeline()
        {
            XCutSceneClipLibrary.Clear();

            for (int i = 1; i <= 5; i++)
                XCutSceneClipLibrary.Register("P955_Clip" + i, MakeClip("P955_Clip" + i, 1f));

            var data = new XPlayerDataClip
            {
                Clip1 = "P955_Clip1",
                Clip2 = "P955_Clip2",
                Clip3 = "P955_Clip3",
                Clip4 = "P955_Clip4",
                Clip5 = "P955_Clip5",
                AppearX = 1f,
                AppearY = 2f,
                AppearZ = 3f,
            };

            Check(data.ValidClipCount == 5, "XPlayerDataClip 识别 5 段动画");

            GameObject playerGo = new GameObject("P955_Player");
            GameObject hostGo = new GameObject("P955_CutSceneHost");
            _tempObjects.Add(playerGo);
            _tempObjects.Add(hostGo);

            XPlayerCutScene cutScene = hostGo.AddComponent<XPlayerCutScene>();
            bool played = cutScene.Play(data, playerGo.transform, XCutSceneClipLibrary.Resolve);

            Check(played, "XPlayerCutScene.Play 返回成功");
            Check(cutScene.LastClipCount == 5, "Timeline 映射 5 段动画");
            Check(Vector3.Distance(playerGo.transform.position, data.AppearPosition) < 0.001f,
                  "玩家被放到出生点 (1,2,3)");
            Check(playerGo.GetComponent<Animator>() != null, "玩家绑定 Animator");
            Check(cutScene.Director != null && cutScene.Director.state == PlayState.Playing,
                  "PlayableDirector 正在播放");

            TimelineAsset timeline = cutScene.Director != null
                ? cutScene.Director.playableAsset as TimelineAsset
                : null;
            Check(timeline != null, "playableAsset 为 TimelineAsset");

            int clipCount = 0;
            if (timeline != null)
            {
                foreach (TrackAsset track in timeline.GetOutputTracks())
                {
                    if (track is AnimationTrack animationTrack)
                    {
                        foreach (TimelineClip _ in animationTrack.GetClips()) clipCount++;
                    }
                }
            }
            Check(clipCount == 5, "Timeline 轨道上存在 5 个 clip");
            Check(timeline != null && Mathf.Abs((float)timeline.duration - 5f) < 0.05f,
                  "Timeline 总时长 5.00s");

            cutScene.Stop();
            Check(cutScene.Director == null || cutScene.Director.state != PlayState.Playing,
                  "Stop 后停止播放");
        }

        // ============================================================
        //  bundle 内场景加载 / 卸载
        // ============================================================

        private static IEnumerator TestABScene()
        {
            const string scenePath = "Assets/_TempP955Scene/P955ABScene.unity";

            bool done = false;
            bool ok = false;
            string error = null;

            bool started = XResourceLoaderMgr.LoadABSceneAsync(
                "scene_p955", scenePath, LoadSceneMode.Additive,
                (success, err) => { done = true; ok = success; error = err; });

            AsyncCheck(started, "LoadABSceneAsync 已启动");
            yield return WaitUntil(() => done, 20f);

            AsyncCheck(done, "场景加载回调已返回（fixture 存在）");
            AsyncCheck(ok, "bundle 内场景加载成功 err=" + (error ?? "null"));

            UnityEngine.SceneManagement.Scene scene = SceneManager.GetSceneByName("P955ABScene");
            AsyncCheck(scene.IsValid() && scene.isLoaded, "场景已激活: P955ABScene");

            if (scene.IsValid() && scene.isLoaded)
            {
                bool unloadDone = false;
                bool unloadOk = false;
                string unloadError = null;

                bool unloadStarted = XResourceLoaderMgr.UnloadABScene(
                    "P955ABScene",
                    (success, err) => { unloadDone = true; unloadOk = success; unloadError = err; });

                AsyncCheck(unloadStarted, "UnloadABScene 已启动");
                yield return WaitUntil(() => unloadDone, 20f);

                AsyncCheck(unloadDone && unloadOk,
                           "bundle 内场景卸载成功 err=" + (unloadError ?? "null"));
                AsyncCheck(!SceneManager.GetSceneByName("P955ABScene").isLoaded, "场景已卸载");
            }

            AssetBundleManager.singleton.ForceUnload("scene_p955");
        }

        // ============================================================
        //  加密 bundle 实际加载 / 篡改负例
        // ============================================================

        private static IEnumerator TestEncryptedBundleLoading()
        {
            AssetBundleManager mgr = AssetBundleManager.singleton;
            bool oldEncrypted = mgr.EncryptedBundles;
            mgr.EncryptedBundles = true;

            try
            {
                bool done = false;
                AssetBundleInfo info = null;
                mgr.Load("enc_p955", i => { info = i; done = true; });

                yield return WaitUntil(() => done, 20f);

                AsyncCheck(done && info != null && info.Handle != null, "加密 bundle 解密后加载成功");
                if (info != null && info.Handle != null)
                {
                    TextAsset text = info.Handle.LoadAsset<TextAsset>("enc_p955");
                    AsyncCheck(text != null && text.text.Contains("P9-5.5"),
                               "加密 bundle 内 TextAsset 可读取");
                    mgr.ForceUnload("enc_p955");
                }

                bool tamperDone = false;
                AssetBundleInfo tamperedInfo = null;
                mgr.Load("enc_p955_tampered", i => { tamperedInfo = i; tamperDone = true; });

                yield return WaitUntil(() => tamperDone, 20f);

                AsyncCheck(tamperDone, "篡改包加载回调已返回");
                AsyncCheck(tamperedInfo == null, "篡改包被拒绝加载（返回 null）");
                AsyncCheck(!mgr.IsLoaded("enc_p955_tampered"), "篡改包未进入已加载表");
                mgr.ForceUnload("enc_p955_tampered");
            }
            finally
            {
                mgr.EncryptedBundles = oldEncrypted;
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

        private static Texture2D MakeTexture(string name)
        {
            var tex = new Texture2D(4, 4);
            tex.name = name;
            _tempObjects.Add(tex);
            return tex;
        }

        private static AnimationClip MakeClip(string name, float length)
        {
            var clip = new AnimationClip { name = name, legacy = false };
            clip.SetCurve("", typeof(Transform), "localPosition.x",
                          AnimationCurve.Linear(0f, 0f, length, 1f));
            _tempObjects.Add(clip);
            return clip;
        }

        private static bool BytesEqual(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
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
