using BehaviorDesigner.Runtime;
using NewFramework.Core;
using UnityEngine;

namespace NewFramework.AI
{
    /// <summary>
    /// Behavior Designer 手动调度器。
    ///
    /// BD 默认由 BehaviorManager（MonoBehaviour.Update）自动 Tick，会绕过项目的
    /// GameShell 主循环（Pause、热更期、场景切换都不受控）。这里统一：
    ///   - 提前创建 BehaviorManager 并关闭其自动 Update；
    ///   - 由业务主循环在确定时机调用 <see cref="Tick"/> 手动推进；
    ///   - 暂停时只要不调用 Tick，行为树即冻结（与既有 AI 语义一致）。
    /// </summary>
    public sealed class XBehaviorTreeScheduler : Singleton<XBehaviorTreeScheduler>
    {
        private BehaviorManager _manager;

        /// <summary>BehaviorManager 是否已就绪。</summary>
        public bool IsReady { get { return _manager != null; } }

        /// <summary>当前已注册的行为树数量（调试 / 测试用）。</summary>
        public int TreeCount
        {
            get { return _manager != null ? _manager.BehaviorTrees.Count : 0; }
        }

        /// <summary>
        /// 创建并接管 BehaviorManager（幂等）。必须在任何 BehaviorTree 启用前调用，
        /// 否则 BD 会自行创建并开始自动 Tick。
        /// </summary>
        public void EnsureCreated()
        {
            if (_manager != null) return;

            if (BehaviorManager.instance == null) Behavior.CreateBehaviorManager();
            _manager = BehaviorManager.instance;
            if (_manager != null)
            {
                // 关闭 MonoBehaviour.Update，改由主循环手动 Tick
                _manager.enabled = false;
                GameDebug.singleton.Log("[XBehaviorTreeScheduler] BehaviorManager 已接管（手动 Tick）");
            }
        }

        /// <summary>
        /// 最近一次手动 Tick 的显式帧间隔（秒，P3-3）。
        /// 由 <see cref="Tick(float)"/> 写入，树内任务（如 XAIActionWait）读取，
        /// 不再直接依赖 Time.deltaTime——暂停/变速由业务主循环统一裁决。
        /// </summary>
        public float LastDeltaTime { get; private set; }

        /// <summary>手动推进所有已启用的行为树，显式传入本帧间隔；未创建时先创建。</summary>
        public void Tick(float deltaTime)
        {
            this.LastDeltaTime = Mathf.Max(0f, deltaTime);
            this.EnsureCreated();
            if (_manager == null) return;
            _manager.Update(); // Update() 内部即 Tick()
        }

        /// <summary>释放调度器（停用管理器，不再手动推进）。</summary>
        public void Shutdown()
        {
            if (_manager != null) _manager.enabled = false;
            _manager = null;
        }
    }
}
