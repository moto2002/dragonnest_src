using System;
using System.Collections.Generic;
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>释放拒绝原因。</summary>
    public enum XSkillCastReject
    {
        Ok = 0,
        EmptySlot = 1,
        CoolingDown = 2,
        OutOfRange = 3,
        Busy = 4,
        /// <summary>MP 不足（S3）。</summary>
        NoMana = 5,
        /// <summary>仅组合链/系统路径可触发（原版 ForCombinedOnly，槽位不可直接起手）。</summary>
        ForCombinedOnly = 6,
    }

    /// <summary>
    /// S1 玩家技能控制器：6 槽、冷却、施法互斥、取消裁决、输入缓冲、霸体。
    /// 纯 C#，由宿主每帧 Tick；不直接操作 GameObject。
    /// </summary>
    public sealed class PlayerSkillController
    {
        private const int SlotCount = 6;
        private const float BufferTtl = 0.25f;
        /// <summary>近战最小判定距离：原版部分普攻 Cast_Range_Upper 仅 1.7m，小于交战距离，击退后会无法出手。</summary>
        private const float MinMeleeRange = 2f;

        private readonly SkillEntry[] _slots = new SkillEntry[SlotCount];
        private readonly ISkillRuntime[] _runtimes = new ISkillRuntime[SlotCount];
        /// <summary>不占槽位的临时技能运行时（冲锋中接技能），按脚本 id 缓存。</summary>
        private readonly Dictionary<string, ISkillRuntime> _extras = new Dictionary<string, ISkillRuntime>();
        private ISkillRuntime _active;
        private int _bufferedSlot = -1;
        private float _bufferRemaining;

        /// <summary>总开关。</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>
        /// 宿主当前所处的原版 QTE 状态集合（位集合，位序号 = <see cref="XQTEState"/> 值，0=普通）。
        /// 非 0 时由技能的 CanCastAt_QTE 位掩码按位与裁决能否施放
        /// （冲锋中 21/22、浮空受击 1~10 等硬锁定状态）。
        /// </summary>
        public int QTEStateMask { get; set; }

        /// <summary>当前目标距离（由宿主每帧写入，用于 Cast_Range_Upper 判定）。</summary>
        public float TargetDistance { get; set; }

        public SkillEntry[] Slots => _slots;

        public ISkillRuntime ActiveRuntime => _active;

        public XSkillStateMachine ActiveMachine => _active != null ? _active.Machine : null;

        /// <summary>当前施法流程（P1-3：裁决/状态查询统一走 ISkillFlow）。</summary>
        public ISkillFlow ActiveFlow => _active != null ? _active.Flow : null;

        /// <summary>取指定槽的运行时（宿主挂接表现/冷却事件用；空槽返回 null）。</summary>
        public ISkillRuntime GetRuntime(int slot)
        {
            return slot >= 0 && slot < SlotCount ? _runtimes[slot] : null;
        }

        public event Action<int, SkillEntry> OnCast;
        public event Action<int, XSkillSegment, SkillEntry> OnHit;
        /// <summary>换段（段序号, 段数据, 所属技能）：宿主据此播放该段动画。</summary>
        public event Action<int, XSkillSegment, SkillEntry> OnSegment;
        public event Action<int, XSkillCastReject> OnRejected;

        /// <summary>运行时创建完成（槽位与临时技能都走这里）：宿主在此挂判定/表现 sink 与曲线采样。</summary>
        public event Action<ISkillRuntime, SkillEntry> RuntimePrepared;

        /// <summary>MP 池（为空则不做 MP 限制，兼容旧测试/无 MP 场景）。</summary>
        public XManaPool Mana { get; set; }

        /// <summary>技能 MP 消耗解析；为空使用 XManaPool.DefaultCost。</summary>
        public Func<SkillEntry, float> ManaCostResolver { get; set; }

        /// <summary>MP 变化（当前值, 上限）。</summary>
        public event Action<float, float> OnManaChanged;

        public PlayerSkillController() { }

        /// <summary>按职业绑定 6 槽（技能库无数据时保留空槽，由宿主回退）。</summary>
        public PlayerSkillController(int classTag, IReadOnlyList<string> preferredIds = null)
        {
            this.RebindClass(classTag, preferredIds);
        }

        /// <summary>切换职业：重建 6 槽并清零冷却。</summary>
        public void RebindClass(int classTag, IReadOnlyList<string> preferredIds = null)
        {
            Bind(SkillLibrary.GetSlots(classTag, preferredIds));
        }

        /// <summary>直接用外部槽位绑定（测试/自定义配装）。</summary>
        public void Bind(SkillEntry[] slots)
        {
            for (int i = 0; i < SlotCount; i++)
            {
                _slots[i] = slots != null && i < slots.Length ? slots[i] : null;
                _runtimes[i] = null;
                if (_slots[i] == null || _slots[i].Data == null) continue;

                int slot = i;
                var runtime = XSkillRuntimeFactory.Create(_slots[i].Data);
                SkillEntry bound = _slots[i];
                runtime.Machine.OnHit += (index, segment) => OnHit?.Invoke(slot, segment, bound);
                runtime.Machine.OnSegmentStarted += (index, segment) => OnSegment?.Invoke(index, segment, bound);
                _runtimes[i] = runtime;
            }
            _active = null;
            _bufferedSlot = -1;
            _bufferRemaining = 0f;
        }

        public bool TryCastSlot(int slot, out XSkillCastReject reject)
        {
            reject = XSkillCastReject.Ok;
            if (!Enabled || slot < 0 || slot >= SlotCount)
            {
                reject = XSkillCastReject.EmptySlot;
                return false;
            }

            var runtime = _runtimes[slot];
            var entry = _slots[slot];
            if (runtime == null || entry == null)
            {
                reject = XSkillCastReject.EmptySlot;
                return false;
            }

            return this.TryCastRuntime(runtime, entry, slot, false, out reject);
        }

        /// <summary>
        /// 施放不占槽位的技能（原版"冲锋中按攻击键接冲锋斩/冲击拳"）：
        /// 运行时就地创建并缓存，判定/冷却/MP/距离规则与槽位技能一致。
        /// slot 传 -1（HUD 不显示其冷却）。
        /// qteChain=true 表示由 QTE 位掩码接续（冲锋斩→冲锋连击）：接续许可已由掩码给出，
        /// 不再受前一个技能的 CanReplacedby / CanCancelAt 限制，并让前一个技能正常进入冷却。
        /// </summary>
        public bool TryCastExtra(SkillEntry entry, bool qteChain, out XSkillCastReject reject)
        {
            reject = XSkillCastReject.Ok;
            if (!Enabled || entry == null || entry.Data == null)
            {
                reject = XSkillCastReject.EmptySlot;
                return false;
            }

            if (!_extras.TryGetValue(entry.SkillId, out ISkillRuntime runtime))
            {
                runtime = XSkillRuntimeFactory.Create(entry.Data);
                SkillEntry bound = entry;
                runtime.Machine.OnHit += (index, segment) => OnHit?.Invoke(-1, segment, bound);
                runtime.Machine.OnSegmentStarted += (index, segment) => OnSegment?.Invoke(index, segment, bound);
                _extras[entry.SkillId] = runtime;
                this.RuntimePrepared?.Invoke(runtime, bound);
            }

            return this.TryCastRuntime(runtime, entry, -1, qteChain, out reject);
        }

        private bool TryCastRuntime(ISkillRuntime runtime, SkillEntry entry, int slot, bool qteChain, out XSkillCastReject reject)
        {
            reject = XSkillCastReject.Ok;

            // 原版 CanCastAt_QTE 位掩码：非普通状态下只有掩码包含当前状态的技能可施放
            // （冲锋中只能接冲锋斩/冲击拳这类脚本，普攻等其它技能一律拒绝）
            if (!this.AllowsQTE(entry))
            {
                reject = XSkillCastReject.Busy;
                OnRejected?.Invoke(slot, reject);
                return false;
            }

            bool replacing = _active != null && !ReferenceEquals(_active, runtime);
            bool startCooldown = qteChain;
            if (replacing && !qteChain && !CanReplace(_active.Flow, runtime, out startCooldown))
            {
                reject = XSkillCastReject.Busy;
                this.Buffer(slot);
                OnRejected?.Invoke(slot, reject);
                return false;
            }

            // 先确认新技能可放，再取消旧技能，避免白丢当前技能。
            if (runtime.Flow.IsCoolingDown)
            {
                reject = XSkillCastReject.CoolingDown;
                OnRejected?.Invoke(slot, reject);
                return false;
            }

            // 原版 ForCombinedOnly（118 条组合链子段/dash/jump 系）：
            // 不从技能栏槽位直接起手，只能经组合链推进、QTE 接续（TryCastExtra）或
            // 系统路径（冲刺键等）触发。槽位兜底拒绝，QTE 接续（slot=-1）不受限。
            if (slot >= 0 && entry.Raw != null && entry.Raw.forCombinedOnly)
            {
                reject = XSkillCastReject.ForCombinedOnly;
                OnRejected?.Invoke(slot, reject);
                return false;
            }

            // 技能末段（*_end2，原版 17~19 阶段位接续）是父技能的收招：
            // 不二次扣蓝、也不做距离校验（父技能射程往往远大于末段自身 Cast_Range_Upper，
            // 如 火球术 10m / 末段 5m；同一技能两阶段重复扣蓝会导致末段直接 NoMana）。
            bool isSkillEnd = entry.SkillId != null && entry.SkillId.EndsWith("_end2");

            // MP 校验放在距离校验前：蓝不够时无论距离都直接拒绝（S3）
            float manaCost = isSkillEnd ? 0f : this.ResolveManaCost(entry);
            if (manaCost > 0f && Mana != null && Mana.Current + 0.0001f < manaCost)
            {
                reject = XSkillCastReject.NoMana;
                OnRejected?.Invoke(slot, reject);
                return false;
            }

            float maxRange = entry.Raw != null ? entry.Raw.castRangeUpper : 0f;
            if (maxRange < MinMeleeRange) maxRange = MinMeleeRange;
            // NeedTarget=false（原版显式 1151 条，如学者重磅炸弹）：不需要目标，不做距离校验
            bool needTarget = entry.Raw == null || entry.Raw.needTarget;
            // 原版 Cast_Range_Lower（脑电波投射 lower=2）：目标过近同样拒绝（区间 [Lower, Upper]）
            float minRange = entry.Raw != null ? entry.Raw.castRangeLower : 0f;
            if (!isSkillEnd && needTarget && minRange > 0f && TargetDistance < minRange - 0.01f)
            {
                reject = XSkillCastReject.OutOfRange;
                OnRejected?.Invoke(slot, reject);
                return false;
            }
            if (!isSkillEnd && needTarget && TargetDistance > maxRange + 0.01f)
            {
                reject = XSkillCastReject.OutOfRange;
                OnRejected?.Invoke(slot, reject);
                return false;
            }

            // 先让新技能起手成功，再取消旧技能，避免新技能无段数据时白丢当前技能。
            if (!runtime.TryCast(out _))
            {
                reject = XSkillCastReject.Busy;
                OnRejected?.Invoke(slot, reject);
                return false;
            }

            if (replacing) _active.Cancel(startCooldown);

            // 起手成功后才扣蓝，避免被拒时白扣（S3）
            if (manaCost > 0f && Mana != null)
            {
                Mana.TrySpend(manaCost);
                OnManaChanged?.Invoke(Mana.Current, Mana.Max);
            }

            _active = runtime;
            _bufferedSlot = -1;
            _bufferRemaining = 0f;
            OnCast?.Invoke(slot, entry);
            return true;
        }

        /// <summary>普攻输入：当前 JA 施法中推进连招，否则按 slot0 释放。</summary>
        public bool TryAttackInput(string direction, out string reason)
        {
            reason = null;
            if (!Enabled) return false;

            if (_active != null && _active.Type == XSkillType.JACombo && _active.Flow.IsCasting)
                return _active.TryInput(XSkillInput.Attack(direction), out reason);

            if (this.TryCastSlot(0, out var reject)) return true;
            reason = reject.ToString();
            return false;
        }

        /// <summary>
        /// 外部取消当前施法（dash 打断、QTE 取消、宿主死亡等）；返回是否真的取消了。
        /// startCooldown=true 时按技能自身冷却结算（原版 CanCancelAt 语义沿用调用方判断）。
        /// </summary>
        public bool CancelActive(bool startCooldown)
        {
            if (_active == null) return false;
            _active.Flow.Cancel(startCooldown);
            _active = null;
            _bufferedSlot = -1;
            _bufferRemaining = 0f;
            return true;
        }

        public void Tick(float deltaTime)
        {
            if (deltaTime < 0f) deltaTime = 0f;
            for (int i = 0; i < SlotCount; i++) _runtimes[i]?.Tick(deltaTime);
            // 临时技能（冲锋接技能）也要推进，否则其状态机停在 WindUp
            foreach (var extra in _extras.Values) extra.Tick(deltaTime);

            if (_active != null && !_active.Flow.IsCasting) _active = null;

            if (_bufferRemaining > 0f)
            {
                // 先尝试释放：本帧技能恰好结束且缓冲未过期时不应被丢弃
                if (_active == null && _bufferedSlot >= 0)
                {
                    int slot = _bufferedSlot;
                    _bufferedSlot = -1;
                    _bufferRemaining = 0f;
                    this.TryCastSlot(slot, out _);
                }
                else
                {
                    _bufferRemaining -= deltaTime;
                    if (_bufferRemaining <= 0f) _bufferedSlot = -1;
                }
            }
        }

        /// <summary>玩家受击：仅可打断等级才中断（霸体/无敌不打断）。</summary>
        public void NotifyPlayerHit()
        {
            if (_active == null) return;
            _active.Flow.Interrupt();
            if (!_active.Flow.IsCasting) _active = null;
        }

        public bool IsMoveLocked => _active != null && _active.Flow.IsMoveLocked;

        public bool IsTurnLocked => _active != null && _active.Flow.IsTurnLocked;

        public float RotateSpeed => _active != null && _active.Flow.Data.Logical != null ? _active.Flow.Data.Logical.Rotate_Speed : 0f;

        /// <summary>当前受击响应等级（无施法则为 Cease）。</summary>
        public XStrickenResponse StrickenMask => _active != null ? _active.Flow.StrickenMask : XStrickenResponse.Cease;

        public float CooldownRemaining(int slot)
        {
            var runtime = slot >= 0 && slot < SlotCount ? _runtimes[slot] : null;
            return runtime != null ? runtime.Flow.CooldownRemaining : 0f;
        }

        public float CooldownTotal(int slot)
        {
            var runtime = slot >= 0 && slot < SlotCount ? _runtimes[slot] : null;
            return runtime != null ? runtime.Flow.Data.Cooldown : 0f;
        }

        public float Cooldown01(int slot)
        {
            float total = this.CooldownTotal(slot);
            return total > 0f ? Mathf.Clamp01(this.CooldownRemaining(slot) / total) : 0f;
        }

        /// <summary>Buff 减冷却：作用于指定槽。</summary>
        public void ReduceCooldown(int slot, float seconds)
        {
            var runtime = slot >= 0 && slot < SlotCount ? _runtimes[slot] : null;
            runtime?.Flow.ReduceCooldown(seconds);
        }

        // ============================================================
        //  裁决 / 缓冲
        // ============================================================

        private static bool CanReplace(ISkillFlow current, ISkillRuntime next, out bool startCooldown)
        {
            startCooldown = false;
            if (current.CanCancelNow)
            {
                startCooldown = true;
                return true;
            }

            int mask = current.Data.Logical != null ? current.Data.Logical.CanReplacedby : 0;
            if (mask < 0) return true;
            if (mask == 0) return false;

            int bit = next.Type == XSkillType.JACombo ? 1 : (next.Type == XSkillType.Ultra ? 4 : 2);
            return (mask & bit) != 0;
        }

        /// <summary>技能 MP 消耗：宿主可覆盖，默认按技能类别取值。</summary>
        private float ResolveManaCost(SkillEntry entry)
        {
            if (entry == null) return 0f;
            if (ManaCostResolver != null) return Mathf.Max(0f, ManaCostResolver(entry));
            return XManaPool.DefaultCost(entry.Category);
        }

        /// <summary>普通状态不限制；硬锁定状态（冲刺/受击）必须与原版 CanCastAt_QTE 掩码有交集。</summary>
        private bool AllowsQTE(SkillEntry entry)
        {
            if (this.QTEStateMask == 0) return true;
            XSkillLogicalData logical = entry != null && entry.Data != null ? entry.Data.Logical : null;
            return logical != null && logical.CanCastAtQTEAny(this.QTEStateMask);
        }

        private void Buffer(int slot)
        {
            if (_active == null) return;
            if (_active.Flow.Phase != XSkillPhase.Recovery && _active.Flow.Phase != XSkillPhase.ComboWait) return;
            _bufferedSlot = slot;
            _bufferRemaining = BufferTtl;
        }
    }
}
