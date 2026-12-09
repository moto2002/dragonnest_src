using BehaviorDesigner.Runtime;
using BehaviorDesigner.Runtime.Tasks;
using UnityEngine;
using XUtliPoolLib;

/// <summary>
/// P9-4.1b：Behavior Designer 1.5.7 接入演示。
/// 代码构建两棵行为树（官方 Task + 反编译业务 Task），验证 BD 运行时全链路：
///   - NPC_A（巡逻树）：Sequence[Wait 2s, Log] —— 永不追击，每 2 秒打一次巡逻日志
///   - NPC_B（追击树）：Selector[Sequence[DetectEnemyInRange(8), NavToTarget, DoCastSkill], Wait 2s]
///     —— 玩家在 8 米内则追击并施放技能，否则等待
/// Start 4 秒后把玩家传送到 NPC_B 附近，观察 NPC_B 从等待切换为追击/施放。
/// </summary>
public class BDBehaviorDemo : MonoBehaviour
{
    /// <summary>
    /// 演示开关（默认关闭）：示例宿主会注册全局 XAIGeneralMgr 并创建演示 NPC，
    /// 生产环境由 XBehaviorTreeScheduler + XDungeonEnemyAgent 接管，避免演示污染。
    /// </summary>
    public static bool EnableDemo = false;

    private GameObject _player;

    private void Start()
    {
        if (!EnableDemo) return;

        // 1. 注册 IXAIGeneralMgr 真实现（P9-4.2：感知读 XAIEntityState，技能走 CD/施法链路）；
        //    P3-2：不再走 XInterfaceMgr hash 接口表，改为 AIMgrUtil 显式注册（幂等：Set 覆盖旧值）
        AIMgrUtil.Set(new XAIRealGeneralMgr());

        // 2. 玩家（初始远离，4 秒后传送近处触发追击）
        _player = GameObject.CreatePrimitive(PrimitiveType.Cube);
        _player.name = "BD_Player";
        _player.tag = "Player";
        _player.transform.position = new Vector3(0f, 0.5f, 20f);
        var playerState = _player.AddComponent<NewFramework.AI.XAIEntityState>();
        playerState.FactionId = 1;
        playerState.SetHP(100f, 100f);

        // 3. 双 NPC 不同树
        BuildNPC("BD_NPC_A", new Vector3(-5f, 0.5f, 5f), false, null);
        BuildNPC("BD_NPC_B", new Vector3(5f, 0.5f, 5f), true, _player.transform);

        Invoke(nameof(MovePlayerNear), 4f);

        NewFramework.Core.XDebug.singleton.AddLog("[BD演示] 初始化完成：NPC_A 巡逻树 / NPC_B 追击树");
    }

    private void MovePlayerNear()
    {
        if (_player != null)
        {
            _player.transform.position = new Vector3(5f, 0.5f, 7f);
            NewFramework.Core.XDebug.singleton.AddLog("[BD演示] 玩家传送到 NPC_B 附近（距离 2 米）");
        }
    }

    private void BuildNPC(string name, Vector3 pos, bool chaseTree, Transform target)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = name;
        go.transform.position = pos;
        go.SetActive(false); // 先不激活，避免空根触发 OnEnable 报错

        var bt = go.AddComponent<BehaviorTree>();
        bt.RestartWhenComplete = true; // 树完成后循环重启（巡逻/追击为持续行为）

        // P9-4.2：NPC 挂宿主状态组件（真感知层数据源），技能 CD 1s 保证追击施放持续循环
        var state = go.AddComponent<NewFramework.AI.XAIEntityState>();
        state.FactionId = 2;
        state.SetHP(100f, 100f);
        state.Attributes.SetBase(NewFramework.Combat.AttributeType.MoveSpeed, 8f);
        state.RegisterSkill(NewFramework.AI.XAIEntityState.DefaultSkillId, 1f);

        var src = bt.GetBehaviorSource();
        src.behaviorName = name;
        // 关键：置 HasSerialized 跳过 CheckForSerialization 的反序列化分支，
        // 否则 BD 1.5.7 会用空序列化数据覆盖手工 RootTask（清成 null）
        src.HasSerialized = true;

        Task root;
        if (chaseTree)
        {
            // Selector[ Sequence[DetectEnemyInRange(8), NavToTarget, DoCastSkill], Wait 2s ]
            var seq = new Sequence();

            var detect = new DetectEnemyInRange { mAIArgRadius = 8f };

            var nav = new NavToTarget();
            nav.mAIArgTarget = new SharedTransform { Value = target };

            var cast = new DoCastSkill();
            cast.mAIArgTarget = new SharedTransform { Value = target };

            seq.AddChild(detect, 0);
            seq.AddChild(nav, 1);
            seq.AddChild(cast, 2);

            var idleWait = new Wait();
            idleWait.waitTime = 0.5f; // 空闲轮询间隔（过长的 Wait 会拖慢追击响应，因业务 NavToTarget 以 Failure 表示进行中）

            var sel = new Selector();
            sel.AddChild(seq, 0);
            sel.AddChild(idleWait, 1);
            root = sel;
        }
        else
        {
            // Sequence[Wait 2s, Log "巡逻"]
            var wait = new Wait();
            wait.waitTime = 2f;

            var log = new Log();
            log.text = "[BD_NPC_A] 巡逻步进";

            var seq = new Sequence();
            seq.AddChild(wait, 0);
            seq.AddChild(log, 1);
            root = seq;
        }

        src.RootTask = root;
        InitSharedFields(root); // 手工建树的 Shared* 字段无反序列化兜底，null 会导致 OnUpdate NRE
        go.SetActive(true); // 激活后 Behavior 自动注册到 BehaviorManager 开始 Tick

        NewFramework.Core.XDebug.singleton.AddLog("[BD演示]", name, chaseTree ? "追击树已启用" : "巡逻树已启用");
    }

    /// <summary>
    /// 递归初始化树内所有 Task 的空 Shared* 字段（官方路径由反序列化填充，手工建树必须补）。
    /// </summary>
    private static void InitSharedFields(Task task)
    {
        if (task == null) return;
        if (task.NodeData == null) task.NodeData = new NodeData(); // PushTask/PopTask 必须读写 NodeData
        var fields = task.GetType().GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
        foreach (var f in fields)
        {
            if (typeof(SharedVariable).IsAssignableFrom(f.FieldType) && f.GetValue(task) == null)
                f.SetValue(task, System.Activator.CreateInstance(f.FieldType));
        }
        var parent = task as ParentTask;
        if (parent != null)
        {
            var children = parent.Children;
            if (children != null)
                for (int i = 0; i < children.Count; i++)
                    InitSharedFields(children[i]);
        }
    }
}
