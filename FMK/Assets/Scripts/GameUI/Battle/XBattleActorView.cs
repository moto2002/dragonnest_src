using System.Collections.Generic;
using NewFramework.Combat;
using NewFramework.OriginalRes;
using UnityEngine;

namespace GameUI.Battle
{
    /// <summary>
    /// 单槽位战斗表现视图（S7 重构第 1 步）：把原 GameUIFlow 中"每个敌人 8~10 条平行数组"
    /// 的槽位状态收进一个强类型对象，规则实体（XCombatEntity）与表现对象在此绑定。
    ///
    /// 第 1 步只做数据结构 + 构建期静态绑定（实体/家族/动画名/音效名）；
    /// 运行期状态（受击链/浮空/闪白等）字段已预留，由后续步骤从宿主平行数组迁入。
    /// 纯数据容器：不持有 Tick、不订阅事件，可在无 Unity 对象时构造（单测友好）。
    /// </summary>
    public sealed class XBattleActorView
    {
        /// <summary>槽位序（玩家恒为 -1；敌人 = 实体 Id = 平行数组索引）。</summary>
        public int SlotIndex;

        /// <summary>规则实体（只读引用；表现层不得改动其规则状态）。</summary>
        public XCombatEntity Entity;

        /// <summary>是否玩家视图。</summary>
        public bool IsPlayer;

        // —— 模型与动画（AttachOriginalModels / EnsurePlayerOriginalModel 填充）——

        /// <summary>模型根节点（未建模型时为 null，表现层自行程序化降级）。</summary>
        public GameObject ModelRoot;

        /// <summary>场景槽位挂点（Cube 占位节点，AI/闪白/受击方位取 Transform 用）。</summary>
        public GameObject Target;

        /// <summary>原版 clip 播放器（oanim 骨骼采样或原生 AnimationClip）。</summary>
        public IXClipAnimPlayer AnimPlayer;

        // —— 动画名组（按家族配置填充）——

        public string IdleAnim;
        public string RunAnim;
        public string AttackAnim;
        public string HitFrontAnim;
        public string HitLeftAnim;
        public string HitRightAnim;
        public string DeadAnim;
        /// <summary>多段攻击动画轮换池（对应 EnemyFamily.AttackPool）。</summary>
        public string[] AttackPool;

        // —— 音效名组（按家族配置填充）——

        public string SndAttack;
        public string SndDead;
        public string SndHit;

        // —— 家族特征（表现层分支判断用）——

        /// <summary>EnemyFamily 表索引；玩家为 -1。</summary>
        public int FamilyIdx = -1;

        /// <summary>远程家族（koboldarcher 站定射击）。</summary>
        public bool Ranged;

        /// <summary>家族攻击距离（米，AI/表现共用）。</summary>
        public float AttackRange = 2.5f;

        // ============================================================
        //  运行期状态（S7-6：原宿主平行数组迁入，表现层唯一读写处）
        // ============================================================

        /// <summary>受击动画（front/left/right）入队待播标记。</summary>
        public bool HitAnimPending;

        /// <summary>追击 run 动画待停标记（到位后回退 idle）。</summary>
        public bool RunPending;

        /// <summary>已死亡（死亡动画/收起流程中，停止一切行为）。</summary>
        public bool Dead;

        /// <summary>多段攻击动画轮换索引（按 AttackPool 循环）。</summary>
        public int AttackRateIdx;

        /// <summary>精英施法计数（每两次施法换一次表现，P9-4.76）。</summary>
        public int EliteCastCount;

        /// <summary>浮空/翻滚链剩余段队列（null = 不在链中）。</summary>
        public List<string> FlyQueue;

        /// <summary>本次受击方向：0=正面 1=左侧 2=右侧。</summary>
        public int HitDir;

        /// <summary>受击恢复段队列（roll/recover 链）。</summary>
        public readonly List<string> RecoverQueue = new List<string>();

        /// <summary>浮空链聚合状态（null = 不在浮空）。</summary>
        public XActorFlyState Fly;

        /// <summary>受击闪白材质（懒实例化，需要还原 Emission 的材质集）。</summary>
        public readonly List<Material> FlashMats = new List<Material>();

        /// <summary>闪白截止时间（Time.time 域）。</summary>
        public float FlashUntil;

        /// <summary>死亡动画播完后收起模型的时刻（&lt;=0 表示未在死亡停留）。</summary>
        public float DeathHideAt;

        /// <summary>攻击动画起手标记（命中帧结算互斥用）。</summary>
        public bool AttackAnimPending;

        /// <summary>构建期校验：通过返回 null，否则返回错误描述。</summary>
        public string Validate()
        {
            if (this.Entity == null) return "槽位 " + this.SlotIndex + " 实体为空";
            if (!this.IsPlayer && this.SlotIndex != this.Entity.Id)
                return "槽位 " + this.SlotIndex + " 与实体 Id " + this.Entity.Id + " 不对齐";
            return null;
        }
    }

    /// <summary>浮空链状态（原 _enemyFly* 八条平行数组的聚合）。</summary>
    public sealed class XActorFlyState
    {
        /// <summary>链结束时刻（Time.time 域）。</summary>
        public float Until;

        /// <summary>链开始时刻。</summary>
        public float Start;

        /// <summary>起始位置（抛物线插值基准）。</summary>
        public Vector3 StartPos;

        /// <summary>击退方向（水平单位向量）。</summary>
        public Vector3 Dir;

        /// <summary>地面基准高度（模型根 y 回落目标）。</summary>
        public float HomeY;

        /// <summary>腾空高度上限。</summary>
        public float Height;

        /// <summary>水平击退位移量。</summary>
        public float Offset;

        /// <summary>是否处于腾空段（水平位移进行中）。</summary>
        public bool Air;
    }
}
