using System.Collections.Generic;

namespace NewFramework.CutScene
{
    /// <summary>过场时间线事件类型（对应原版 XCutSceneData 的各类 Clip）。</summary>
    public enum CutSceneEventType
    {
        Custom = 0,
        Audio,
        Fx,
        Subtitle,
        Camera,
        Actor,
        Player,
        Slash,
    }

    /// <summary>时间线上的一个事件。</summary>
    public struct CutSceneEvent
    {
        /// <summary>触发时间（秒，从过场开始计）。</summary>
        public float At;

        public CutSceneEventType Type;

        /// <summary>资源 key / 事件 id（Audio=clip key，Fx=模板 key，Subtitle=文本 id，Custom=事件名）。</summary>
        public string Key;

        /// <summary>附加参数（如 Fx 的 "x,y,z" 坐标、Subtitle 的时长）。</summary>
        public string Param;

        public CutSceneEvent(float at, CutSceneEventType type, string key, string param = null)
        {
            At = at;
            Type = type;
            Key = key ?? string.Empty;
            Param = param;
        }

        public override string ToString() => $"t={At:F2} {Type} {Key}";
    }

    /// <summary>
    /// 过场时间线（原版 XCutSceneData 的框架化表达）。
    ///
    /// 原版用 Actors/Player/Fxs/Audios/SubTitle/Slash 六个 clip 列表描述时间轴；
    /// 这里统一成按时间排序的事件列表，业务可从原表/JSON 转换后调用 Add 构造。
    /// </summary>
    public sealed class CutSceneTimeline
    {
        public string Name;

        /// <summary>总时长（秒）。</summary>
        public float Length;

        /// <summary>true：到达 Length 自动结束；false：由业务调用 Stop。</summary>
        public bool AutoEnd = true;

        public readonly List<CutSceneEvent> Events = new List<CutSceneEvent>();

        public CutSceneTimeline(string name, float length)
        {
            Name = name;
            Length = length;
        }

        public CutSceneTimeline Add(float at, CutSceneEventType type, string key, string param = null)
        {
            Events.Add(new CutSceneEvent(at, type, key, param));
            return this;
        }

        public void Sort()
        {
            Events.Sort((a, b) => a.At.CompareTo(b.At));
        }
    }
}
