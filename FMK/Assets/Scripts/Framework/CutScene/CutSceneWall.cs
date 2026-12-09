using UnityEngine;
using NewFramework.Core;

namespace NewFramework.CutScene
{
    /// <summary>
    /// 过场阻挡墙触发逻辑（对应原版 src/XCutsceneWall.cs + src/XWall.cs 的判定语义）。
    ///
    /// 原版 XWall 每帧取玩家当前位置与上一帧位置，做「移动线段 × 墙面线段」相交判定
    /// （XCommon.IsLineSegmentCross，仅用 XZ 平面），相交即 OnTriggered；
    /// 原版 XCutsceneWall 在此基础上「只触发一次」并播放指定过场。
    ///
    /// 本类为纯 C# 逻辑（无 MonoBehaviour），组件 <see cref="XCutsceneWall"/> 负责驱动。
    /// </summary>
    public sealed class CutSceneWall
    {
        /// <summary>要播放的过场名（原版 XCutsceneWall.CutScene）。</summary>
        public string CutScene;

        /// <summary>墙面左端点（世界坐标；原版 XWall._left）。</summary>
        public Vector3 Left;

        /// <summary>墙面右端点（世界坐标；原版 XWall._right）。</summary>
        public Vector3 Right;

        /// <summary>墙朝向（原版 base.transform.forward，用于判定穿越方向）。</summary>
        public Vector3 Forward = Vector3.forward;

        /// <summary>已触发过（原版 XCutsceneWall._played，只播一次）。</summary>
        public bool Played { get; private set; }

        /// <summary>最近一次穿越方向：true=顺墙朝向穿越（原版 _forward_collision）。</summary>
        public bool LastForwardCollision { get; private set; }

        /// <summary>
        /// 用「玩家上帧位置 → 当前位置」检测是否穿越本墙。
        /// 返回 true 表示本帧首次穿越（调用方应播放过场）；已触发过或未移动返回 false。
        /// </summary>
        public bool CheckCrossing(Vector3 last, Vector3 current, out bool forward)
        {
            forward = false;
            if (Played) return false;
            if ((current - last).sqrMagnitude <= 0f) return false; // 原版：sqrMagnitude > 0 才检测
            if (!XCommon.singleton.IsLineSegmentCross(last, current, Left, Right)) return false;

            forward = Vector3.Dot(current - last, Forward) > 0f;
            LastForwardCollision = forward;
            Played = true;
            return true;
        }

        /// <summary>重置触发状态（重进副本 / 编辑器预览用；原版无此接口，不影响等价性）。</summary>
        public void Reset()
        {
            Played = false;
            LastForwardCollision = false;
        }
    }
}
