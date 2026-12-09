using System;
using System.Collections.Generic;
using UnityEngine;
using NewFramework.OriginalRes;

namespace NewFramework.Content
{
    /// <summary>动画事件条目（P7-5 编辑文档）：单个事件点，Function 对齐原版 AnimationEvent 语义。</summary>
    [Serializable]
    public sealed class AnimEventDoc
    {
        /// <summary>触发时刻（秒，相对动画时长）。</summary>
        public float Time;
        /// <summary>事件函数名（对齐原版 functionName，空则无消费意义）。</summary>
        public string Function;
        /// <summary>浮点参数（原版 floatParameter）。</summary>
        public float FloatParam;
        /// <summary>整型参数（原版 intParameter）。</summary>
        public int IntParam;
        /// <summary>提示用引用键（FX 路径/音效名，可空；仅展示与资源校验，运行时语义由 Function 决定）。</summary>
        public string RefKey;
        /// <summary>false = 编辑器停用（保存保留）。</summary>
        public bool Enabled = true;
    }

    /// <summary>
    /// 动画事件编辑文档（P7-5）：单个 .oanim.json 动画的事件点快照。
    /// 原版 m_Events 由导出脚本补导（extract_original_assets._anim_events），
    /// 旧版产物无 events 字段 → 文档初始为空事件列表 + duration 元数据，策划可新增事件点。
    /// 保存为编辑器侧覆盖资产（Strangler）：Resources/Content/AnimEventOverrides/&lt;AnimName&gt;.asset，
    /// 不回写 oanim.json；运行时接线（重建动画时消费事件）留待后续阶段。
    /// </summary>
    [Serializable]
    public sealed class AnimEventDocument
    {
        public string AnimName;
        public float Duration;
        public bool Loop;
        public List<AnimEventDoc> Events = new List<AnimEventDoc>();
    }

    /// <summary>
    /// 编辑器侧覆盖资产容器（P7-5 Strangler）：存于 Resources/Content/AnimEventOverrides/&lt;AnimName&gt;.asset。
    /// 运行时接线（动画重建/播放时投递事件）留待后续阶段，本阶段不修改运行时行为。
    /// </summary>
    public sealed class AnimEventDocumentAsset : ScriptableObject
    {
        public AnimEventDocument Document;
    }

    /// <summary>Raw → 编辑文档构建器（P7-5）：OAnim ↔ AnimEventDocument 纯转换，无 IO。</summary>
    public static class AnimEventDocumentBuilder
    {
        /// <summary>由离线导出动画构建编辑文档（anim 为 null 时返回仅含名称的空文档）。</summary>
        public static AnimEventDocument FromRaw(OriginalResLoader.OAnim anim, string animName)
        {
            var doc = new AnimEventDocument { AnimName = animName ?? string.Empty };
            if (anim == null) return doc;

            doc.AnimName = !string.IsNullOrEmpty(anim.name) ? anim.name : animName;
            doc.Duration = anim.duration;
            doc.Loop = anim.loop;

            if (anim.events != null)
            {
                for (int i = 0; i < anim.events.Length; i++)
                {
                    OriginalResLoader.OAnimEvent e = anim.events[i];
                    if (e == null) continue;
                    doc.Events.Add(new AnimEventDoc
                    {
                        Time = e.t,
                        Function = e.fn,
                        FloatParam = e.f,
                        IntParam = e.i,
                        Enabled = true,
                    });
                }
            }
            return doc;
        }

        /// <summary>把编辑文档写回原版动画事件数组（覆盖合并接线时复用；纯转换、无 IO）。</summary>
        public static OriginalResLoader.OAnimEvent[] ToRawEvents(AnimEventDocument doc)
        {
            if (doc == null || doc.Events == null || doc.Events.Count == 0) return null;
            var list = new List<OriginalResLoader.OAnimEvent>();
            for (int i = 0; i < doc.Events.Count; i++)
            {
                AnimEventDoc e = doc.Events[i];
                if (e == null || !e.Enabled) continue;
                list.Add(new OriginalResLoader.OAnimEvent
                {
                    t = e.Time,
                    fn = e.Function,
                    f = e.FloatParam,
                    i = e.IntParam,
                });
            }
            return list.Count > 0 ? list.ToArray() : null;
        }
    }
}
