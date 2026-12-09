using System;
using UnityEngine;
using NewFramework.OriginalRes;

namespace NewFramework.CutScene
{
    /// <summary>
    /// 过场阻挡墙组件（对应原版 src/XWall.cs + src/XCutsceneWall.cs）。
    ///
    /// 原版：挂在带 BoxCollider 的场景物体上；Awake 用 Collider 中心 ± 半宽算出墙面左右端点，
    /// 每帧由 IXPlayerAction 取玩家上帧/当前位置做线段相交判定，穿越即 PlayCutScene(CutScene)（只一次）。
    ///
    /// 本工程：
    ///   - 端点计算与原版一致（BoxCollider 自动禁用，仅用作尺寸来源）；
    ///   - 玩家位置经 <see cref="PlayerPositionProvider"/> 注入（业务组合根设置；未设置=墙不生效，
    ///     行为等价——当前场景内无任何墙实例）；
    ///   - 过场播放经 <see cref="PlayCutSceneHook"/>，默认走 XCutScenePlayer.Play（原版资源链路）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class XCutsceneWall : MonoBehaviour
    {
        [Tooltip("要播放的过场名（原版 XCutsceneWall.CutScene）")]
        public string CutScene;

        /// <summary>玩家位置提供者（业务注入：返回 null 表示玩家不存在）。未注入时墙不生效。</summary>
        public static Func<Vector3?> PlayerPositionProvider;

        /// <summary>过场播放钩子；默认 XCutScenePlayer.Play。</summary>
        public static Action<string> PlayCutSceneHook = name => XCutScenePlayer.Play(name);

        private readonly CutSceneWall _wall = new CutSceneWall();
        private bool _hasLast;
        private Vector3 _lastPosition;

        private void Awake()
        {
            var box = GetComponent<BoxCollider>();
            if (box != null)
            {
                box.enabled = false;
                // 原版：Vector3.Cross(up, forward) * size.x * scale.x * 0.5f，端点 = center + position ± 偏移
                Vector3 offset = Vector3.Cross(Vector3.up, transform.forward)
                                 * box.size.x * box.transform.localScale.x * 0.5f;
                _wall.Left = box.center + box.transform.position - offset;
                _wall.Right = box.center + box.transform.position + offset;
            }
            else
            {
                _wall.Left = transform.position - transform.right * 0.5f;
                _wall.Right = transform.position + transform.right * 0.5f;
            }
            _wall.Forward = transform.forward;
        }

        private void Update()
        {
            Func<Vector3?> provider = PlayerPositionProvider;
            if (provider == null) return;

            Vector3? pos = provider();
            if (!pos.HasValue)
            {
                _hasLast = false;
                return;
            }

            if (_hasLast)
            {
                _wall.CutScene = CutScene;
                if (_wall.CheckCrossing(_lastPosition, pos.Value, out _))
                {
                    Action<string> hook = PlayCutSceneHook;
                    if (hook != null && !string.IsNullOrEmpty(CutScene)) hook(CutScene);
                }
            }

            _lastPosition = pos.Value;
            _hasLast = true;
        }

        /// <summary>重置触发状态（重进副本用）。</summary>
        public void ResetWall()
        {
            _wall.Reset();
            _hasLast = false;
        }
    }
}
