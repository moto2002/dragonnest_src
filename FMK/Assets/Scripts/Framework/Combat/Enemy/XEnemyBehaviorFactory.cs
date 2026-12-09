using System.Reflection;
using BehaviorDesigner.Runtime;
using BehaviorDesigner.Runtime.Tasks;
using NewFramework.AI;

namespace NewFramework.Combat
{
    /// <summary>
    /// 默认敌人行为树构建（代码兜底；P4 会生成可编辑的 ExternalBehaviorTree 资产作为首选）。
    ///
    /// 树结构（与原 XEnemyBrain 决策等价）：
    ///   Selector
    ///     [Dead -> Stop]
    ///     [Staggered -> ReleaseToken + Stop]
    ///     [ExternalBusy -> Stop]
    ///     [Casting -> Stop]
    ///     [NoTarget -> Stop]
    ///     [Idle&CanDetect -> EnterAlert]
    ///     [AlertReady -> EnterChase]
    ///     [LosingTarget -> Stop]
    ///     [Chasing -> Engage]
    ///     Wait(0.1s)
    ///   Engage = Selector
    ///     [NeedsRetreat -> Retreat]
    ///     [ShouldMove   -> MoveToSlot]
    ///     [HasToken & GapReady & HasUsableSkill -> TryCastBest]
    ///     [NoToken  & GapReady & HasUsableSkill -> RequestToken]
    ///     Stop
    /// </summary>
    public static class XEnemyBehaviorFactory
    {
        /// <summary>构建默认敌人行为树根节点（未做 Shared* 初始化，需配合 InitSharedFields）。</summary>
        public static Task BuildDefault()
        {
            var root = new Selector();

            root.AddChild(Seq(new XAIConditionIsDead(), new XAIActionStopMove()), 0);
            root.AddChild(Seq(new XAIConditionIsStaggered(), new XAIActionReleaseToken(), new XAIActionStopMove()), 1);
            root.AddChild(Seq(new XAIConditionIsExternalBusy(), new XAIActionStopMove()), 2);
            root.AddChild(Seq(new XAIConditionIsCasting(), new XAIActionStopMove()), 3);
            root.AddChild(Seq(new XAIConditionHasNoTarget(), new XAIActionStopMove()), 4);
            root.AddChild(Seq(new XAIConditionCanDetect(), new XAIActionEnterAlert(),
                              new XAIActionWait { waitTime = 0.05f }), 5);
            root.AddChild(Seq(new XAIConditionAlertReady(), new XAIActionEnterChase(),
                              new XAIActionWait { waitTime = 0.05f }), 6);
            root.AddChild(Seq(new XAIConditionLosingTarget(), new XAIActionStopMove()), 7);
            root.AddChild(Seq(new XAIConditionIsChasing(), BuildEngage()), 8);
            root.AddChild(new XAIActionWait { waitTime = 0.1f }, 9);

            return root;
        }

        private static Selector BuildEngage()
        {
            var engage = new Selector();
            // 先进入交战距离再出手：即使远处有"长射程可用技能"，也先走位/后撤到位
            engage.AddChild(Seq(new XAIConditionNeedsRetreat(), new XAIActionRetreat()), 0);
            engage.AddChild(Seq(new XAIConditionShouldMove(), new XAIActionMoveToSlot()), 1);
            engage.AddChild(Seq(new XAIConditionHasToken(), new XAIConditionGapReady(),
                                new XAIConditionHasUsableSkill(), new XAIActionTryCastBest()), 2);
            engage.AddChild(Seq(new XAIConditionHasNoToken(), new XAIConditionGapReady(),
                                new XAIConditionHasUsableSkill(), new XAIActionRequestToken()), 3);
            engage.AddChild(new XAIActionStopMove(), 4);
            return engage;
        }

        private static Sequence Seq(params Task[] children)
        {
            var seq = new Sequence();
            for (int i = 0; i < children.Length; i++) seq.AddChild(children[i], i);
            return seq;
        }

        /// <summary>
        /// 递归补齐手工建树的 Shared* 字段与 NodeData（BD 反序列化路径才会自动补）。
        /// </summary>
        public static void InitSharedFields(Task task)
        {
            int nextId = 0;
            InitSharedFields(task, ref nextId);
        }

        private static void InitSharedFields(Task task, ref int nextId)
        {
            if (task == null) return;
            if (task.NodeData == null) task.NodeData = new NodeData();

            // 手工建树必须给每个节点分配唯一 ID：序列化为资产后反序列化按 ID 建表，
            // 全为 -1 会触发 "Key: -1 already added"。
            task.ID = nextId++;

            var fields = task.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance);
            for (int i = 0; i < fields.Length; i++)
            {
                var f = fields[i];
                if (typeof(SharedVariable).IsAssignableFrom(f.FieldType) && f.GetValue(task) == null)
                    f.SetValue(task, System.Activator.CreateInstance(f.FieldType));
            }

            var parent = task as ParentTask;
            if (parent != null && parent.Children != null)
            {
                for (int i = 0; i < parent.Children.Count; i++)
                    InitSharedFields(parent.Children[i], ref nextId);
            }
        }
    }
}
