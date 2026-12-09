using System;
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>
    /// JA 连招运行时（P9-4.9）：输入序列 → 覆盖键 → 目标段。
    /// 支持 A→AA→AAA 线性连招、AB 分支、8 方向多段覆盖与连击保留（ComboStrength）。
    /// </summary>
    public sealed class XJAComboRuntime : XSkillRuntimeBase
    {
        public XJAComboRuntime(XSkillData data) : base(data)
        {
        }

        public override XSkillType Type => XSkillType.JACombo;

        /// <summary>当前输入序列（起手段覆盖键开始，如 A → AA → AAA）。</summary>
        public string InputSequence { get; private set; } = string.Empty;

        public override bool TryCast(out string reason)
        {
            if (!base.TryCast(out reason)) return false;

            this.InputSequence = this.KeyOf(0);
            this.ComboStrength = 1;
            return true;
        }

        public override bool TryInput(XSkillInput input, out string reason)
        {
            if (input.Button == XSkillInputButton.QTE)
            {
                return base.TryInput(input, out reason);
            }

            if (!this.Machine.IsCasting)
            {
                reason = "未在施法";
                return false;
            }

            // 8 方向多段覆盖优先。
            int directionIndex = this.ResolveDirection(input.Direction);
            if (directionIndex >= 0)
            {
                if (!this.Machine.TryAdvanceSegment(directionIndex, out reason)) return false;
                this.InputSequence += input.Button == XSkillInputButton.Special ? "B" : "A";
                this.ComboStrength++;
                return true;
            }

            string token = input.Button == XSkillInputButton.Special ? "B" : "A";
            string candidate = this.InputSequence + token;
            int index;
            if (!this.ResolveNext(candidate, out index))
            {
                // 上一轮已结束或无法续接时，以新键重新起头。
                candidate = token;
                if (!this.ResolveNext(candidate, out index))
                {
                    reason = "无匹配指令 " + candidate;
                    return false;
                }
            }

            if (!this.Machine.TryAdvanceSegment(index, out reason)) return false;

            this.InputSequence = candidate;
            this.ComboStrength++;
            return true;
        }

        protected override void ResetMechanics()
        {
            base.ResetMechanics();
            this.InputSequence = string.Empty;
        }

        /// <summary>段的覆盖键；为空时按 JaOverrideMap 段序推导（A/AA/AAA/...）。</summary>
        public string KeyOf(int index)
        {
            if (this.Data.Segments == null || index < 0 || index >= this.Data.Segments.Count) return null;

            string key = this.Data.Segments[index].OverrideKey;
            if (!string.IsNullOrEmpty(key)) return key;
            if (index < XSkillData.JaOverrideMap.Length) return XSkillData.JaOverrideMap[index];
            return "A" + index;
        }

        private int ResolveDirection(string direction)
        {
            if (!this.Data.MultipleAttackSupported || string.IsNullOrEmpty(direction)) return -1;
            if (this.Data.DirectionOverrides == null) return -1;

            for (int i = 0; i < this.Data.DirectionOverrides.Count; i++)
            {
                XSkillDirectionOverride entry = this.Data.DirectionOverrides[i];
                if (entry == null || entry.Direction != direction) continue;
                if (entry.SegmentIndex >= 0 && entry.SegmentIndex < this.Data.SegmentCount)
                {
                    return entry.SegmentIndex;
                }
            }
            return -1;
        }

        private bool ResolveNext(string candidate, out int index)
        {
            index = -1;
            if (string.IsNullOrEmpty(candidate)) return false;

            // 1) 连招覆盖表：输入序列 → 下一段指令。
            if (this.Data.Ja != null)
            {
                for (int i = 0; i < this.Data.Ja.Count; i++)
                {
                    XJAData ja = this.Data.Ja[i];
                    if (ja == null || ja.Name != candidate) continue;
                    if (ja.End > ja.At
                        && (this.Machine.CastTime < ja.At || this.Machine.CastTime >= ja.End))
                    {
                        continue;
                    }

                    for (int s = 0; s < this.Data.SegmentCount; s++)
                    {
                        if (this.Data.Segments[s].Command == ja.Next_Name)
                        {
                            index = s;
                            return true;
                        }
                    }
                }
            }

            // 2) 覆盖键直接匹配后续段。
            for (int s = this.Machine.SegmentIndex + 1; s < this.Data.SegmentCount; s++)
            {
                if (this.KeyOf(s) == candidate)
                {
                    index = s;
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>主动技能运行时（P9-4.9）：单次施放，支持蓄力/QTE/技能链。</summary>
    public sealed class XArtsRuntime : XSkillRuntimeBase
    {
        public XArtsRuntime(XSkillData data) : base(data)
        {
        }

        public override XSkillType Type => XSkillType.Arts;
    }

    /// <summary>大招运行时（P9-4.9）：单次施放，支持压制玩家与镜头表现（后续任务接入）。</summary>
    public sealed class XUltraRuntime : XSkillRuntimeBase
    {
        public XUltraRuntime(XSkillData data) : base(data)
        {
        }

        public override XSkillType Type => XSkillType.Ultra;
    }

    /// <summary>
    /// 组合技运行时（P9-4.9）：Phase0~9 按时间窗口自动切换，
    /// 也可在阶段窗口内通过输入提前切换；Override_Presentation 随阶段生效。
    /// </summary>
    public sealed class XCombinedRuntime : XSkillRuntimeBase
    {
        public XCombinedRuntime(XSkillData data) : base(data)
        {
        }

        public override XSkillType Type => XSkillType.Combined;

        public int CurrentPhaseIndex { get; private set; } = -1;

        public XCombinedData CurrentPhase =>
            this.CurrentPhaseIndex >= 0 && this.CurrentPhaseIndex < this.Data.Combined.Count
                ? this.Data.Combined[this.CurrentPhaseIndex]
                : null;

        public string CurrentPhaseName => this.CurrentPhase != null ? this.CurrentPhase.Name : null;

        public bool CurrentOverridePresentation =>
            this.CurrentPhase != null && this.CurrentPhase.Override_Presentation;

        public event Action<int, XCombinedData> OnPhaseChanged;

        public override void Tick(float deltaTime)
        {
            base.Tick(deltaTime);
            this.UpdatePhaseByTime();
        }

        public override bool TryInput(XSkillInput input, out string reason)
        {
            if (input.Button == XSkillInputButton.Phase)
            {
                return this.TrySwitchPhase(input.PhaseIndex, out reason);
            }

            return base.TryInput(input, out reason);
        }

        /// <summary>在阶段窗口内提前切到指定阶段。</summary>
        public bool TrySwitchPhase(int index, out string reason)
        {
            if (!this.Machine.IsCasting)
            {
                reason = "未在施法";
                return false;
            }
            if (this.Data.Combined == null || index < 0 || index >= this.Data.Combined.Count)
            {
                reason = "阶段索引越界";
                return false;
            }

            XCombinedData current = this.CurrentPhase;
            if (current != null && current.End > current.At && this.Machine.CastTime > current.End)
            {
                reason = "当前阶段窗口已关闭";
                return false;
            }

            this.SetPhase(index);
            reason = null;
            return true;
        }

        protected override void ResetMechanics()
        {
            base.ResetMechanics();
            this.CurrentPhaseIndex = -1;
        }

        private void UpdatePhaseByTime()
        {
            if (!this.Machine.IsCasting) return;
            if (this.Data.Combined == null) return;

            float castTime = this.Machine.CastTime;
            int found = -1;
            for (int i = 0; i < this.Data.Combined.Count; i++)
            {
                XCombinedData phase = this.Data.Combined[i];
                if (phase == null) continue;
                if (castTime >= phase.At && (phase.End <= phase.At || castTime < phase.End))
                {
                    found = i;
                }
            }

            if (found >= 0 && found != this.CurrentPhaseIndex)
            {
                this.SetPhase(found);
            }
        }

        private void SetPhase(int index)
        {
            this.CurrentPhaseIndex = index;
            this.OnPhaseChanged?.Invoke(index, this.CurrentPhase);
        }
    }
}
