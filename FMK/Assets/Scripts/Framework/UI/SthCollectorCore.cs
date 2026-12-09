using System;
using System.Collections.Generic;
using UnityEngine;

namespace NewFramework.UI
{
    /// <summary>
    /// 飞散粒子（对应原版 src/XSth.cs，P10-G4c）。
    /// 原版持有 GameObject 并直接读写 transform.localPosition；此处改为纯数据 Position，
    /// 由 <see cref="XSthCollector"/> 组件负责同步到 GameObject。
    /// </summary>
    public sealed class SthParticle
    {
        public enum SthState
        {
            Idle,
            DirectionAdjusting,
            FlameOut,
        }

        public Vector3 Position;
        public Vector3 Speed;
        public float MinIdleSpeed;
        public Vector3 Acceleration;
        public float Time;
        public float DelayTime;
        public float StartFindDesTime;
        public Vector3 Des;
        public SthState State;

        private bool _enabled;

        /// <summary>启用开关（原版 bEnable：置位时清加速度并回 IDLE）。</summary>
        public bool Enabled
        {
            get { return _enabled; }
            set
            {
                _enabled = value;
                Acceleration = Vector3.zero;
                State = SthState.Idle;
            }
        }

        /// <summary>
        /// 推进一帧（原版 XSth.Update）。返回 false 表示本帧到达目的地（应触发到达事件）。
        /// 未启用时返回 false 且不移动（调用方按 Enabled 判定是否计到达）。
        /// </summary>
        public bool Update(float t)
        {
            if (!_enabled) return false;

            if (DelayTime > 0f)
            {
                DelayTime -= t;
                if (DelayTime > 0f) return true;
                t = -DelayTime; // 延迟溢出部分并入本帧
            }

            Time += t;
            Vector3 speed = Speed + Acceleration * t;
            Vector3 localPosition = Position;

            if (State == SthState.Idle)
            {
                if (speed.x * Speed.x + speed.y * Speed.y <= 0f)
                    speed = Speed.normalized * MinIdleSpeed; // 反向 → 回退最低怠速
                if (Time > StartFindDesTime)
                    State = SthState.DirectionAdjusting;
            }

            if (State == SthState.DirectionAdjusting)
            {
                Vector3 toDes = Des - localPosition;
                float num = Speed.x * toDes.y - Speed.y * toDes.x;
                float num2 = toDes.x * speed.y - toDes.y * speed.x;
                if (num * num2 > 0f)
                {
                    speed = speed.magnitude * toDes.normalized; // 朝向目的地
                    State = SthState.FlameOut;
                }
            }

            Speed = speed;
            Vector3 next = localPosition + Speed * t;
            if ((next - localPosition).sqrMagnitude >= (Des - localPosition).sqrMagnitude)
            {
                Enabled = false; // 到达
                return false;
            }

            Position = next;
            return true;
        }
    }

    /// <summary>
    /// 飞散收集器核心（对应原版 src/XSthCollector.cs 的逻辑部分，P10-G4c）。
    ///
    /// 语义与原版一致：
    ///   - Emit：Count 个粒子按 EmitInterval 递增延迟发射，初速为 [MinEmitSpeed, MaxEmitSpeed]
    ///     沿「Des-Src」方向做 EmitDegreeRange 度扇形随机偏转；
    ///   - 每帧 Step：推进各粒子（延迟→IDLE 回拉→方向调整→FLAME_OUT 冲向目的地→到达），
    ///     并在延迟结束后按状态施加加速度（Src 回拉 / Des 吸引 / 侧向调整）；
    ///   - 全部粒子结束即收集完成。
    /// 随机数经 <see cref="RandomFloat"/> 注入，便于单测确定性。
    /// </summary>
    public sealed class SthCollectorCore
    {
        public Vector3 Src;
        public Vector3 Des;
        public int Count = 15;
        public float EmitInterval = 0.01f;
        public int EmitDegreeRange = 300;
        public float MinEmitSpeed = 1900f;
        public float MaxEmitSpeed = 2100f;
        public float SrcAcceleration = 20000f;
        public float DesAcceleration = 8000f;
        public float SthAcceleration = 10000f;
        public float MinStartFindDesTime = 0.3f;
        public float MaxStartFindDesTime = 0.6f;
        public float MinIdleSpeed = 30f;

        /// <summary>随机源（原版 XCommon.RandomFloat(min,max)）。默认 UnityEngine.Random。</summary>
        public Func<float, float, float> RandomFloat = (min, max) => UnityEngine.Random.Range(min, max);

        public readonly List<SthParticle> Particles = new List<SthParticle>();

        /// <summary>是否还有活跃粒子。</summary>
        public bool AnyActive
        {
            get
            {
                for (int i = 0; i < Particles.Count; i++)
                    if (Particles[i].Enabled) return true;
                return false;
            }
        }

        /// <summary>按 Src/Des 计算发射方向（XY 平面，与原版一致）。</summary>
        public Vector3 Direction
        {
            get
            {
                Vector3 dir = Des - Src;
                return dir.sqrMagnitude > 0f ? dir.normalized : Vector3.zero;
            }
        }

        /// <summary>确保粒子池容量（原版按模板列表长度生成）。</summary>
        public void EnsureCount(int count)
        {
            while (Particles.Count < count) Particles.Add(new SthParticle());
            while (Particles.Count > count) Particles.RemoveAt(Particles.Count - 1);
        }

        /// <summary>发射（原版 Emit）：重置全部粒子并按间隔错开延迟。</summary>
        public void Emit()
        {
            Vector3 dir = Direction;
            float accumulated = 0f;
            for (int i = 0; i < Particles.Count; i++)
            {
                SthParticle p = Particles[i];
                p.DelayTime = accumulated;
                p.Speed = RandomFloat(MinEmitSpeed, MaxEmitSpeed) * RandEmitDir(dir);
                p.StartFindDesTime = RandomFloat(MinStartFindDesTime, MaxStartFindDesTime);
                p.Time = 0f;
                p.MinIdleSpeed = MinIdleSpeed;
                p.Position = Src;
                p.Des = Des;
                p.Enabled = true;
                accumulated += EmitInterval;
            }
        }

        /// <summary>
        /// 推进一帧（原版 XSthCollector.Update）。arrived 用于收集本帧到达的粒子下标。
        /// 返回本帧结束后是否仍有活跃粒子。
        /// </summary>
        public bool Step(float deltaTime, List<int> arrived = null)
        {
            for (int i = 0; i < Particles.Count; i++)
            {
                SthParticle p = Particles[i];
                if (!p.Enabled) continue;

                if (!p.Update(deltaTime))
                {
                    arrived?.Add(i); // 本帧到达
                }
                if (p.DelayTime <= 0f)
                {
                    p.Acceleration = GetAcceleration(p, deltaTime);
                }
            }
            return AnyActive;
        }

        /// <summary>按粒子状态取加速度（原版 _GetAcceleration）。</summary>
        public Vector3 GetAcceleration(SthParticle sth, float t)
        {
            Vector3 position = sth.Position;
            Vector3 acc = Vector3.zero;
            Vector3 toDes = (Des - position).normalized;

            if (sth.State == SthParticle.SthState.FlameOut)
                acc += toDes * DesAcceleration;

            if (sth.State == SthParticle.SthState.Idle)
                acc += (Src - position).normalized * SrcAcceleration;

            if (sth.State == SthParticle.SthState.DirectionAdjusting)
            {
                float num = toDes.x * sth.Speed.y - toDes.y * sth.Speed.x;
                Vector3 side = new Vector3(-sth.Speed.y, sth.Speed.x, sth.Speed.z);
                if ((side.x * sth.Speed.y - side.y * sth.Speed.x) * num < 0f)
                {
                    side.x = -side.x;
                    side.y = -side.y;
                }
                acc += side.normalized * SthAcceleration;
            }

            return acc;
        }

        private Vector3 RandEmitDir(Vector3 direction)
        {
            float range = EmitDegreeRange * 0.0174532924f;
            float angle = RandomFloat(-range / 2f, range / 2f);
            float sin = Mathf.Sin(angle);
            float cos = Mathf.Cos(angle);
            Vector3 dir = direction;
            dir.x = direction.x * cos - direction.y * sin;
            dir.y = direction.x * sin + direction.y * cos;
            return dir;
        }
    }
}
