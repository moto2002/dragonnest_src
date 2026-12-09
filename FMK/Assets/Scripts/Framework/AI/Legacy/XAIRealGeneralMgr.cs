using System.Collections.Generic;
using NewFramework.AI;
using UnityEngine;

namespace XUtliPoolLib
{
    /// <summary>
    /// IXAIGeneralMgr 真实现（P9-4.2 感知接口）。
    ///
    /// P3-2：移入 Legacy 隔离目录——XUtliPoolLib 原版接口体系的 BD 感知实现，
    /// 是 BD 任务库（BusinessTasks）的唯一运行时依赖，注册点为组合根 BDBehaviorDemo（AIMgrUtil.Set）。
    /// 后续感知能力升级（寻路/跨实体事件/召唤等）应在新契约（NewFramework.AI）上演进。
    ///
    /// 与 DemoXAIGeneralMgr 桩的区别：
    ///   - 感知类全部读宿主状态组件 XAIEntityState（HP/MP/施法/CD/晕眩/QTE/状态机/仇恨），
    ///     数值由战斗系统或测试注入——接口不依赖具体 AI 实现；
    ///   - 敌我判定基于阵营（XAIEntityState.FactionId，未指定按 Tag "Player" fallback）；
    ///   - 技能施放走真实 CD/施法状态链路：CD 中拒绝、施法写 XAIEntityState；
    ///   - AI 事件走延迟队列（SendAIEvent delaytime 生效，ReceiveAIEvent 取队首）。
    ///
    /// 简化点（P9-4.3+ 再升级，均已注释）：
    ///   - 寻路：直线步进（NavMesh 未接入）；FindNavPath/UpdateNavigation 直接成功；
    ///   - 事件投递：投到发起者自身队列（原版 msgto 的跨实体投递依赖实体 id 体系）；
    ///   - 召唤/脚本/Buff/特效/AIDoodad：节流日志占位，归 P9-4.3 技能与状态机。
    /// </summary>
    public class XAIRealGeneralMgr : IXAIGeneralMgr
    {
        private const string PlayerTag = "Player";
        private const float DefaultViewRadius = 30f;
        private const float ArriveDist = 1.0f;
        private const float FallbackMoveSpeed = 6f;

        /// <summary>当前目标：宿主 → 目标。</summary>
        private readonly Dictionary<GameObject, GameObject> _targets = new Dictionary<GameObject, GameObject>();
        /// <summary>探测候选列表（Find* 写入，DoSelect* 消费）。</summary>
        private readonly Dictionary<GameObject, List<GameObject>> _candidates = new Dictionary<GameObject, List<GameObject>>();
        /// <summary>AI 事件队列（延迟后由 ReceiveAIEvent 消费）。</summary>
        private readonly List<AIEvent> _events = new List<AIEvent>();
        /// <summary>动作日志节流表。</summary>
        private readonly Dictionary<string, float> _lastLogTime = new Dictionary<string, float>();

        private class AIEvent
        {
            public GameObject Receiver;
            public int MsgType;
            public float FireTime;
            public string Payload;
        }

        public bool Deprecated { get; set; }

        /// <summary>玩家职业（GetPlayerProf 返回值，由业务/测试注入）。</summary>
        public static int PlayerProfession;

        // ============================================================
        //  内部工具
        // ============================================================

        private static XAIEntityState GetState(GameObject go) { return XAIEntityState.Get(go); }

        private static bool IsAlive(GameObject go)
        {
            if (go == null || !go.activeInHierarchy) return false;
            var st = GetState(go);
            return st == null || st.Alive; // 无状态组件的目标按"存活"处理（纯场景物体）
        }

        /// <summary>敌对判定：双方存活且阵营不同。</summary>
        private static bool IsEnemy(GameObject a, GameObject b)
        {
            if (a == null || b == null || a == b) return false;
            if (!IsAlive(a) || !IsAlive(b)) return false;
            return XAIEntityState.ResolveFaction(a) != XAIEntityState.ResolveFaction(b);
        }

        /// <summary>
        /// 收集 go 视角下所有敌对目标（public 供测试诊断）。
        /// 数据源：场景内全部 XAIEntityState 组件（测试假目标/真怪物均挂组件），
        /// 另含 Tag "Player" 的无组件物体（demo 玩家）。
        /// </summary>
        public static List<GameObject> CollectEnemies(GameObject go)
        {
            var result = new List<GameObject>();
            var seen = new HashSet<GameObject>();

            foreach (var st in Object.FindObjectsOfType<XAIEntityState>())
            {
                if (st == null || !st.gameObject.activeInHierarchy) continue;
                if (!IsEnemy(go, st.gameObject) || seen.Contains(st.gameObject)) continue;
                seen.Add(st.gameObject);
                result.Add(st.gameObject);
            }

            // 无状态组件的玩家（Tag fallback）
            foreach (var p in GameObject.FindGameObjectsWithTag(PlayerTag))
            {
                if (GetState(p) == null && IsEnemy(go, p) && !seen.Contains(p))
                {
                    seen.Add(p);
                    result.Add(p);
                }
            }
            return result;
        }

        /// <summary>按形状过滤候选：type 0=圆形(radius)；1=扇形(radius+angle 全角)；2=矩形(length×width)。</summary>
        private static List<GameObject> FilterByShape(GameObject go, List<GameObject> enemies, int type, float radius, float angle, float length, float width, float offsetLength)
        {
            var origin = go.transform;
            var result = new List<GameObject>();
            foreach (var e in enemies)
            {
                var to = e.transform.position - origin.position;
                to.y = 0f;
                float flatDist = to.magnitude;
                if (flatDist > radius) continue;

                if (type == 1)
                {
                    // 扇形：与正前方夹角 <= angle/2
                    var forward = origin.forward; forward.y = 0f;
                    if (flatDist > 0.01f && angle > 0f && angle < 360f)
                    {
                        float half = Mathf.Clamp(angle, 0f, 360f) * 0.5f;
                        float dot = Vector3.Dot(forward.normalized, to.normalized);
                        if (Mathf.Acos(Mathf.Clamp(dot, -1f, 1f)) * Mathf.Rad2Deg > half) continue;
                    }
                }
                else if (type == 2)
                {
                    // 矩形：前方 length、侧向 width（近似，offsetLength 忽略）
                    var forward = origin.forward; forward.y = 0f;
                    var right = origin.right; right.y = 0f;
                    float fwd = Vector3.Dot(to, forward.normalized);
                    float side = Vector3.Dot(to, right.normalized);
                    if (fwd < -offsetLength || fwd > length + offsetLength || Mathf.Abs(side) > width * 0.5f) continue;
                }
                result.Add(e);
            }
            return result;
        }

        private GameObject GetTarget(GameObject go)
        {
            GameObject t;
            return this._targets.TryGetValue(go, out t) && t != null ? t : null;
        }

        /// <summary>读取宿主当前目标（测试与业务侧用）。</summary>
        public GameObject GetTargetOf(GameObject go) { return this.GetTarget(go); }

        private bool FoundTarget(GameObject go) { return this.GetTarget(go) != null; }

        private void StoreCandidates(GameObject go, List<GameObject> list)
        {
            this._candidates[go] = list;
        }

        private List<GameObject> GetCandidates(GameObject go)
        {
            List<GameObject> l;
            if (this._candidates.TryGetValue(go, out l)) return l;
            return null;
        }

        private void ThrottledLog(GameObject go, string msg)
        {
            if (go == null) return;
            float now = Time.time;
            string key = go.GetInstanceID() + "|" + msg;
            float last;
            if (this._lastLogTime.TryGetValue(key, out last) && now - last < 0.5f) return;
            this._lastLogTime[key] = now;
            NewFramework.Core.XDebug.singleton.AddLog("[AI感知]", go.name, msg);
        }

        /// <summary>读取宿主移动速度（XAttributes.MoveSpeed 最终值，未配置用 fallback）。</summary>
        private float GetMoveSpeed(GameObject go)
        {
            var st = GetState(go);
            float v = st != null ? st.Attributes.GetFinal(NewFramework.Combat.AttributeType.MoveSpeed) : 0f;
            return v > 0.01f ? v : FallbackMoveSpeed;
        }

        // ============================================================
        //  状态感知
        // ============================================================

        public bool IsHPValue(Transform transform, int min, int max)
        {
            var st = transform != null ? GetState(transform.gameObject) : null;
            return st != null && st.Alive && st.HPPercent >= min && st.HPPercent <= max;
        }

        public bool IsMPValue(Transform transform, int min, int max)
        {
            var st = transform != null ? GetState(transform.gameObject) : null;
            return st != null && st.MPPercent >= min && st.MPPercent <= max;
        }

        public bool IsValid(Transform transform)
        {
            return transform != null && transform.gameObject.activeInHierarchy && IsAlive(transform.gameObject);
        }

        public bool HasQTE(GameObject go, int QTEState)
        {
            var st = GetState(go);
            if (st == null) return false;
            return (int)st.QTEState == QTEState;
        }

        public bool IsAtState(GameObject go, int state)
        {
            var st = GetState(go);
            return st != null && st.StateId == state;
        }

        public bool IsRotate(GameObject go)
        {
            var st = GetState(go);
            return st != null && st.Rotating;
        }

        public bool IsCastSkill(GameObject go)
        {
            var st = GetState(go);
            return st != null && st.IsCasting;
        }

        public bool IsFighting(Transform transform)
        {
            if (transform == null) return false;
            var go = transform.gameObject;
            var st = GetState(go);
            return this.FoundTarget(go) || (st != null && st.HartedList.Count > 0);
        }

        public bool IsWoozy(GameObject go)
        {
            var st = GetState(go);
            return st != null && st.IsStunned;
        }

        public bool IsOppoCastingSkill(Transform transform)
        {
            if (transform == null) return false;
            var target = this.GetTarget(transform.gameObject);
            return target != null && this.IsCastSkill(target);
        }

        public bool IsHurtOppo(Transform transform)
        {
            var st = transform != null ? GetState(transform.gameObject) : null;
            return st != null && st.HurtOppo;
        }

        public bool IsFixedInCd(Transform transform)
        {
            var st = transform != null ? GetState(transform.gameObject) : null;
            if (st == null || st.RegisteredSkills.Count == 0) return false;
            // 全部已注册技能均在 CD 中
            foreach (var id in st.RegisteredSkills)
                if (!st.IsInCooldown(id)) return false;
            return true;
        }

        public bool IsWander(Transform transform)
        {
            return transform != null && !this.IsFighting(transform);
        }

        public bool IsSkillChoosed(Transform transform)
        {
            var st = transform != null ? GetState(transform.gameObject) : null;
            return st != null && st.SkillChoosed;
        }

        public bool IsTargetImmortal(GameObject go)
        {
            var st = GetState(go);
            return st != null && st.Immortal;
        }

        public int GetPlayerProf() { return XAIRealGeneralMgr.PlayerProfession; }

        public bool IsPointInMap(Vector3 pos)
        {
            // 简化：地图边界检测待场景系统接入；仅排除明显非法坐标
            return pos.y > -1000f;
        }

        // ============================================================
        //  目标探测
        // ============================================================

        public bool DetectEnimyInSight(GameObject go)
        {
            return CollectEnemies(go).Count > 0; // 视野默认 30m 内有敌（CollectEnemies 未做距离过滤，语义为"感知到敌人存在"）
        }

        public bool DetectEnemyInRange(GameObject go, int type, float radius, float angle, float lenght, float width, float offsetlength)
        {
            var enemies = CollectEnemies(go);
            var found = FilterByShape(go, enemies, type, radius, angle, lenght, width, offsetlength);
            if (found.Count == 0) return false;
            this.StoreCandidates(go, found);
            return true;
        }

        public bool FindTargetByDistance(GameObject go, float distance, bool filterImmortal, float angle, float delta, int targettype)
        {
            var enemies = CollectEnemies(go);
            var best = default(GameObject);
            float bestDist = distance;
            var pos = go.transform.position;
            foreach (var e in enemies)
            {
                if (filterImmortal)
                {
                    var st = GetState(e);
                    if (st != null && st.Immortal) continue;
                }
                float d = Vector3.Distance(pos, e.transform.position);
                if (d <= bestDist) { bestDist = d; best = e; }
            }
            if (best == null) return false;
            this._targets[go] = best;
            this.StoreCandidates(go, new List<GameObject>(enemies));
            return true;
        }

        public bool FindTargetByHitLevel(GameObject go, bool filterImmortal)
        {
            // 简化：HitLevel 语义按"HP 百分比最低优先"（最残血优先补刀）
            var enemies = CollectEnemies(go);
            GameObject best = null;
            float bestPct = float.MaxValue;
            foreach (var e in enemies)
            {
                var st = GetState(e);
                if (st == null) continue;
                if (filterImmortal && st.Immortal) continue;
                float pct = st.HPPercent;
                if (pct < bestPct) { bestPct = pct; best = e; }
            }
            if (best == null) return false;
            this._targets[go] = best;
            return true;
        }

        public bool FindTargetByHartedList(GameObject go, bool filterImmortal)
        {
            var st = GetState(go);
            if (st == null) return false;
            for (int i = 0; i < st.HartedList.Count; i++)
            {
                var e = st.HartedList[i];
                if (e == null) continue;
                if (!IsAlive(e)) { st.HartedList.RemoveAt(i); i--; continue; }
                if (filterImmortal)
                {
                    var es = GetState(e);
                    if (es != null && es.Immortal) continue;
                }
                this._targets[go] = e;
                return true;
            }
            return false;
        }

        public bool FindTargetByNonImmortal(GameObject go)
        {
            var enemies = CollectEnemies(go);
            GameObject best = null;
            float bestDist = float.MaxValue;
            foreach (var e in enemies)
            {
                var st = GetState(e);
                if (st != null && st.Immortal) continue;
                float d = Vector3.Distance(go.transform.position, e.transform.position);
                if (d < bestDist) { bestDist = d; best = e; }
            }
            if (best == null) return false;
            this._targets[go] = best;
            return true;
        }

        public bool SelectTargetBySkillCircle(GameObject go) { return this.FoundTarget(go); }

        public Transform SelectMoveTargetById(GameObject go, int objectid)
        {
            // 实体 id 体系待接入（P9-6 业务数据结构），暂不支持按 id 选目标
            return null;
        }

        public Transform SelectBuffTarget(GameObject go)
        {
            // Buff 目标选择归 P9-4.4；当前选宿主自身
            return go != null ? go.transform : null;
        }

        public Transform SelectItemTarget(GameObject go) { return null; }

        // ============================================================
        //  目标选择
        // ============================================================

        public bool DoSelectNearest(GameObject go)
        {
            var cands = this.GetCandidates(go);
            if (cands == null || cands.Count == 0) return this.FoundTarget(go);
            var pos = go.transform.position;
            GameObject best = null;
            float bestDist = float.MaxValue;
            foreach (var c in cands)
            {
                if (c == null || !IsAlive(c)) continue;
                float d = Vector3.Distance(pos, c.transform.position);
                if (d < bestDist) { bestDist = d; best = c; }
            }
            if (best == null) return false;
            this._targets[go] = best;
            return true;
        }

        public bool DoSelectFarthest(GameObject go)
        {
            var cands = this.GetCandidates(go);
            if (cands == null || cands.Count == 0) return this.FoundTarget(go);
            var pos = go.transform.position;
            GameObject best = null;
            float bestDist = float.MinValue;
            foreach (var c in cands)
            {
                if (c == null || !IsAlive(c)) continue;
                float d = Vector3.Distance(pos, c.transform.position);
                if (d > bestDist) { bestDist = d; best = c; }
            }
            if (best == null) return false;
            this._targets[go] = best;
            return true;
        }

        public bool DoSelectRandomTarget(GameObject go)
        {
            var cands = this.GetCandidates(go);
            if (cands == null || cands.Count == 0) return this.FoundTarget(go);
            var alive = new List<GameObject>();
            foreach (var c in cands)
                if (c != null && IsAlive(c)) alive.Add(c);
            if (alive.Count == 0) return false;
            this._targets[go] = alive[Random.Range(0, alive.Count)];
            return true;
        }

        public bool DoSelectInOrder(GameObject go)
        {
            var cands = this.GetCandidates(go);
            if (cands == null || cands.Count == 0) return this.FoundTarget(go);
            foreach (var c in cands)
            {
                if (c != null && IsAlive(c))
                {
                    this._targets[go] = c;
                    return true;
                }
            }
            return false;
        }

        public bool DoSelectRandom(GameObject go)
        {
            return this.DoSelectRandomTarget(go);
        }

        public void ClearTarget(Transform transform)
        {
            if (transform != null) this._targets.Remove(transform.gameObject);
        }

        public bool ResetTargets(GameObject go)
        {
            this._targets.Remove(go);
            this._candidates.Remove(go);
            return true;
        }

        public bool ResetHartedList(GameObject go)
        {
            var st = GetState(go);
            if (st != null) st.HartedList.Clear();
            return true;
        }

        // ============================================================
        //  移动
        // ============================================================

        public bool NavToTarget(GameObject go, GameObject target)
        {
            if (go == null || target == null) return true;
            var pos = go.transform.position;
            var dir = target.transform.position - pos;
            float dist = dir.magnitude;
            if (dist <= ArriveDist) return true;
            float step = this.GetMoveSpeed(go) * Time.deltaTime;
            go.transform.position = pos + dir.normalized * Mathf.Min(step, dist - ArriveDist);
            return false; // 业务约定：Failure = 进行中
        }

        public bool FindNavPath(GameObject go) { return true; } // 寻路系统待接入，直接视为路径可用

        public bool ActionMove(GameObject go, Vector3 dir, Vector3 dest, float speed)
        {
            if (go == null) return true;
            float speedVal = speed > 0f ? speed : this.GetMoveSpeed(go);
            var pos = go.transform.position;
            var step = dest - pos;
            float dist = step.magnitude;
            if (dist <= 0.05f) return true;
            pos += step.normalized * Mathf.Min(speedVal * Time.deltaTime, dist);
            go.transform.position = pos;
            return false;
        }

        public bool ActionNav(GameObject go, Vector3 dest) { return this.ActionMove(go, Vector3.zero, dest, 0f); }

        public bool ActionRotate(GameObject go, float degree, float speed)
        {
            if (go == null) return true;
            go.transform.Rotate(0f, degree, 0f);
            return true; // 简化：一次性转到位（旋转演出归表现层）
        }

        public bool RotateToTarget(GameObject go)
        {
            var t = this.GetTarget(go);
            if (go == null || t == null) return true;
            var dir = t.transform.position - go.transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.001f)
                go.transform.rotation = Quaternion.LookRotation(dir);
            return true;
        }

        public bool UpdateNavigation(GameObject go) { return true; }

        // ============================================================
        //  技能/攻击
        // ============================================================

        /// <summary>施法核心：CD 中拒绝；成功则写施法状态 + 启动 CD。返回是否成功。</summary>
        private bool CastCore(GameObject go, GameObject targetgo, string actionName)
        {
            if (go == null) return false;
            var st = GetState(go);
            if (st == null)
            {
                // 无状态组件的宿主：自动补挂（默认技能 id/CD），保证桩迁移期行为树可用
                st = go.AddComponent<XAIEntityState>();
                st.SetHP(100f, 100f);
            }
            int skillId = st.RegisteredSkills.Count > 0 ? st.RegisteredSkills[0] : XAIEntityState.DefaultSkillId;
            if (st.IsInCooldown(skillId)) return false;
            st.BeginCast(skillId, st.DefaultCastDuration);
            st.StartCooldown(skillId);
            this.ThrottledLog(go, actionName + "(技能" + skillId + ")" + (targetgo != null ? "→" + targetgo.name : ""));
            return true;
        }

        public bool SelectSkill(GameObject go, FilterSkillArg skillarg)
        {
            var st = GetState(go);
            if (st == null) return false;
            // 简化：从注册技能中选第一个不在 CD 的
            foreach (var id in st.RegisteredSkills)
            {
                if (!st.IsInCooldown(id))
                {
                    st.SelectedSkillId = id;
                    st.SkillChoosed = true;
                    return true;
                }
            }
            return false;
        }

        public bool TryCastInstallSkill(GameObject go, GameObject targetgo) { return this.CastCore(go, targetgo, "释放安装技"); }
        public bool TryCastLearnedSkill(GameObject go, GameObject targetgo) { return this.CastCore(go, targetgo, "释放已学技"); }
        public bool TryCastPhysicalSkill(GameObject go, GameObject targetgo) { return this.CastCore(go, targetgo, "普攻"); }
        public bool DoCastSkill(GameObject go, GameObject targetgo) { return this.CastCore(go, targetgo, "施放技能"); }

        public bool CastDashSkill(GameObject go)
        {
            var st = GetState(go);
            if (st == null) return false;
            if (st.IsInCooldown(-1)) return false; // 冲刺以 skillId=-1 记 CD
            st.StartCooldown(-1);
            this.ThrottledLog(go, "冲刺");
            return true;
        }

        public bool CastQTESkill(GameObject go)
        {
            var st = GetState(go);
            if (st == null || st.QTEState == XQTEState.None) return false; // 无 QTE 状态不可施放
            return this.CastCore(go, null, "QTE技");
        }

        public bool StopCastingSkill(GameObject go)
        {
            var st = GetState(go);
            if (st != null) st.EndCast();
            return true;
        }

        // ============================================================
        //  事件
        // ============================================================

        public bool SendAIEvent(GameObject go, int msgto, int msgtype, int entitytypeid, string msgarg, float delaytime, Vector3 pos)
        {
            // 简化：投递到发起者自身队列。payload 格式与 ReceiveAIEvent 解析约定一致：
            // "msgStr entityTypeId posX posY posZ skillId"（msgStr 不能含空格）
            int skillId = msgarg != null && msgarg.Contains("skill:") ? ParseSkillId(msgarg) : -1;
            string payload = (msgarg ?? "evt") + " " + entitytypeid + " " +
                             pos.x.ToString("R") + " " + pos.y.ToString("R") + " " + pos.z.ToString("R") + " " + skillId;
            this._events.Add(new AIEvent
            {
                Receiver = go,
                MsgType = msgtype,
                FireTime = Time.time + Mathf.Max(0f, delaytime),
                Payload = payload,
            });
            return true;
        }

        private static int ParseSkillId(string msgarg)
        {
            int idx = msgarg.IndexOf("skill:");
            if (idx < 0) return -1;
            int v;
            int.TryParse(msgarg.Substring(idx + 6).Trim(), out v);
            return v;
        }

        public string ReceiveAIEvent(GameObject go, int msgType, bool Deprecate)
        {
            // 过期事件清理 + 取匹配队首
            AIEvent found = null;
            for (int i = 0; i < this._events.Count; i++)
            {
                var e = this._events[i];
                if (Time.time < e.FireTime) continue;
                if (e.Receiver != go || e.MsgType != msgType) continue;
                found = e;
                this._events.RemoveAt(i);
                break;
            }
            // 无匹配事件：返回 string.Empty（业务 Task 判 Empty 为 Failure，不可返回 null——会 NRE）
            if (found == null)
            {
                // 顺带清理完全过期的事件，防队列膨胀
                this._events.RemoveAll(e => Time.time > e.FireTime + 30f);
                return string.Empty;
            }
            return found.Payload;
        }

        // ============================================================
        //  杂项（归 P9-4.3 技能系统，当前占位）
        // ============================================================

        public bool CallMonster(GameObject go, CallMonsterData data) { this.ThrottledLog(go, "召唤怪物"); return true; }
        public bool CallScript(GameObject go, string script, float delaytime) { this.ThrottledLog(go, "脚本:" + script); return true; }
        public bool AddBuff(int monsterid, int buffid, int buffid2) { return true; } // Buff 归 P9-4.4
        public void RunSubTree(GameObject go, string treename) { this.ThrottledLog(go, "子树:" + treename); }
        public bool PlayFx(GameObject go, string fxname, Vector3 fxpos, float delaytime) { this.ThrottledLog(go, "特效:" + fxname); return true; }
        public bool AIDoodad(GameObject go, int doodadid, int waveid, Vector3 pos, float randompos, float delaytime)
        {
            this.ThrottledLog(go, "AIDoodad:" + doodadid);
            return true;
        }
    }
}
