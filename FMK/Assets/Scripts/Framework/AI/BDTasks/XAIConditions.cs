using BehaviorDesigner.Runtime.Tasks;

namespace NewFramework.AI
{
    // ============================================================
    //  通用敌人 AI 条件节点（只读 IXAIBrainHost，不依赖具体项目）
    // ============================================================

    [TaskCategory("DragonNest/Enemy")]
    public class XAIConditionIsDead : Conditional
    {
        public override TaskStatus OnUpdate()
        {
            var h = XAITaskUtil.Host(this);
            return h != null && h.IsDead ? TaskStatus.Success : TaskStatus.Failure;
        }
    }

    [TaskCategory("DragonNest/Enemy")]
    public class XAIConditionIsStaggered : Conditional
    {
        public override TaskStatus OnUpdate()
        {
            var h = XAITaskUtil.Host(this);
            return h != null && h.IsStaggered ? TaskStatus.Success : TaskStatus.Failure;
        }
    }

    [TaskCategory("DragonNest/Enemy")]
    public class XAIConditionIsExternalBusy : Conditional
    {
        public override TaskStatus OnUpdate()
        {
            var h = XAITaskUtil.Host(this);
            return h != null && h.ExternalBusy ? TaskStatus.Success : TaskStatus.Failure;
        }
    }

    [TaskCategory("DragonNest/Enemy")]
    public class XAIConditionIsCasting : Conditional
    {
        public override TaskStatus OnUpdate()
        {
            var h = XAITaskUtil.Host(this);
            return h != null && h.IsCasting ? TaskStatus.Success : TaskStatus.Failure;
        }
    }

    [TaskCategory("DragonNest/Enemy")]
    public class XAIConditionHasTarget : Conditional
    {
        public override TaskStatus OnUpdate()
        {
            var h = XAITaskUtil.Host(this);
            return h != null && h.HasTarget ? TaskStatus.Success : TaskStatus.Failure;
        }
    }

    [TaskCategory("DragonNest/Enemy")]
    public class XAIConditionHasToken : Conditional
    {
        public override TaskStatus OnUpdate()
        {
            var h = XAITaskUtil.Host(this);
            return h != null && h.HasToken ? TaskStatus.Success : TaskStatus.Failure;
        }
    }

    [TaskCategory("DragonNest/Enemy")]
    public class XAIConditionHasNoTarget : Conditional
    {
        public override TaskStatus OnUpdate()
        {
            var h = XAITaskUtil.Host(this);
            return h != null && !h.HasTarget ? TaskStatus.Success : TaskStatus.Failure;
        }
    }

    [TaskCategory("DragonNest/Enemy")]
    public class XAIConditionIsIdle : Conditional
    {
        public override TaskStatus OnUpdate()
        {
            var h = XAITaskUtil.Host(this);
            return h != null && h.State == XAIBrainState.Idle ? TaskStatus.Success : TaskStatus.Failure;
        }
    }

    [TaskCategory("DragonNest/Enemy")]
    public class XAIConditionIsChasing : Conditional
    {
        public override TaskStatus OnUpdate()
        {
            var h = XAITaskUtil.Host(this);
            return h != null && h.State == XAIBrainState.Chase ? TaskStatus.Success : TaskStatus.Failure;
        }
    }

    [TaskCategory("DragonNest/Enemy")]
    public class XAIConditionHasNoToken : Conditional
    {
        public override TaskStatus OnUpdate()
        {
            var h = XAITaskUtil.Host(this);
            return h != null && !h.HasToken ? TaskStatus.Success : TaskStatus.Failure;
        }
    }

    [TaskCategory("DragonNest/Enemy")]
    public class XAIConditionGapReady : Conditional
    {
        public override TaskStatus OnUpdate()
        {
            var h = XAITaskUtil.Host(this);
            return h != null && h.GapReady ? TaskStatus.Success : TaskStatus.Failure;
        }
    }

    [TaskCategory("DragonNest/Enemy")]
    public class XAIConditionHasUsableSkill : Conditional
    {
        public override TaskStatus OnUpdate()
        {
            var h = XAITaskUtil.Host(this);
            return h != null && h.HasUsableSkill ? TaskStatus.Success : TaskStatus.Failure;
        }
    }

    [TaskCategory("DragonNest/Enemy")]
    public class XAIConditionNeedsRetreat : Conditional
    {
        public override TaskStatus OnUpdate()
        {
            var h = XAITaskUtil.Host(this);
            return h != null && h.NeedsRetreat ? TaskStatus.Success : TaskStatus.Failure;
        }
    }

    [TaskCategory("DragonNest/Enemy")]
    public class XAIConditionShouldMove : Conditional
    {
        public override TaskStatus OnUpdate()
        {
            var h = XAITaskUtil.Host(this);
            return h != null && h.ShouldMove ? TaskStatus.Success : TaskStatus.Failure;
        }
    }

    [TaskCategory("DragonNest/Enemy")]
    public class XAIConditionCanDetect : Conditional
    {
        public override TaskStatus OnUpdate()
        {
            var h = XAITaskUtil.Host(this);
            return h != null && h.CanDetect ? TaskStatus.Success : TaskStatus.Failure;
        }
    }

    [TaskCategory("DragonNest/Enemy")]
    public class XAIConditionAlertReady : Conditional
    {
        public override TaskStatus OnUpdate()
        {
            var h = XAITaskUtil.Host(this);
            return h != null && h.AlertReady ? TaskStatus.Success : TaskStatus.Failure;
        }
    }

    [TaskCategory("DragonNest/Enemy")]
    public class XAIConditionLosingTarget : Conditional
    {
        public override TaskStatus OnUpdate()
        {
            var h = XAITaskUtil.Host(this);
            return h != null && h.LosingTarget ? TaskStatus.Success : TaskStatus.Failure;
        }
    }
}
