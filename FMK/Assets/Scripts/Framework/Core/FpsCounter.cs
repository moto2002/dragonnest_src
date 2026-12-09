using System;

namespace NewFramework.Core
{
    /// <summary>
    /// 帧率 / 帧耗时 / 托管内存采样（性能观测基建）。
    /// 每帧由 GameShell 调 Update(deltaTime)，HUD 或日志直接读属性，避免各处重复统计。
    ///
    /// 采样窗口：
    ///   Fps / FrameMs   —— 0.5 秒窗口，反映瞬时表现；
    ///   AvgFrameMs      —— 5 秒窗口，反映稳定性能；
    ///   ManagedMemory   —— 与 Fps 同窗口刷新，GC.GetTotalMemory(false)。
    /// </summary>
    public sealed class FpsCounter : Singleton<FpsCounter>
    {
        private const float ShortWindow = 0.5f;
        private const float LongWindow = 5f;

        private float _shortAccum;
        private int _shortFrames;
        private float _longAccum;
        private int _longFrames;

        /// <summary>瞬时帧率（0.5s 窗口）。</summary>
        public float Fps { get; private set; }

        /// <summary>瞬时平均帧耗时（毫秒）。</summary>
        public float FrameMs { get; private set; }

        /// <summary>长期平均帧耗时（毫秒，5s 窗口）。</summary>
        public float AvgFrameMs { get; private set; }

        /// <summary>采样窗口内最低帧率。</summary>
        public float MinFps { get; private set; } = float.MaxValue;

        /// <summary>托管堆大小（字节，GC.GetTotalMemory(false)）。</summary>
        public long ManagedMemory { get; private set; }

        public void Update(float deltaTime)
        {
            if (deltaTime <= 0f) return;

            _shortFrames++;
            _shortAccum += deltaTime;
            _longFrames++;
            _longAccum += deltaTime;

            if (_shortAccum >= ShortWindow)
            {
                Fps = _shortFrames / _shortAccum;
                FrameMs = 1000f * _shortAccum / _shortFrames;
                if (Fps < MinFps) MinFps = Fps;
                ManagedMemory = GC.GetTotalMemory(false);

                _shortFrames = 0;
                _shortAccum = 0f;
            }

            if (_longAccum >= LongWindow)
            {
                AvgFrameMs = 1000f * _longAccum / _longFrames;
                _longFrames = 0;
                _longAccum = 0f;
            }
        }

        public void Reset()
        {
            Fps = 0f;
            FrameMs = 0f;
            AvgFrameMs = 0f;
            MinFps = float.MaxValue;
            ManagedMemory = 0;
            _shortAccum = _shortFrames = 0;
            _longAccum = _longFrames = 0;
        }

        public override void Uninit() => Reset();
    }
}
