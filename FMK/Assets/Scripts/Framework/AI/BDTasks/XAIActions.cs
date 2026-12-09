using BehaviorDesigner.Runtime.Tasks;
using UnityEngine;

namespace NewFramework.AI
{
    // ============================================================
    //  通用敌人 AI 动作节点（只操作 IXAIBrainHost）
    // ============================================================

    [TaskCategory("DragonNest/Enemy")]
    public class XAIActionRequestToken : Action
    {
        public override TaskStatus OnUpdate()
        {
            var h = XAITaskUtil.Host(this);
            if (h == null) return TaskStatus.Failure;
            h.RequestToken();
            return TaskStatus.Success;
        }
    }

    [TaskCategory("DragonNest/Enemy")]
    public class XAIActionReleaseToken : Action
    {
        public override TaskStatus OnUpdate()
        {
            var h = XAITaskUtil.Host(this);
            if (h == null) return TaskStatus.Failure;
            h.ReleaseToken();
            return TaskStatus.Success;
        }
    }

    [TaskCategory("DragonNest/Enemy")]
    public class XAIActionEnterAlert : Action
    {
        public override TaskStatus OnUpdate()
        {
            var h = XAITaskUtil.Host(this);
            if (h == null) return TaskStatus.Failure;
            h.EnterAlert();
            return TaskStatus.Success;
        }
    }

    [TaskCategory("DragonNest/Enemy")]
    public class XAIActionEnterChase : Action
    {
        public override TaskStatus OnUpdate()
        {
            var h = XAITaskUtil.Host(this);
            if (h == null) return TaskStatus.Failure;
            h.EnterChase();
            return TaskStatus.Success;
        }
    }

    [TaskCategory("DragonNest/Enemy")]
    public class XAIActionStopMove : Action
    {
        public override TaskStatus OnUpdate()
        {
            var h = XAITaskUtil.Host(this);
            if (h == null) return TaskStatus.Failure;
            h.Stop();
            return TaskStatus.Success;
        }
    }

    [TaskCategory("DragonNest/Enemy")]
    public class XAIActionFaceTarget : Action
    {
        public override TaskStatus OnUpdate()
        {
            var h = XAITaskUtil.Host(this);
            if (h == null) return TaskStatus.Failure;
            h.FaceTarget();
            return TaskStatus.Success;
        }
    }

    [TaskCategory("DragonNest/Enemy")]
    public class XAIActionMoveToSlot : Action
    {
        public override TaskStatus OnUpdate()
        {
            var h = XAITaskUtil.Host(this);
            if (h == null) return TaskStatus.Failure;
            h.MoveToSlot();
            return TaskStatus.Success;
        }
    }

    [TaskCategory("DragonNest/Enemy")]
    public class XAIActionRetreat : Action
    {
        public override TaskStatus OnUpdate()
        {
            var h = XAITaskUtil.Host(this);
            if (h == null) return TaskStatus.Failure;
            h.Retreat();
            return TaskStatus.Success;
        }
    }

    [TaskCategory("DragonNest/Enemy")]
    public class XAIActionTryCastBest : Action
    {
        public override TaskStatus OnUpdate()
        {
            var h = XAITaskUtil.Host(this);
            if (h == null) return TaskStatus.Failure;
            return h.TryCastBest() ? TaskStatus.Success : TaskStatus.Failure;
        }
    }

    /// <summary>
    /// 树内等待（不用官方 Wait：它走协程/缩放时间，手动 Tick 下语义不同）。
    /// 由手动 Tick 的显式帧间隔累计（P3-3：读 XBehaviorTreeScheduler.LastDeltaTime，
    /// 不再直接读 Time.deltaTime），暂停时不推进。
    /// </summary>
    [TaskCategory("DragonNest/Enemy")]
    public class XAIActionWait : Action
    {
        public float waitTime = 0.1f;

        private float _elapsed;

        public override void OnStart()
        {
            _elapsed = 0f;
        }

        public override TaskStatus OnUpdate()
        {
            _elapsed += XBehaviorTreeScheduler.singleton.LastDeltaTime;
            return _elapsed >= waitTime ? TaskStatus.Success : TaskStatus.Running;
        }
    }
}
