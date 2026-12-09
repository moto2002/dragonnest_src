using System;
using UnityEngine;
using NewFramework.Audio;
using NewFramework.Core;
using NewFramework.Effect;

namespace NewFramework.CutScene
{
    /// <summary>
    /// 过场播放服务（原版 XCutSceneMgr 的框架化实现）。
    ///
    /// 职责：
    ///   1. 按时间线推进，触发到点事件（Audio/Fx 内置处理，其它类型通过 OnEvent 交给业务）；
    ///   2. 支持 Skip（跳过并可选补触发剩余逻辑事件）、Stop；
    ///   3. AutoEnd：到达 Length 自动完成，回调 onDone(true)。
    ///
    /// 更新走 TickManager（游戏暂停时不推进，符合过场表现需求）。
    /// </summary>
    public sealed class CutSceneService : Singleton<CutSceneService>
    {
        public bool IsPlaying { get; private set; }
        public float Time { get; private set; }
        public CutSceneTimeline Current { get; private set; }

        public float Progress => Current == null || Current.Length <= 0f
            ? 0f
            : Mathf.Clamp01(Time / Current.Length);

        /// <summary>每个事件触发时通知（包含 Audio/Fx，便于业务做额外表现）。</summary>
        public event Action<CutSceneEvent> OnEvent;

        /// <summary>播放结束（true=正常完成或跳过，false=被 Stop 中断）。</summary>
        public event Action<bool> OnFinished;

        private int _nextIndex;
        private Action<bool> _callback;
        private uint _tickId;

        // ============================================================
        //  播放控制
        // ============================================================

        public bool Play(CutSceneTimeline timeline, Action<bool> onDone = null)
        {
            if (timeline == null) return false;
            if (IsPlaying) Finish(false);

            timeline.Sort();
            Current = timeline;
            Time = 0f;
            _nextIndex = 0;
            _callback = onDone;
            IsPlaying = true;

            if (_tickId == 0) _tickId = TickManager.singleton.Register(Tick);
            XDebug.singleton.AddLog("[CutScene] Play: ", timeline.Name, " len=", timeline.Length.ToString("F2"));
            return true;
        }

        /// <summary>
        /// 跳过。fireRemaining=true 时补触发剩余事件（保证剧情状态/UI 不错乱），
        /// false 时只结束表现。
        /// </summary>
        public void Skip(bool fireRemaining = true)
        {
            if (!IsPlaying || Current == null) return;

            if (fireRemaining)
            {
                while (_nextIndex < Current.Events.Count) Fire(Current.Events[_nextIndex++]);
            }
            else
            {
                _nextIndex = Current.Events.Count;
            }

            Time = Current.Length;
            Finish(true);
        }

        /// <summary>中断（不补事件），回调 onDone(false)。</summary>
        public void Stop()
        {
            if (IsPlaying) Finish(false);
        }

        public void Shutdown()
        {
            Stop();
            OnEvent = null;
            OnFinished = null;
        }

        // ============================================================
        //  推进
        // ============================================================

        private void Tick(float deltaTime)
        {
            if (!IsPlaying || Current == null) return;

            Time += deltaTime;

            while (_nextIndex < Current.Events.Count && Current.Events[_nextIndex].At <= Time)
                Fire(Current.Events[_nextIndex++]);

            if (Current.AutoEnd && Time >= Current.Length) Finish(true);
        }

        private void Fire(CutSceneEvent e)
        {
            switch (e.Type)
            {
                case CutSceneEventType.Audio:
                    AudioService.singleton.PlayOneShot2D(e.Key);
                    break;

                case CutSceneEventType.Fx:
                    FxService.singleton.PlayAt(e.Key, ParsePosition(e.Param));
                    break;
            }

            OnEvent?.Invoke(e);
        }

        private void Finish(bool completed)
        {
            IsPlaying = false;
            if (_tickId != 0)
            {
                TickManager.singleton.Unregister(_tickId);
                _tickId = 0;
            }

            Action<bool> cb = _callback;
            Action<bool> finished = OnFinished;
            _callback = null;
            Current = null;

            XDebug.singleton.AddLog("[CutScene] Finish completed=", completed.ToString());
            finished?.Invoke(completed);
            cb?.Invoke(completed);
        }

        private static Vector3 ParsePosition(string param)
        {
            if (string.IsNullOrEmpty(param)) return Vector3.zero;

            string[] parts = param.Split(',');
            if (parts.Length < 3) return Vector3.zero;

            float.TryParse(parts[0], out float x);
            float.TryParse(parts[1], out float y);
            float.TryParse(parts[2], out float z);
            return new Vector3(x, y, z);
        }
    }
}
