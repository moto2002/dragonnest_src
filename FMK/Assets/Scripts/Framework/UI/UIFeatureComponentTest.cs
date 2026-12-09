using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace NewFramework.UI
{
    /// <summary>
    /// P10-G4：UI 特色组件三件（雷达图 / 点迹 / 收集器）纯逻辑自测。
    /// 覆盖 RadarMapGeometry、PointTrailBuffer、SthParticle、SthCollectorCore。
    /// 调用：NewFramework.UI.UIFeatureComponentTest.RunAll()
    /// </summary>
    public static class UIFeatureComponentTest
    {
        private static int _pass;
        private static int _total;
        private static readonly StringBuilder Fails = new StringBuilder();

        private static void Check(bool cond, string label)
        {
            _total++;
            if (cond) _pass++;
            else Fails.AppendLine("FAIL: " + label);
        }

        private static bool Near(float a, float b, float eps = 1e-3f)
        {
            return Mathf.Abs(a - b) <= eps;
        }

        private static bool Near(Vector3 a, Vector3 b, float eps = 1e-3f)
        {
            return Near(a.x, b.x, eps) && Near(a.y, b.y, eps) && Near(a.z, b.z, eps);
        }

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            Fails.Length = 0;

            // G4a 雷达图几何
            TestRadarBase();
            TestRadarApplySite();
            TestRadarUnknownPos();
            TestRadarApplyValues();

            // G4b 点迹缓冲
            TestTrailFirstPoint();
            TestTrailMidPoint();
            TestTrailNoMidPoint();
            TestTrailNewQueue();
            TestTrailAging();
            TestTrailClear();

            // G4c 收集器
            TestSthDelay();
            TestSthIdleReverse();
            TestSthFlameOut();
            TestSthArrival();
            TestCoreEmit();
            TestCoreFanDirection();
            TestCoreStepArrived();
            TestCoreEnsureCount();

            string result = "[P10-G4] UI 特色组件测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }

        // ============================================================
        //  G4a 雷达图
        // ============================================================

        private static void TestRadarBase()
        {
            Vector3[] v = RadarMapGeometry.CreateBaseVertices();
            Check(v.Length == 4, "雷达图 4 顶点");
            Check(v[0] == Vector3.zero && v[3] == new Vector3(1f, 1f, 0f), "雷达图基础顶点 (0,0)-(1,1)");

            Vector2[] uv = RadarMapGeometry.CreateBaseUv();
            Check(uv.Length == 4 && uv[0] == Vector2.zero && uv[3] == Vector2.one, "雷达图 UV 四角");

            int[] tris = RadarMapGeometry.CreateTriangles();
            Check(tris.Length == 6 && tris[0] == 0 && tris[1] == 1 && tris[2] == 2
                  && tris[3] == 1 && tris[4] == 3 && tris[5] == 2, "雷达图三角面序");
        }

        private static void TestRadarApplySite()
        {
            Vector3[] v = RadarMapGeometry.CreateBaseVertices();
            // value 先乘 0.25：value=4 → 1
            Check(RadarMapGeometry.ApplySite(v, 0, 4f), "ApplySite 下角命中");
            Check(Near(v[0], new Vector3(-0.75f, -0.75f, 0f)), "下角 (0.25-value, 0.25-value)");

            Check(RadarMapGeometry.ApplySite(v, 1, 4f), "ApplySite 右角命中");
            Check(Near(v[1], new Vector3(1.75f, -0.75f, 0f)), "右角 (0.75+value, 0.25-value)");

            Check(RadarMapGeometry.ApplySite(v, 2, 0f), "ApplySite 左角命中");
            Check(Near(v[2], new Vector3(0.25f, 0.75f, 0f)), "左角 value=0 保持");

            Check(RadarMapGeometry.ApplySite(v, 3, 4f), "ApplySite 上角命中");
            Check(Near(v[3], new Vector3(1.75f, 1.75f, 0f)), "上角 (0.75+value, 0.75+value)");
        }

        private static void TestRadarUnknownPos()
        {
            Vector3[] v = RadarMapGeometry.CreateBaseVertices();
            Check(!RadarMapGeometry.ApplySite(v, 4, 1f), "ApplySite 未知角位返回 false");
            Check(Near(v[0], Vector3.zero) && Near(v[3], new Vector3(1f, 1f, 0f)), "未知角位不修改顶点");
            Check(!RadarMapGeometry.ApplySite(null, 0, 1f), "ApplySite 空顶点返回 false");

            RadarMapGeometry.ApplyValues(v, null); // 不抛异常即可
            Check(true, "ApplyValues 空值安全");
        }

        private static void TestRadarApplyValues()
        {
            Vector3[] v = RadarMapGeometry.CreateBaseVertices();
            // 顺序 下/右/左/上
            RadarMapGeometry.ApplyValues(v, new[] { 0f, 4f, 4f, 0f });
            Check(Near(v[0], new Vector3(0.25f, 0.25f, 0f)), "ApplyValues 下角");
            Check(Near(v[1], new Vector3(1.75f, -0.75f, 0f)), "ApplyValues 右角");
            Check(Near(v[2], new Vector3(-0.75f, 1.75f, 0f)), "ApplyValues 左角");
            Check(Near(v[3], new Vector3(0.75f, 0.75f, 0f)), "ApplyValues 上角");
        }

        // ============================================================
        //  G4b 点迹缓冲
        // ============================================================

        private static void TestTrailFirstPoint()
        {
            var buf = new PointTrailBuffer();
            buf.AddPoint(new Vector3(0f, 0f, 0f), 0f);
            Check(buf.Queues.Count == 1, "首点创建 1 个队列");
            Check(buf.Queues[0].Count == 1, "首点入队 1 个");
            Check(buf.HasPoints, "首点后 HasPoints");
            Check(buf.Queues[0].Peek().MainPoint, "首点为主点");
        }

        private static void TestTrailMidPoint()
        {
            var buf = new PointTrailBuffer();
            buf.AddPoint(new Vector3(0f, 0f, 0f), 0f);
            buf.AddPoint(new Vector3(10f, 0f, 0f), 1f);
            Check(buf.Queues[0].Count == 3, "距离 10 插入中点（3 点）");

            PointTrailBuffer.KeyPoint[] pts = buf.Queues[0].ToArray();
            Check(!pts[1].MainPoint, "中点非主点");
            Check(Near(pts[1].Point, new Vector3(5f, 0f, 0f)), "中点位置取均值");
            Check(Near(pts[1].EnqueueTime, 0.5f), "中点时间取均值");
        }

        private static void TestTrailNoMidPoint()
        {
            var buf = new PointTrailBuffer();
            buf.AddPoint(new Vector3(0f, 0f, 0f), 0f);
            buf.AddPoint(new Vector3(0.5f, 0f, 0f), 0.1f);
            Check(buf.Queues[0].Count == 2, "距离 ≤1 不插中点");

            var buf2 = new PointTrailBuffer();
            buf2.AddPoint(new Vector3(0f, 0f, 0f), 0f);
            buf2.AddPoint(new Vector3(60f, 0f, 0f), 0.1f);
            Check(buf2.Queues[0].Count == 2, "距离 ≥50 不插中点");
        }

        private static void TestTrailNewQueue()
        {
            var buf = new PointTrailBuffer();
            buf.AddPoint(new Vector3(0f, 0f, 0f), 0f);
            buf.AddPoint(new Vector3(10f, 0f, 0f), 0.1f);
            buf.SetNewQueue();
            buf.AddPoint(new Vector3(10f, 0f, 0f), 0.2f);

            Check(buf.Queues.Count == 2, "SetNewQueue 后开启第二队列");
            Check(buf.Queues[0].Count == 3, "旧队列保留 3 点");
            Check(buf.Queues[1].Count == 1, "新队列仅 1 点（不跨队列插中点）");
        }

        private static void TestTrailAging()
        {
            var buf = new PointTrailBuffer { PointTime = 1f };
            buf.AddPoint(new Vector3(0f, 0f, 0f), 0f);
            buf.AddPoint(new Vector3(10f, 0f, 0f), 10f);
            // 队列共 3 点（0 / 中点 / 10）

            buf.Update(10.5f); // 0 与中点（时间 5）均过期 → 仅剩 10
            Check(buf.Queues[0].Count == 1, "过期点被裁剪");
            Check(Near(buf.Queues[0].Peek().Point, new Vector3(10f, 0f, 0f)), "剩余最后一点");

            var buf2 = new PointTrailBuffer { PointTime = 10f };
            buf2.AddPoint(new Vector3(0f, 0f, 0f), 0f);
            buf2.AddPoint(new Vector3(30f, 0f, 0f), 0f); // 距离 30 插中点
            buf2.AddPoint(new Vector3(60f, 0f, 0f), 0f); // 距离 30 插中点
            buf2.Update(0f);
            PointTrailBuffer.KeyPoint[] pts = buf2.Queues[0].ToArray();
            Check(pts.Length == 5, "3 主点 + 2 中点 = 5");
            bool sizesOk = true;
            for (int i = 0; i < pts.Length; i++)
                if (!Near(pts[i].Size, (float)(i + 1) / pts.Length)) sizesOk = false;
            Check(sizesOk, "尺寸归一化 (index+1)/count");
        }

        private static void TestTrailClear()
        {
            var buf = new PointTrailBuffer();
            buf.AddPoint(new Vector3(0f, 0f, 0f), 0f);
            buf.AddPoint(new Vector3(10f, 0f, 0f), 0.1f);
            buf.Clear();
            Check(!buf.HasPoints, "Clear 后无存活点");
            Check(buf.Queues[0].Count == 0, "Clear 清空队列");
        }

        // ============================================================
        //  G4c 粒子
        // ============================================================

        private static void TestSthDelay()
        {
            var p = new SthParticle
            {
                Position = Vector3.zero,
                Des = new Vector3(1000f, 0f, 0f),
                StartFindDesTime = 999f,
                MinIdleSpeed = 30f,
                DelayTime = 0.1f,
                Speed = new Vector3(100f, 0f, 0f),
            };
            p.Enabled = true;

            Check(p.Update(0.05f), "延迟未结束返回 true");
            Check(Near(p.DelayTime, 0.05f), "延迟递减");
            Check(Near(p.Position, Vector3.zero), "延迟中不移动");
        }

        private static void TestSthIdleReverse()
        {
            var p = new SthParticle
            {
                Position = Vector3.zero,
                Des = new Vector3(100000f, 0f, 0f),
                StartFindDesTime = 999f,
                MinIdleSpeed = 30f,
                Speed = new Vector3(1f, 0f, 0f),
            };
            p.Enabled = true;
            p.Acceleration = new Vector3(-20000f, 0f, 0f); // Enabled 置位会清加速度，须在其后设置

            p.Update(0.001f); // speed.x 反向后应回退到 MinIdleSpeed
            Check(Near(p.Speed.x, 30f), "Idle 反向回退到 MinIdleSpeed");
            Check(p.Enabled, "未到达仍启用");
        }

        private static void TestSthFlameOut()
        {
            var p = new SthParticle
            {
                Position = Vector3.zero,
                Des = new Vector3(0f, 10000f, 0f),
                StartFindDesTime = 0f,
                MinIdleSpeed = 30f,
                Speed = new Vector3(100f, 0f, 0f),
            };
            p.Enabled = true;
            p.Acceleration = new Vector3(-1000f, 0f, 0f); // Enabled 置位会清加速度，须在其后设置
            p.State = SthParticle.SthState.DirectionAdjusting; // 跳过 Idle 反向守卫

            p.Update(0.5f);
            Check(p.State == SthParticle.SthState.FlameOut, "方向调整后进入 FlameOut");
            Check(Near(p.Speed, new Vector3(0f, 400f, 0f)), "FlameOut 速度朝向目的地");
        }

        private static void TestSthArrival()
        {
            var p = new SthParticle
            {
                Position = Vector3.zero,
                Des = new Vector3(0f, 1f, 0f),
                StartFindDesTime = 999f,
                MinIdleSpeed = 30f,
                Speed = new Vector3(0f, 100f, 0f),
            };
            p.Enabled = true;

            Check(!p.Update(0.02f), "到达当帧返回 false");
            Check(!p.Enabled, "到达后禁用");
            Check(Near(p.Position, Vector3.zero), "到达后不再移动");
        }

        // ============================================================
        //  G4c 收集器核心
        // ============================================================

        private static void TestCoreEmit()
        {
            var core = new SthCollectorCore
            {
                Src = Vector3.zero,
                Des = new Vector3(100f, 0f, 0f),
                EmitInterval = 0.01f,
            };
            core.RandomFloat = (min, max) => (min + max) * 0.5f; // 角度 0、速度取中值
            core.EnsureCount(3);
            core.Emit();

            Check(core.Particles.Count == 3, "Emit 生成 3 粒子");
            Check(Near(core.Particles[0].DelayTime, 0f), "第 0 粒子延迟 0");
            Check(Near(core.Particles[1].DelayTime, 0.01f), "第 1 粒子延迟 EmitInterval");
            Check(Near(core.Particles[2].DelayTime, 0.02f), "第 2 粒子延迟 2×EmitInterval");
            Check(Near(core.Particles[0].Position, Vector3.zero), "粒子起点 = Src");
            Check(core.Particles[0].Enabled, "发射后启用");
            // 角度 0 → 方向沿 +x，速度取中值 2000
            Check(Near(core.Particles[0].Speed, new Vector3(2000f, 0f, 0f)), "扇形角度 0 速度沿 Des 方向");
            Check(core.AnyActive, "发射后存在活跃粒子");
        }

        private static void TestCoreFanDirection()
        {
            var core = new SthCollectorCore
            {
                Src = Vector3.zero,
                Des = new Vector3(100f, 0f, 0f),
                EmitDegreeRange = 90,
                MinEmitSpeed = 100f,
                MaxEmitSpeed = 200f,
            };
            core.RandomFloat = (min, max) => max; // 角度取上界 +45°，速度取上界 200
            core.EnsureCount(1);
            core.Emit();

            Vector3 s = core.Particles[0].Speed;
            float d = 200f * 0.70710678f;
            Check(Near(s.x, d), "扇形偏转后 x = 200*cos45");
            Check(Near(s.y, d), "扇形偏转后 y = 200*sin45");
            Check(Near(core.Particles[0].StartFindDesTime, 0.6f), "找目标时间取随机上界");
        }

        private static void TestCoreStepArrived()
        {
            var core = new SthCollectorCore { Src = Vector3.zero };
            core.EnsureCount(2);
            for (int i = 0; i < 2; i++)
            {
                SthParticle p = core.Particles[i];
                p.Position = Vector3.zero;
                p.Des = i == 0 ? new Vector3(10f, 0f, 0f) : new Vector3(0f, 10f, 0f);
                p.Speed = i == 0 ? new Vector3(100f, 0f, 0f) : new Vector3(0f, 100f, 0f);
                p.StartFindDesTime = 999f;
                p.MinIdleSpeed = 30f;
                p.DelayTime = 0f;
                p.Enabled = true;
            }

            var arrived = new List<int>();
            bool active = core.Step(0.2f, arrived);

            Check(arrived.Count == 2 && arrived.Contains(0) && arrived.Contains(1), "Step 收集全部到达下标");
            Check(!active, "全部到达后 AnyActive=false");
            Check(!core.Particles[0].Enabled && !core.Particles[1].Enabled, "到达粒子已禁用");
        }

        private static void TestCoreEnsureCount()
        {
            var core = new SthCollectorCore();
            core.EnsureCount(5);
            Check(core.Particles.Count == 5, "EnsureCount 扩容");
            core.EnsureCount(2);
            Check(core.Particles.Count == 2, "EnsureCount 裁剪");
        }
    }
}
