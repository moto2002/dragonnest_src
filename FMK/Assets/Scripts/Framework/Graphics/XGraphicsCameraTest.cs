using UnityEngine;
using UnityEngine.Rendering;
using NewFramework.Core;
using NewFramework.CameraSystem;

namespace NewFramework.Graphics
{
    /// <summary>
    /// P9-5.4 画质 / 后处理 / 相机运动空间自测。
    ///
    /// 调用方式：Editor Play 中用 execute_code 调
    ///   NewFramework.Graphics.XGraphicsCameraTest.RunAll()
    /// 覆盖：三档画质映射（质量等级/阴影/渲染缩放）、Bloom/DOF 开关、
    ///       越界档位归并、World/Self/Camera 三种运动空间、ApplyNow、空目标降级。
    /// </summary>
    public static class XGraphicsCameraTest
    {
        private static int _pass;
        private static int _total;
        private static readonly System.Collections.Generic.List<string> _failures =
            new System.Collections.Generic.List<string>();

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            _failures.Clear();

            int oldQuality = QualitySettings.GetQualityLevel();
            float oldShadowDistance = QualitySettings.shadowDistance;

            GameObject cameraGo = new GameObject("P954_TestCamera");
            UnityEngine.Camera camera = cameraGo.AddComponent<UnityEngine.Camera>();
            camera.enabled = false;
            XPostProcessEffect post = cameraGo.AddComponent<XPostProcessEffect>();

            GameObject targetGo = new GameObject("P954_TestTarget");
            GameObject rigGo = new GameObject("P954_TestRig");
            XCameraFollowRig rig = rigGo.AddComponent<XCameraFollowRig>();
            rig.LogOnModeChange = false;
            rig.TargetCamera = rigGo.AddComponent<UnityEngine.Camera>();
            rig.TargetCamera.enabled = false;

            try
            {
                TestShader(post);
                TestQualityLevels(post);
                TestCameraSpaces(rig, targetGo.transform);
                TestApplyNow(rig, targetGo.transform);
                TestNullTarget(rig);
            }
            finally
            {
                QualitySettings.SetQualityLevel(oldQuality, true);
                QualitySettings.shadowDistance = oldShadowDistance;

                UnityEngine.Object.DestroyImmediate(rigGo);
                UnityEngine.Object.DestroyImmediate(targetGo);
                UnityEngine.Object.DestroyImmediate(cameraGo);
            }

            bool ok = _pass == _total;
            string summary = "[P9-5.4] 画质/相机测试 " + (ok ? "PASS " : "FAIL ") + _pass + "/" + _total;
            XDebug.singleton.AddLog(summary);
            for (int i = 0; i < _failures.Count; i++)
                XDebug.singleton.AddErrorLog("[P9-5.4] 失败: " + _failures[i]);
            return summary;
        }

        // ============================================================
        //  画质 / 后处理
        // ============================================================

        private static void TestShader(XPostProcessEffect post)
        {
            Check(post != null, "后处理组件已挂载");
            Check(post.HasShader, "后处理 Shader 加载成功");
        }

        private static void TestQualityLevels(XPostProcessEffect post)
        {
            XQualityService svc = XQualityService.Instance;

            svc.SetQualityLevel(0); // 低
            Check(svc.Current == EffectsQuality.Fast, "level 0 → Fast");
            Check(!post.BloomEnabled && !post.DofEnabled, "低档关闭 Bloom 与 DOF");
            Check(Near(svc.RenderScale, 0.75f), "低档渲染缩放 0.75");
            Check(IsQuality("Low"), "低档映射 QualityLevel=Low");
            Check(QualitySettings.shadows == ShadowQuality.Disable, "低档阴影已关闭");
            Check(Near(QualitySettings.shadowDistance, 20f), "低档阴影距离 20");

            svc.SetQualityLevel(1); // 中
            Check(svc.Current == EffectsQuality.Normal, "level 1 → Normal");
            Check(post.BloomEnabled && !post.DofEnabled, "中档仅开 Bloom");
            Check(Near(svc.RenderScale, 0.9f), "中档渲染缩放 0.90");
            Check(IsQuality("Medium"), "中档映射 QualityLevel=Medium");
            Check(Near(QualitySettings.shadowDistance, 35f), "中档阴影距离 35");

            svc.SetQualityLevel(2); // 高
            Check(svc.Current == EffectsQuality.High, "level 2 → High");
            Check(post.BloomEnabled && post.DofEnabled, "高档开启 Bloom + DOF");
            Check(Near(svc.RenderScale, 1f), "高档渲染缩放 1.00");
            Check(IsQuality("High"), "高档映射 QualityLevel=High");
            Check(Near(QualitySettings.shadowDistance, 60f), "高档阴影距离 60");

            svc.SetQualityLevel(9);
            Check(svc.Current == EffectsQuality.High, "越界高档归并为 High");

            svc.SetQualityLevel(-1);
            Check(svc.Current == EffectsQuality.Fast, "越界低档归并为 Fast");
        }

        // ============================================================
        //  相机运动空间
        // ============================================================

        private static void TestCameraSpaces(XCameraFollowRig rig, Transform target)
        {
            target.position = new Vector3(10f, 2f, 0f);
            target.rotation = Quaternion.Euler(0f, 90f, 0f);
            rig.Target = target;

            rig.Space = XCameraMotionSpace.World;
            rig.WorldOffset = new Vector3(0f, 2f, -5f);
            Check(Near(rig.CalculateDesiredPosition(), new Vector3(10f, 4f, -5f)),
                  "World 模式偏移不随目标旋转");

            rig.Space = XCameraMotionSpace.Self;
            rig.SelfOffset = new Vector3(0f, 2f, -5f);
            Check(Near(rig.CalculateDesiredPosition(), new Vector3(5f, 4f, 0f)),
                  "Self 模式偏移随目标旋转 90°");

            rig.Space = XCameraMotionSpace.Camera;
            rig.Distance = 5f;
            rig.Height = 2f;
            rig.Yaw = 0f;
            rig.Pitch = 0f;
            Check(Near(rig.CalculateDesiredPosition(), new Vector3(10f, 4f, -5f)),
                  "Camera 模式 Yaw=0 位于目标后方");

            rig.Yaw = 90f;
            Check(Near(rig.CalculateDesiredPosition(), new Vector3(5f, 4f, 0f)),
                  "Camera 模式 Yaw=90 环绕到侧面");
        }

        private static void TestApplyNow(XCameraFollowRig rig, Transform target)
        {
            rig.Target = target;
            rig.Space = XCameraMotionSpace.World;
            rig.WorldOffset = new Vector3(0f, 3f, -6f);
            rig.LookAtHeight = 1f;

            Vector3 expected = target.position + rig.WorldOffset;
            rig.ApplyNow();

            Check(Near(rig.TargetCamera.transform.position, expected), "ApplyNow 相机立即到位");

            Vector3 lookAt = target.position + Vector3.up * rig.LookAtHeight;
            Vector3 forward = rig.TargetCamera.transform.forward;
            Vector3 toTarget = (lookAt - expected).normalized;
            Check(Vector3.Dot(forward, toTarget) > 0.999f, "ApplyNow 相机朝向注视点");
        }

        private static void TestNullTarget(XCameraFollowRig rig)
        {
            rig.Target = null;
            bool threw = false;
            try
            {
                rig.ApplyNow();
                Vector3 pos = rig.CalculateDesiredPosition();
                Check(SingleFinite(pos), "空目标时位置为有限值（降级不崩溃）");
            }
            catch (System.Exception)
            {
                threw = true;
            }

            Check(!threw, "空目标 ApplyNow 不抛异常");
        }

        // ============================================================
        //  工具
        // ============================================================

        private static bool IsQuality(string name)
        {
            int index = QualitySettings.GetQualityLevel();
            string[] names = QualitySettings.names;
            return index >= 0 && index < names.Length
                   && string.Equals(names[index], name, System.StringComparison.OrdinalIgnoreCase);
        }

        private static bool SingleFinite(Vector3 v)
        {
            return !float.IsNaN(v.x) && !float.IsInfinity(v.x)
                   && !float.IsNaN(v.y) && !float.IsInfinity(v.y)
                   && !float.IsNaN(v.z) && !float.IsInfinity(v.z);
        }

        private static bool Near(Vector3 a, Vector3 b)
        {
            return Vector3.Distance(a, b) < 0.01f;
        }

        private static bool Near(float a, float b)
        {
            return Mathf.Abs(a - b) < 0.001f;
        }

        private static void Check(bool condition, string label)
        {
            _total++;
            if (condition)
            {
                _pass++;
                XDebug.singleton.AddLog("[P9-5.4] PASS " + label);
            }
            else
            {
                _failures.Add(label);
                XDebug.singleton.AddErrorLog("[P9-5.4] FAIL " + label);
            }
        }
    }
}
