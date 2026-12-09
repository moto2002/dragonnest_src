using System;

namespace NewFramework.Graphics
{
    /// <summary>
    /// 特效画质档位（对齐原版 FxProNS.EffectsQuality 的前三档语义）。
    /// High = 高，Normal = 中，Fast = 低（低档关闭全部后处理）。
    /// </summary>
    public enum EffectsQuality
    {
        High = 0,
        Normal = 1,
        Fast = 2,
    }
}
