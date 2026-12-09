using System;
using System.Collections.Generic;
using UnityEngine;
using NewFramework.Core;

namespace NewFramework.Combat
{
    /// <summary>
    /// P9-4.9 四类技能运行时自测（固定步长、完全确定）。
    /// 覆盖：TypeToken 工厂、A→AA→AAA、AB 分支、8 方向覆盖、QTE、蓄力三向位移、
    ///       技能链、组合技阶段窗口与 Override_Presentation。
    /// </summary>
    public static class XSkillRuntimeTest
    {
        private const float Dt = 0.02f;

        private static int _pass;
        private static int _total;
        private static readonly List<string> _failures = new List<string>();

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            _failures.Clear();

            TestFactory();
            TestJAChain();
            TestJABranch();
            TestDirectionOverride();
            TestQTE();
            TestCharge();
            TestOriginalChargeCurve();
            TestOriginalChargeUp();
            TestOriginalPostEffect();
            TestPlayerDashCharge();
            TestQtECanDash();
            TestQteKeyHint();
            TestQteStayInAir();
            TestChargeCastMask();
            TestHitFlyAndQte29();
            TestControlledAndEnd2();
            TestArcherQte27();
            TestCameraMotion();
            TestSkillFxPlacement();
            TestMobAndManipulation();
            TestCombinedFxAndIndex();
            TestChainAndCastFields();
            TestScriptHooksRealData();
            TestExstringHook();
            TestComboStageBits();
            TestChain();
            TestCombinedPhases();

            bool ok = _pass == _total;
            string summary = "[P9-4.9] 技能运行时测试 " + (ok ? "PASS " : "FAIL ") + _pass + "/" + _total;
            XDebug.singleton.AddLog(summary);
            for (int i = 0; i < _failures.Count; i++)
                XDebug.singleton.AddErrorLog("[P9-4.9] 失败: " + _failures[i]);
            return summary;
        }

        /// <summary>TypeToken 选择四类运行时。</summary>
        private static void TestFactory()
        {
            Check(XSkillRuntimeFactory.Create(BuildData(XSkillType.JACombo)) is XJAComboRuntime, "JACombo → XJAComboRuntime");
            Check(XSkillRuntimeFactory.Create(BuildData(XSkillType.Arts)) is XArtsRuntime, "Arts → XArtsRuntime");
            Check(XSkillRuntimeFactory.Create(BuildData(XSkillType.Ultra)) is XUltraRuntime, "Ultra → XUltraRuntime");
            Check(XSkillRuntimeFactory.Create(BuildData(XSkillType.Combined)) is XCombinedRuntime, "Combined → XCombinedRuntime");

            XSkillData data = BuildData(XSkillType.Arts);
            Check(data.TypeToken == (int)XSkillType.Arts, "TypeToken 与 Type 一致");

            var runtime = XSkillRuntimeFactory.Create(data);
            Check(runtime.Type == XSkillType.Arts, "运行时 Type 正确");
        }

        /// <summary>A → AA → AAA 线性连招，连击保留计数。</summary>
        private static void TestJAChain()
        {
            XSkillData data = BuildData(XSkillType.JACombo);
            var runtime = new XJAComboRuntime(data);
            string reason;

            Check(runtime.TryCast(out reason), "JA 起手成功");
            Check(runtime.InputSequence == "A", "起手输入序列为 A，实际 " + runtime.InputSequence);
            Check(runtime.ComboStrength == 1, "起手连击强度 1");

            Step(runtime, 0.26f);
            Check(runtime.Phase == XSkillPhase.ComboWait, "第 1 段结束进入连招窗口");
            Check(runtime.TryInput(XSkillInput.Attack(), out reason), "AA 输入被接受: " + reason);

            Step(runtime, 0.02f);
            Check(runtime.Machine.SegmentIndex == 1, "推进到第 2 段，实际 " + runtime.Machine.SegmentIndex);
            Check(runtime.InputSequence == "AA", "输入序列 AA，实际 " + runtime.InputSequence);

            Step(runtime, 0.26f);
            Check(runtime.TryInput(XSkillInput.Attack(), out reason), "AAA 输入被接受: " + reason);
            Step(runtime, 0.02f);
            Check(runtime.Machine.SegmentIndex == 2, "推进到第 3 段，实际 " + runtime.Machine.SegmentIndex);
            Check(runtime.InputSequence == "AAA", "输入序列 AAA，实际 " + runtime.InputSequence);
            Check(runtime.ComboStrength == 3, "连击强度累计为 3，实际 " + runtime.ComboStrength);
        }

        /// <summary>A → AB 分支直接跳到第 3 段。</summary>
        private static void TestJABranch()
        {
            XSkillData data = BuildData(XSkillType.JACombo);
            data.Ja.Add(new XJAData { Name = "AB", Next_Name = "ToJA_3_0" });

            var runtime = new XJAComboRuntime(data);
            string reason;
            runtime.TryCast(out reason);
            Step(runtime, 0.26f);

            Check(runtime.TryInput(XSkillInput.Special(), out reason), "AB 分支输入被接受: " + reason);
            Step(runtime, 0.02f);
            Check(runtime.Machine.SegmentIndex == 2, "AB 跳到第 3 段，实际 " + runtime.Machine.SegmentIndex);
            Check(CurrentSegmentCommand(runtime) == "ToJA_3_0", "当前段指令为 ToJA_3_0");
        }

        /// <summary>8 方向覆盖直接跳到配置段。</summary>
        private static void TestDirectionOverride()
        {
            XSkillData data = BuildData(XSkillType.JACombo);
            data.MultipleAttackSupported = true;
            data.DirectionOverrides.Add(new XSkillDirectionOverride { Direction = "Right", SegmentIndex = 2 });

            var runtime = new XJAComboRuntime(data);
            string reason;
            runtime.TryCast(out reason);
            Step(runtime, 0.26f);

            Check(runtime.TryInput(XSkillInput.Attack("Right"), out reason), "Right 方向输入被接受: " + reason);
            Step(runtime, 0.02f);
            Check(runtime.Machine.SegmentIndex == 2, "Right 覆盖跳到第 3 段，实际 " + runtime.Machine.SegmentIndex);
        }

        /// <summary>QTE 窗口与按键校验。</summary>
        private static void TestQTE()
        {
            XSkillData data = BuildData(XSkillType.Arts);
            data.Logical = new XSkillLogicalData
            {
                QTEData =
                {
                    new XQTEData { QTE = 7, At = 0.05f, End = 0.2f },
                },
            };

            var runtime = new XArtsRuntime(data);
            string reason;
            runtime.TryCast(out reason);

            Step(runtime, 0.04f);
            Check(!runtime.IsQTEWindow, "0.04s 不在 QTE 窗口");
            Check(!runtime.TryInput(XSkillInput.Qte(7), out reason), "窗口外 QTE 被拒绝");

            Step(runtime, 0.02f);
            Check(runtime.IsQTEWindow, "0.06s 进入 QTE 窗口");
            Check(runtime.CurrentQTEKey == 7, "QTE 键为 7");
            Check(!runtime.TryInput(XSkillInput.Qte(8), out reason), "错误按键被拒绝");
            Check(runtime.TryInput(XSkillInput.Qte(7), out reason), "正确按键成功");
            Check(!runtime.TryInput(XSkillInput.Qte(7), out reason), "同一窗口不重复触发");

            Step(runtime, 0.2f);
            Check(!runtime.IsQTEWindow, "0.26s 窗口已关闭");
            Check(!runtime.TryInput(XSkillInput.Qte(7), out reason), "窗口关闭后按键失败");
        }

        /// <summary>蓄力三向位移、旋转与结束贴地。</summary>
        private static void TestCharge()
        {
            XSkillData data = BuildData(XSkillType.Arts);
            data.Charge.Add(new XChargeData
            {
                At = 0f,
                End = 0.3f,
                Offset = 5f,
                Height = 2f,
                Using_Up = true,
                Rotation_Speed = 90f,
                StandOnAtEnd = true,
            });

            var runtime = new XArtsRuntime(data);
            string reason;
            runtime.TryCast(out reason);

            Step(runtime, 0.14f);
            Check(runtime.IsCharging, "0.14s 蓄力中");
            Check(runtime.ChargeOffset.z > 0f && runtime.ChargeOffset.z < 5f, "前向位移进度 " + runtime.ChargeOffset.z);
            Check(runtime.ChargeOffset.y > 0f, "上抛位移生效 " + runtime.ChargeOffset.y);
            Check(runtime.ChargeRotation > 0f, "旋转角累计 " + runtime.ChargeRotation);

            Step(runtime, 0.2f);
            Check(!runtime.IsCharging, "0.34s 蓄力结束");
            Check(Mathf.Abs(runtime.ChargeOffset.z - 5f) < 0.01f, "结束前向位移 5m");
            Check(Mathf.Abs(runtime.ChargeOffset.y) < 0.01f, "StandOnAtEnd 结束时贴地");
            Check(Mathf.Abs(runtime.ChargeProgress - 1f) < 0.01f, "蓄力进度到 1");
        }

        /// <summary>
        /// 原版 Charge 曲线驱动（P11）：曲线末值换算位移距离、曲线时长换算 At/End，
        /// 运行时按原版关键帧推进（普攻 A1 前冲约 0.65m / 1.13s）。
        /// </summary>
        private static void TestOriginalChargeCurve()
        {
            const string path = "Curve/Player_warrior/Player_warrior_attack_A1_forward";
            var curve = NewFramework.OriginalRes.OriginalResLoader.LoadCurve(path);
            Check(curve != null, "原版曲线可加载 " + path);
            if (curve == null) return;

            Check(Mathf.Abs(curve.duration - 1.133f) < 0.02f, "曲线时长 1.133s，实际 " + curve.duration);
            Check(Mathf.Abs(curve.value - 0.646f) < 0.02f, "曲线末值 0.646，实际 " + curve.value);
            Check(Mathf.Abs(curve.Evaluate(0f)) < 0.001f, "t=0 位移为 0");
            Check(Mathf.Abs(curve.Evaluate(curve.duration) - curve.value) < 0.001f, "t=末 位移等于末值");

            var sampler = new OriginalChargeCurveSampler();
            Check(Mathf.Abs(sampler.Sample(path, 0f)) < 0.001f, "采样 t=0 → 0");
            Check(Mathf.Abs(sampler.Sample(path, 1f) - 1f) < 0.001f, "采样 t=1 → 1（归一化）");

            SkillLibrary.Init();
            SkillEntry entry;
            if (!SkillLibrary.TryGet("Player_warrior_attack_A1", out entry) || entry.Data == null)
            {
                Check(false, "技能库未编译 Player_warrior_attack_A1");
                return;
            }
            Check(entry.Data.Charge != null && entry.Data.Charge.Count > 0, "A1 编译出 Charge 数据");
            if (entry.Data.Charge == null || entry.Data.Charge.Count == 0) return;

            XChargeData charge = entry.Data.Charge[0];
            Check(Mathf.Abs(charge.Offset - 0.646f) < 0.02f, "Charge.Offset 取曲线末值，实际 " + charge.Offset);
            Check(Mathf.Abs(charge.End - 1.133f) < 0.02f, "Charge.End 取曲线时长，实际 " + charge.End);

            var runtime = XSkillRuntimeFactory.Create(entry.Data);
            runtime.CurveSampler = new OriginalChargeCurveSampler();
            string reason;
            runtime.TryCast(out reason);
            Step(runtime, 0.6f);
            Check(runtime.IsCharging, "A1 0.6s 仍在前冲");
            Check(runtime.ChargeOffset.z > 0.3f && runtime.ChargeOffset.z <= charge.Offset + 0.02f,
                  "A1 0.6s 前冲位移 " + runtime.ChargeOffset.z);
            Step(runtime, 0.55f);
            Check(Mathf.Abs(runtime.ChargeOffset.z - charge.Offset) < 0.03f,
                  "A1 前冲结束位移 ≈ " + charge.Offset);
        }

        /// <summary>
        /// 原版上抛曲线（P11）：上抛曲线是"离地高度绝对值"，末值往往不是峰值，
        /// 必须按关键帧峰值归一化；后踢类技能峰值 0.432m、末值 0.263m。
        /// </summary>
        private static void TestOriginalChargeUp()
        {
            const string upPath = "Curve/Player_archer/Player_archer_attack_backkick_up";
            var curve = NewFramework.OriginalRes.OriginalResLoader.LoadCurve(upPath);
            Check(curve != null, "原版上抛曲线可加载");
            if (curve == null) return;
            Check(Mathf.Abs(curve.MaxAbsValue() - 0.432f) < 0.02f, "上抛峰值 0.432，实际 " + curve.MaxAbsValue());
            Check(Mathf.Abs(curve.value - 0.263f) < 0.02f, "上抛末值 0.263，实际 " + curve.value);

            var sampler = new OriginalChargeCurveSampler();
            Check(Mathf.Abs(sampler.SamplePeak(upPath, 1f) - curve.value / curve.MaxAbsValue()) < 0.01f,
                  "峰值归一化采样 t=1 等于 末值/峰值");

            SkillLibrary.Init();
            SkillEntry entry;
            if (!SkillLibrary.TryGet("Player_archer_attack_baolieti", out entry) || entry.Data == null
                || entry.Data.Charge == null || entry.Data.Charge.Count == 0)
            {
                Check(false, "技能库未编译 Player_archer_attack_baolieti");
                return;
            }

            XChargeData charge = entry.Data.Charge[0];
            Check(charge.Using_Up, "后踢类技能编译出上抛");
            Check(Mathf.Abs(charge.Height - 0.432f) < 0.02f, "Height 取曲线峰值，实际 " + charge.Height);

            var runtime = XSkillRuntimeFactory.Create(entry.Data);
            runtime.CurveSampler = new OriginalChargeCurveSampler();
            string reason;
            runtime.TryCast(out reason);
            float peak = 0f;
            for (int i = 0; i < 40; i++)
            {
                runtime.Tick(1f / 60f);
                if (runtime.ChargeOffset.y > peak) peak = runtime.ChargeOffset.y;
            }
            Check(peak > 0.35f && peak < 0.50f, "运行时上抛峰值 ≈ 0.43m，实际 " + peak);
        }

        /// <summary>
        /// 原版 CameraPostEffect（径向模糊）：技能脚本里只有 At/End/Effect，
        /// 编译成 CameraPostEffect 事件，窗口时长 = End - At。
        /// </summary>
        private static void TestOriginalPostEffect()
        {
            var raw = NewFramework.OriginalRes.SkillDataLoader.Load("player_warrior_attack_huibizhan");
            Check(raw != null && raw.postEffects != null && raw.postEffects.Count > 0, "回旋斩解析出 CameraPostEffect");
            if (raw == null || raw.postEffects == null || raw.postEffects.Count == 0) return;
            Check(raw.postEffects[0].Effect == "RadialBlur", "效果名为 RadialBlur，实际 " + raw.postEffects[0].Effect);

            SkillLibrary.Init();
            SkillEntry entry;
            if (!SkillLibrary.TryGet("Player_warrior_attack_huibizhan", out entry) || entry.Data == null)
            {
                Check(false, "技能库未编译 Player_warrior_attack_huibizhan");
                return;
            }

            int count = 0;
            XSkillTimelineEvent found = null;
            for (int i = 0; i < entry.Data.Segments.Count; i++)
            {
                var seg = entry.Data.Segments[i];
                for (int k = 0; k < seg.Events.Count; k++)
                {
                    if (seg.Events[k].Type != XSkillEventType.CameraPostEffect) continue;
                    count++;
                    if (found == null) found = seg.Events[k];
                }
            }
            Check(count > 0, "回旋斩编译出 CameraPostEffect 事件");
            if (found == null) return;
            Check(found.Key == "RadialBlur", "事件 Key = RadialBlur");
            Check(Mathf.Abs(found.At - 0.267f) < 0.02f, "事件 At ≈ 0.267，实际 " + found.At);
            Check(Mathf.Abs(found.End - 0.6f) < 0.02f, "事件 End ≈ 0.6，实际 " + found.End);
        }

        /// <summary>
        /// 玩家冲刺（原版按住式）：位移在子技能 player_*_charge 上，
        /// 单位校准为 速度 = Offset / End = 300 / 60 = 5 单位/秒（世界单位＝米），
        /// 曲线只调制形状，总位移精确等于 Offset。
        /// </summary>
        private static void TestPlayerDashCharge()
        {
            SkillEntry entry;
            if (!SkillLibrary.TryGetForced("player_warrior_charge", out entry) || entry.Data == null
                || entry.Data.Charge == null || entry.Data.Charge.Count == 0)
            {
                Check(false, "强制加载 player_warrior_charge 失败");
                return;
            }

            XChargeData charge = entry.Data.Charge[0];
            Check(Mathf.Abs(charge.Offset - 300f) < 0.01f, "冲刺 Offset=300，实际 " + charge.Offset);
            Check(Mathf.Abs(charge.End - 60f) < 0.01f, "冲刺 End=60 未被曲线时长覆盖，实际 " + charge.End);
            Check(Mathf.Abs(charge.Offset / charge.End - 5f) < 0.01f, "校准速度 5 单位/秒");
            Check(Mathf.Abs(entry.Data.Cooldown - 10f) < 0.01f, "冲刺冷却 10s，实际 " + entry.Data.Cooldown);

            var runtime = XSkillRuntimeFactory.Create(entry.Data);
            runtime.CurveSampler = new OriginalChargeCurveSampler();
            string reason;
            runtime.TryCast(out reason);
            Step(runtime, 2f);
            Check(Mathf.Abs(runtime.ChargeOffset.z - 10f) < 0.5f,
                  "按住 2s 位移 ≈ 10m，实际 " + runtime.ChargeOffset.z);
            Check(runtime.IsCasting, "冲刺可维持（End=60s）");
        }

        /// <summary>
        /// 原版 QTE 状态：QTE=20 是 CanDash（技能期间可被冲刺取消），来自技能脚本
        /// &lt;Logical&gt;&lt;QTEData&gt;&lt;QTE&gt;20&lt;/QTE&gt; 的窗口。
        /// 普攻 A1 的 QTE=13，不在此列，因此不能被 dash 取消。
        /// </summary>
        /// <summary>
        /// 原版 QTE_Key 运行时映射（提示链路）：QTE_Key 是接续目标的提示按键编号
        /// （腾空调正 被击飞瞬间 bit4 键 1 / 急闪 受击硬直 bits1~3 键 1 / 回避斩 受击链 bits1~11 键 10）。
        /// BuildQteHint 按 CanCastAt_QTE 找可接技能并拼出提示文本，无可接技能返回 null。
        /// </summary>
        private static void TestQteKeyHint()
        {
            SkillLibrary.Init();

            // 弓手被击飞瞬间（HitFlyPresent=4）：腾空调正（QTE_Key=1）可接，提示带按键 1
            string fly = SkillLibrary.BuildQteHint(2, 1 << (int)XQTEState.HitFlyPresent);
            Check(!string.IsNullOrEmpty(fly) && fly.StartsWith("QTE") && fly.Contains("按键 1"),
                  "QTE 提示：击飞位接腾空调正（按键 1），实际 " + (fly ?? "null"));

            // 弓手受击硬直（HitBackPresent=1）：急闪（键 1）/回避斩（键 10）均可接，按名排序取急闪
            string back = SkillLibrary.BuildQteHint(2, 1 << (int)XQTEState.HitBackPresent);
            Check(!string.IsNullOrEmpty(back) && back.Contains("按键 1"),
                  "QTE 提示：受击位接急闪（按键 1），实际 " + (back ?? "null"));

            // 编译链路：yanjiangchuoci 的 QTE_Key=10 透传到 Logical
            SkillEntry yanjiang;
            if (SkillLibrary.TryGet("player_academic_attack_yanjiangchuoci", out yanjiang)
                && yanjiang != null && yanjiang.Data != null && yanjiang.Data.Logical != null)
                Check(yanjiang.Data.Logical.QTE_Key == 10, "QTE 提示：yanjiangchuoci QTE_Key=10 编译透传");
            else
                Check(false, "QTE 提示：yanjiangchuoci 未编译");

            // 掩码 0（普通状态）不构造提示
            Check(SkillLibrary.BuildQteHint(1, 0) == null, "QTE 提示：掩码 0 返回 null");
        }

        private static void TestQtECanDash()
        {
            SkillLibrary.Init();

            SkillEntry entry;
            if (!SkillLibrary.TryGet("Player_archer_attack_baolieti", out entry) || entry.Data == null)
            {
                Check(false, "加载爆裂踢失败");
                return;
            }

            var rt = XSkillRuntimeFactory.Create(entry.Data);
            rt.CurveSampler = new OriginalChargeCurveSampler();
            string reason;
            rt.TryCast(out reason);
            Step(rt, 0.2f);
            Check(rt.Machine != null && rt.Machine.CanDashNow, "爆裂踢 0.2s 处于 CanDash 窗口（QTE=20）");
            Step(rt, 1.2f);
            Check(rt.Machine != null && !rt.Machine.CanDashNow, "爆裂踢 1.4s 已离开 CanDash 窗口");

            SkillEntry a1;
            if (SkillLibrary.TryGet("Player_warrior_attack_A1", out a1) && a1.Data != null)
            {
                var rt2 = XSkillRuntimeFactory.Create(a1.Data);
                rt2.TryCast(out reason);
                Step(rt2, 0.2f);
                Check(rt2.Machine != null && !rt2.Machine.CanDashNow, "普攻 A1（QTE=13）不可被冲刺取消");
            }
        }

        /// <summary>
        /// 原版 QTE=24（StayInAir）：弓箭手双飞腿 0.167~0.933s 为空中窗口，
        /// 表现层据此屏蔽地面移动/追击，并在窗口结束后补播落地动画。
        /// </summary>
        private static void TestQteStayInAir()
        {
            SkillLibrary.Init();
            SkillEntry entry;
            if (!SkillLibrary.TryGet("Player_archer_attack_shuangfeitui", out entry) || entry.Data == null)
            {
                Check(false, "加载双飞腿失败");
                return;
            }

            var rt = XSkillRuntimeFactory.Create(entry.Data);
            rt.CurveSampler = new OriginalChargeCurveSampler();
            string reason;
            rt.TryCast(out reason);

            Step(rt, 0.2f);
            Check(rt.Machine != null && rt.Machine.Data.Logical.QTEActive((int)XQTEState.StayInAir, rt.Machine.CastTime),
                  "双飞腿 0.2s 处于空中窗口（QTE=24）");

            Step(rt, 0.9f);
            Check(rt.Machine != null && !rt.Machine.Data.Logical.QTEActive((int)XQTEState.StayInAir, rt.Machine.CastTime),
                  "双飞腿 1.1s 已离开空中窗口");
        }

        /// <summary>
        /// 原版 CanCastAt_QTE 位掩码：冲锋中（22=ChargeState）只放行掩码含该位的技能
        /// （战士冲锋斩/冲击拳），普攻等其余技能一律被拒；冲锋斩按 Ja 链接到冲锋连击。
        /// </summary>
        private static void TestChargeCastMask()
        {
            SkillLibrary.Init();
            Check(NewFramework.OriginalRes.SkillDataLoader.PeekCanCastAtQTE("player_warrior_attack_chongfengzhan") == 4194304,
                  "冲锋斩原版掩码 = bit22");

            SkillEntry dashAttack = null;
            Check(SkillLibrary.TryGet("player_warrior_attack_chongfengzhan", out dashAttack) && dashAttack.Data != null,
                  "加载冲锋斩");
            if (dashAttack == null || dashAttack.Data == null || dashAttack.Data.Logical == null)
            {
                Check(false, "冲锋斩缺少逻辑数据");
                return;
            }

            XSkillLogicalData logical = dashAttack.Data.Logical;
            Check(logical.CanCastAtQTE((int)XQTEState.ChargeState), "冲锋斩允许在 ChargeState(22) 施放");
            Check(!logical.CanCastAtQTE((int)XQTEState.DashState), "冲锋斩不允许在 DashState(21) 施放");

            // 冲锋斩自身声明 DashAttackState(23) 窗口，该窗口内可接冲锋连击
            bool hasWindow23 = false;
            if (logical.QTEData != null)
                for (int i = 0; i < logical.QTEData.Count; i++)
                    if (logical.QTEData[i] != null && logical.QTEData[i].QTE == (int)XQTEState.DashAttackState
                        && logical.QTEData[i].End > logical.QTEData[i].At)
                        hasWindow23 = true;
            Check(hasWindow23, "冲锋斩脚本含 DashAttackState(23) 窗口");

            SkillEntry next;
            Check(SkillLibrary.TryGet("player_warrior_attack_chongfenglianji", out next) && next.Data != null
                  && next.Data.Logical != null
                  && next.Data.Logical.CanCastAtQTE((int)XQTEState.DashAttackState),
                  "冲锋连击掩码包含 DashAttackState(23)");

            SkillEntry plain;
            Check(SkillLibrary.TryGet("player_warrior_attack_a1", out plain) && plain.Data != null
                  && plain.Data.Logical != null && !plain.Data.Logical.CanCastAtQTE((int)XQTEState.ChargeState),
                  "普攻 A1 不允许在冲锋中施放");

            SkillEntry found;
            Check(SkillLibrary.TryGetCastableAtQTE(1, 1 << (int)XQTEState.ChargeState, out found)
                  && found != null && found.SkillId == "player_warrior_attack_chongfengzhan",
                  "冲锋中可接技能 = 冲锋斩");
            Check(!SkillLibrary.TryGetCastableAtQTE(1, 1 << (int)XQTEState.DashState, out found),
                  "战士没有 DashState(21) 接续技能");
            Check(SkillLibrary.TryGetCastableAtQTE(1, 1 << (int)XQTEState.DashAttackState, out found)
                  && found != null && found.SkillId == "player_warrior_attack_chongfenglianji",
                  "冲锋攻击中默认可接 = 冲锋连击");
            Check(SkillLibrary.TryGetCastableAtQTE(1, 1 << (int)XQTEState.DashAttackState, out found,
                                                   "player_warrior_attack_tifeilianji")
                  && found != null && found.SkillId == "player_warrior_attack_tifeilianji",
                  "Ja 接续名可消除歧义（冲击拳→踢飞连击）");

            var ctrl = new PlayerSkillController();
            ctrl.Bind(new[] { dashAttack, null, null, null, null, null });
            XSkillCastReject reject;
            ctrl.QTEStateMask = 1 << (int)XQTEState.ChargeState;
            Check(ctrl.TryCastSlot(0, out reject), "ChargeState 下槽位可施放冲锋斩");
            ctrl.QTEStateMask = 1 << (int)XQTEState.DashState;
            Check(!ctrl.TryCastSlot(0, out reject) && reject == XSkillCastReject.Busy,
                  "DashState 下同一技能被位掩码拒绝");

            // 冲锋斩 → 冲锋连击：掩码接续不受 CanReplacedby(0) 限制
            var extraCtrl = new PlayerSkillController();
            extraCtrl.QTEStateMask = 1 << (int)XQTEState.ChargeState;
            Check(extraCtrl.TryCastExtra(dashAttack, false, out reject), "不占槽位的冲锋接技能可起手");
            Check(extraCtrl.ActiveRuntime != null && extraCtrl.ActiveMachine != null,
                  "冲锋接技能成为当前施法运行时");
            extraCtrl.QTEStateMask = 1 << (int)XQTEState.DashAttackState;
            Check(extraCtrl.TryCastExtra(next, true, out reject), "QTE 接续可打断冲锋斩进入冲锋连击");
            Check(extraCtrl.ActiveRuntime != null && ReferenceEquals(extraCtrl.ActiveRuntime.Data, next.Data),
                  "当前施法已切换为冲锋连击");
        }

        /// <summary>
        /// 浮空受击位（原版 XQTEState 1~10）：冲刺/受身技的掩码是 6/7/8（浮空/起身/翻滚），
        /// 以及 QTE=29（双飞腿追击窗口）→ 鹰击长空。
        /// </summary>
        private static void TestHitFlyAndQte29()
        {
            SkillLibrary.Init();

            // 冲刺：掩码 1049024 = bit20(CanDash) + bit6/7/8（浮空受击系列）
            SkillEntry dash;
            Check(SkillLibrary.TryGetForced("player_warrior_dash", out dash) && dash.Data != null && dash.Data.Logical != null,
                  "加载战士 dash");
            if (dash != null && dash.Data != null && dash.Data.Logical != null)
            {
                XSkillLogicalData d = dash.Data.Logical;
                Check(d.CanCastAtQTE((int)XQTEState.HitFlyStraight), "dash 允许浮空受击(6)");
                Check(d.CanCastAtQTE((int)XQTEState.HitFlyGetup), "dash 允许浮空起身(7)");
                Check(!d.CanCastAtQTE((int)XQTEState.HitFlyLand), "dash 不允许落地硬直(5)");
                Check(d.CanCastAtQTEAny((1 << (int)XQTEState.HitFlyStraight) | (1 << (int)XQTEState.CanDash)),
                      "浮空+可冲刺的复合状态位按位与放行");
            }

            SkillEntry qishen;
            Check(SkillLibrary.TryGet("player_warrior_attack_qishenzhan", out qishen) && qishen.Data != null
                  && qishen.Data.Logical != null
                  && qishen.Data.Logical.CanCastAtQTEAny(1 << (int)XQTEState.HitFlyStraight),
                  "气身斩可在浮空受击(6)时受身");

            var hitCtrl = new PlayerSkillController();
            hitCtrl.Bind(new[] { qishen, null, null, null, null, null });
            XSkillCastReject reject;
            hitCtrl.QTEStateMask = 1 << (int)XQTEState.HitFlyStraight;
            Check(hitCtrl.TryCastSlot(0, out reject), "浮空受击位放行受身技");
            var hitCtrl2 = new PlayerSkillController();
            hitCtrl2.Bind(new[] { qishen, null, null, null, null, null });
            hitCtrl2.QTEStateMask = 1 << (int)XQTEState.HitBackPresent;
            Check(!hitCtrl2.TryCastSlot(0, out reject) && reject == XSkillCastReject.Busy,
                  "被击退硬直(1)不放行受身技");

            // QTE=29：双飞腿声明 StayInAir(24) + 29 两个窗口，鹰击长空掩码只有 bit29
            SkillEntry feat;
            Check(SkillLibrary.TryGet("player_archer_attack_shuangfeitui", out feat) && feat.Data != null,
                  "加载双飞腿");
            if (feat == null || feat.Data == null || feat.Data.Logical == null)
            {
                Check(false, "双飞腿缺少逻辑数据");
                return;
            }

            var rt = XSkillRuntimeFactory.Create(feat.Data);
            string reason;
            rt.TryCast(out reason);
            Step(rt, 0.6f);
            float t = rt.Machine.CastTime;
            Check(feat.Data.Logical.QTEActive((int)XQTEState.StayInAir, t), "双飞腿 0.6s 处于空中窗口(24)");
            Check(feat.Data.Logical.QTEActive(29, t), "双飞腿 0.6s 处于追击窗口(29)");

            SkillEntry yjc;
            Check(SkillLibrary.TryGet("player_archer_attack_yingjichangkong", out yjc) && yjc.Data != null
                  && yjc.Data.Logical != null && yjc.Data.Logical.CanCastAtQTE(29),
                  "鹰击长空掩码 = bit29");

            int mask = (1 << (int)XQTEState.StayInAir) | (1 << 29);
            SkillEntry pick;
            Check(SkillLibrary.TryGetCastableAtQTE(2, mask, out pick) && pick != null
                  && pick.SkillId == "player_archer_attack_yingjichangkong",
                  "24/29 同时成立时按高位优先接鹰击长空");
        }

        /// <summary>
        /// 状态位 11/12（原版枚举未命名，掩码反推：11=眩晕、12=定身）与 17~19（技能末段 *_end2）。
        /// </summary>
        private static void TestControlledAndEnd2()
        {
            SkillLibrary.Init();
            const int stunBit = 1 << 11;
            const int rootBit = 1 << 12;

            SkillEntry gedang;
            Check(SkillLibrary.TryGet("player_cleric_attack_zidonggedang", out gedang) && gedang.Data != null
                  && gedang.Data.Logical != null
                  && gedang.Data.Logical.CanCastAtQTEAny(stunBit) && gedang.Data.Logical.CanCastAtQTEAny(rootBit),
                  "自动格挡掩码含眩晕(11)/定身(12)");
            SkillEntry huibi;
            Check(SkillLibrary.TryGet("player_archer_attack_huibizhan", out huibi) && huibi.Data != null
                  && huibi.Data.Logical != null
                  && huibi.Data.Logical.CanCastAtQTEAny(stunBit) && !huibi.Data.Logical.CanCastAtQTEAny(rootBit),
                  "回避斩含眩晕(11)不含定身(12)");

            SkillEntry pick;
            Check(SkillLibrary.TryGetCastableAtQTE(4, stunBit, out pick) && pick != null
                  && pick.SkillId == "player_cleric_attack_zidonggedang",
                  "牧师眩晕态可接自动格挡");
            Check(SkillLibrary.TryGetCastableAtQTE(2, stunBit, out pick) && pick != null
                  && pick.SkillId == "player_archer_attack_huibizhan",
                  "弓箭手眩晕态可接回避斩");

            SkillEntry plain;
            SkillLibrary.TryGet("player_warrior_attack_a1", out plain);
            var stunCtrl = new PlayerSkillController();
            stunCtrl.Bind(new[] { plain, null, null, null, null, null });
            stunCtrl.QTEStateMask = stunBit;
            XSkillCastReject reject;
            Check(!stunCtrl.TryCastSlot(0, out reject) && reject == XSkillCastReject.Busy,
                  "眩晕中普攻被位掩码拒绝");

            // 17~19：技能末段（*_end2）由父技能窗口声明，只作接续
            SkillEntry huoqiu;
            Check(SkillLibrary.TryGet("player_sorceress_attack_huoqiu", out huoqiu) && huoqiu.Data != null
                  && huoqiu.Data.Logical != null, "加载火球术");
            if (huoqiu != null && huoqiu.Data != null && huoqiu.Data.Logical != null)
            {
                var rt = XSkillRuntimeFactory.Create(huoqiu.Data);
                string reason;
                rt.TryCast(out reason);
                Step(rt, 1.0f);
                Check(huoqiu.Data.Logical.QTEActive(17, rt.Machine.CastTime), "火球术 1.0s 处于末段窗口(17)");
            }

            Check(!SkillLibrary.TryGetCastableAtQTE(3, 1 << 16, out pick), "末段位 16 在法师无对应技能");
            Check(SkillLibrary.TryGetCastableAtQTE(3, 1 << 17, out pick) && pick != null
                  && pick.SkillId == "player_sorceress_attack_huoqiu_end2", "末段位 17 → 火球术_end2");
            Check(SkillLibrary.TryGetCastableAtQTE(3, 1 << 19, out pick) && pick != null
                  && pick.SkillId == "player_sorceress_attack_huoqiu_ex_end2", "末段位 19 → 火球术EX_end2");
            Check(SkillLibrary.TryGetCastableAtQTE(5, 1 << 18, out pick) && pick != null
                  && pick.SkillId == "player_academic_attack_chaodazhongbangzhadan_end2",
                  "末段位 18 → 超大型炸弹_end2");

            // 原版 6 条末段链路：父技能声明阶段位，按父技能 id 精确接自己的末段
            Check(SkillDeclaresWindow("player_sorceress_attack_huoqiu", 17), "火球术声明末段窗口 17");
            Check(SkillDeclaresWindow("player_sorceress_attack_huoqiu_ex", 19), "火球术EX声明末段窗口 19");
            Check(SkillDeclaresWindow("player_sorceress_attack_junengjiguang_ex", 18), "聚能激光EX声明末段窗口 18");
            Check(SkillDeclaresWindow("player_academic_attack_penshe", 17), "穿透射击声明末段窗口 17");
            Check(SkillDeclaresWindow("player_academic_attack_penshe_ex", 17), "穿透射击EX声明末段窗口 17");
            Check(SkillDeclaresWindow("player_academic_attack_chaodazhongbangzhadan", 18), "超大型炸弹声明末段窗口 18");
            Check(SkillDeclaresWindow("player_academic_attack_chaodazhongbangzhadan_ex", 19), "超大型炸弹EX声明末段窗口 19");

            Check(EndChainMatches(3, "player_sorceress_attack_huoqiu", 17, "player_sorceress_attack_huoqiu_end2"),
                  "火球术 → 火球术_end2");
            Check(EndChainMatches(3, "player_sorceress_attack_huoqiu_ex", 19, "player_sorceress_attack_huoqiu_ex_end2"),
                  "火球术EX → 火球术EX_end2");
            Check(EndChainMatches(3, "player_sorceress_attack_junengjiguang_ex", 18,
                                  "player_sorceress_attack_junengjiguang_ex_end2"), "聚能激光EX → 自己的末段");
            Check(EndChainMatches(5, "player_academic_attack_penshe", 17, "player_academic_attack_penshe_end2"),
                  "穿透射击 → 穿透射击_end2");
            Check(EndChainMatches(5, "player_academic_attack_penshe_ex", 17, "player_academic_attack_penshe_ex_end2"),
                  "穿透射击EX → 自己的末段（不串到普通版）");
            Check(EndChainMatches(5, "player_academic_attack_chaodazhongbangzhadan", 18,
                                  "player_academic_attack_chaodazhongbangzhadan_end2"), "超大型炸弹 → 自己的末段");
            Check(EndChainMatches(5, "player_academic_attack_chaodazhongbangzhadan_ex", 19,
                                  "player_academic_attack_chaodazhongbangzhadan_ex_end2"), "超大型炸弹EX → 自己的末段");

            // 末段接续跳过距离校验（父技能射程 10m，末段自身 5m）
            SkillEntry farEnd;
            if (SkillLibrary.TryGetCastableAtQTE(3, 1 << 17, out farEnd, null, "player_sorceress_attack_huoqiu")
                && farEnd != null)
            {
                var farCtrl = new PlayerSkillController { TargetDistance = 8f };
                Check(farCtrl.TryCastExtra(farEnd, true, out reject), "末段接续不受自身 Cast_Range_Upper 限制");

                // 末段是父技能的收招，不二次扣蓝
                var manaPool = new XManaPool();
                manaPool.SetMax(100f, true);
                var manaCtrl = new PlayerSkillController { Mana = manaPool };
                float before = manaPool.Current;
                bool castOk = manaCtrl.TryCastExtra(farEnd, true, out reject);
                Check(castOk && Mathf.Approximately(manaPool.Current, before), "末段不二次消耗 MP");
            }
            else
            {
                Check(false, "取火球术末段失败");
            }

            // 末段技能不进 6 槽
            var slots = SkillLibrary.GetSlots(3);
            bool anyEnd2 = false;
            for (int i = 0; i < slots.Length; i++)
                if (slots[i] != null && slots[i].SkillId.EndsWith("_end2")) anyEnd2 = true;
            Check(!anyEnd2, "末段技能不进入 6 槽");

            // 带末段的父技能可以进 6 槽（否则末段机制在实战中没有入口）
            var prefSlots = SkillLibrary.GetSlots(3, new[]
            {
                "player_sorceress_attack_huoqiu", "player_sorceress_attack_huoqiu_ex",
            });
            bool slotHuoqiu = false, slotHuoqiuEx = false;
            for (int i = 0; i < prefSlots.Length; i++)
            {
                if (prefSlots[i] == null) continue;
                if (prefSlots[i].SkillId == "player_sorceress_attack_huoqiu") slotHuoqiu = true;
                if (prefSlots[i].SkillId == "player_sorceress_attack_huoqiu_ex") slotHuoqiuEx = true;
            }
            Check(slotHuoqiu && slotHuoqiuEx, "末段父技能按优选进槽");

            if (SkillLibrary.TryGetCastableAtQTE(3, 1 << 17, out pick) && pick != null)
            {
                var ctrl = new PlayerSkillController();
                Check(ctrl.TryCastExtra(pick, true, out reject), "末段技能可作接续起手");
                Check(ctrl.ActiveRuntime != null && ReferenceEquals(ctrl.ActiveRuntime.Data, pick.Data),
                      "当前施法 = 末段技能");
            }
        }

        /// <summary>
        /// QTE=27：玩家侧"捆绑射击 / 飓风舞进行中 → 可接双飞腿"。
        /// 25（goblin firedash）/26（velskud onelight）/30（velskud 普攻）只出现在怪物与 NPC 脚本，
        /// 玩家侧没有施放者，不进玩家状态位。
        /// </summary>
        private static void TestArcherQte27()
        {
            SkillLibrary.Init();

            Check(SkillDeclaresWindow("player_archer_attack_kunbangsheji", 27), "捆绑射击声明 27 窗口");
            Check(SkillDeclaresWindow("player_archer_attack_jufengwu", 27), "飓风舞声明 27 窗口");

            SkillEntry feat, kunbang;
            Check(SkillLibrary.TryGet("player_archer_attack_shuangfeitui", out feat) && feat.Data != null
                  && feat.Data.Logical != null && feat.Data.Logical.CanCastAtQTE(27), "双飞腿掩码 = bit27");
            Check(SkillLibrary.TryGet("player_archer_attack_kunbangsheji", out kunbang) && kunbang.Data != null
                  && kunbang.Data.Logical != null, "加载捆绑射击");

            if (kunbang != null && kunbang.Data != null && kunbang.Data.Logical != null)
            {
                var rt = XSkillRuntimeFactory.Create(kunbang.Data);
                string reason;
                rt.TryCast(out reason);
                Step(rt, 0.6f);
                Check(kunbang.Data.Logical.QTEActive(27, rt.Machine.CastTime), "捆绑射击 0.6s 处于 27 窗口");
            }

            SkillEntry pick;
            Check(SkillLibrary.TryGetCastableAtQTE(2, 1 << 27, out pick, null, "player_archer_attack_kunbangsheji")
                  && pick != null && pick.SkillId == "player_archer_attack_shuangfeitui",
                  "捆绑射击(27) → 双飞腿");
            Check(SkillLibrary.TryGetCastableAtQTE(2, 1 << 27, out pick, null, "player_archer_attack_jufengwu")
                  && pick != null && pick.SkillId == "player_archer_attack_shuangfeitui",
                  "飓风舞(27) → 双飞腿");
        }

        /// <summary>
        /// 技能运镜（原版 CameraMotion）：脚本 Motion3D 指向 anims/Main_Camera_*.oanim.json，
        /// 编译进 XSkillData.CameraMotion，并按"根节点 + Main_Camera 子节点"采样合成相机姿态。
        /// </summary>
        private static void TestCameraMotion()
        {
            SkillLibrary.Init();

            SkillEntry entry;
            Check(SkillLibrary.TryGet("player_archer_attack_baolieti", out entry) && entry.Data != null,
                  "加载爆裂踢（带运镜）");
            if (entry == null || entry.Data == null)
            {
                Check(false, "爆裂踢缺少数据");
                return;
            }

            NewFramework.Combat.Presentation.XCameraMotionData cm = entry.Data.CameraMotion;
            Check(cm != null, "爆裂踢编译出 CameraMotion");
            if (cm == null)
            {
                Check(false, "CameraMotion 为空");
                return;
            }

            Check(cm.ClipName == "Main_Camera_archer_backKick", "运镜资源名 " + cm.ClipName);
            Check(cm.LookAt_Target, "运镜 LookAt_Target = true");
            Check(cm.Coordinate == NewFramework.CameraSystem.XCameraMotionSpace.World, "运镜 Coordinate = World");

            var anim = NewFramework.OriginalRes.OriginalResLoader.LoadAnim(cm.ClipName);
            Check(anim != null, "运镜相机动画可加载");
            if (anim == null) return;

            Vector3 rootPos, localPos;
            Quaternion rootRot, localRot;
            Check(NewFramework.CameraSystem.XCameraSkillMotion.TrySamplePose(
                      anim, 0.1f, out rootPos, out rootRot, out localPos, out localRot),
                  "采样相机根/子节点姿态");
            Check(Mathf.Abs(localPos.y - 2.44542f) < 0.02f, "0.1s 相机轨道 y 2.445，实际 " + localPos.y.ToString("F3"));
            Check(Mathf.Abs(localPos.z - 0.56457f) < 0.02f, "0.1s 相机轨道 z 0.565，实际 " + localPos.z.ToString("F3"));
            Check(Mathf.Abs(rootPos.y - 0.8f) < 0.02f, "根节点高度 0.8，实际 " + rootPos.y.ToString("F3"));

            // 根节点 -90°X：局部 y（2.445）是身后距离，局部 z（0.565）叠加根高度 0.8 → 1.365
            Vector3 world = NewFramework.CameraSystem.XCameraSkillMotion.ComposePosition(
                Vector3.zero, Quaternion.identity, rootPos, rootRot, localPos);
            Check(Mathf.Abs(-world.z - 2.44542f) < 0.03f, "合成身后距离 2.445，实际 " + (-world.z).ToString("F3"));
            Check(Mathf.Abs(world.y - 1.36457f) < 0.03f, "合成高度 1.365，实际 " + world.y.ToString("F3"));

            // 动画自带旋转的合成校验：原版这些 clip 的旋转轨道本身就正对锚点
            // （<LookAt_Target> 缺省时按 true 处理，两条路径结果一致）
            SkillEntry noLook;
            Check(SkillLibrary.TryGet("player_cleric_attack_dunchong", out noLook)
                  && noLook.Data != null && noLook.Data.CameraMotion != null, "加载冲锋（带运镜）");
            if (noLook != null && noLook.Data != null && noLook.Data.CameraMotion != null)
            {
                NewFramework.Combat.Presentation.XCameraMotionData dm = noLook.Data.CameraMotion;
                Check(dm.LookAt_Target, "冲锋 LookAt_Target 缺省 = true");
                var danim = NewFramework.OriginalRes.OriginalResLoader.LoadAnim(dm.ClipName);
                Check(danim != null, "冲锋相机动画可加载");
                if (danim != null)
                {
                    Vector3 rp, lp;
                    Quaternion rr, lr;
                    Check(NewFramework.CameraSystem.XCameraSkillMotion.TrySamplePose(
                              danim, danim.duration * 0.5f, out rp, out rr, out lp, out lr),
                          "采样冲锋相机姿态");
                    Vector3 p = NewFramework.CameraSystem.XCameraSkillMotion.ComposePosition(
                        Vector3.zero, Quaternion.identity, rp, rr, lp);
                    Quaternion q = NewFramework.CameraSystem.XCameraSkillMotion.ComposeRotation(
                        Quaternion.identity, rr, lr);
                    Vector3 aim = new Vector3(0f, rp.y, 0f) - p;
                    float dot = Vector3.Dot(q * Vector3.forward, aim.normalized);
                    Check(dot > 0.999f, "动画旋转正对锚点 dot=" + dot.ToString("F3"));
                }
            }

            // Coordinate 三态映射：Self 技能不应被误判成 World
            SkillEntry selfEntry;
            Check(SkillLibrary.TryGet("player_cleric_attack_liansuoshandian", out selfEntry)
                  && selfEntry.Data != null && selfEntry.Data.CameraMotion != null
                  && selfEntry.Data.CameraMotion.Coordinate == NewFramework.CameraSystem.XCameraMotionSpace.Self,
                  "连锁闪电 Coordinate = Self");

            // 连段：各段没有自己的运镜时回退到技能级同一对象 → 播放层可按引用判断"继续播、不重启"
            var combo = new XSkillData { Name = "combo_motion_probe" };
            combo.CameraMotion = new NewFramework.Combat.Presentation.XCameraMotionData
            {
                Motion3D = "Animation/Main_Camera/Main_Camera_Idle",
            };
            combo.SegmentCameraMotion.Add(null);
            combo.SegmentCameraMotion.Add(null);
            Check(ReferenceEquals(combo.GetSegmentCameraMotion(0), combo.CameraMotion)
                  && ReferenceEquals(combo.GetSegmentCameraMotion(1), combo.CameraMotion),
                  "连段各段回退到同一运镜对象");

            // 相机回正（原版 CameraTurnBack）：技能结束后转回角色背后的时长
            Check(Mathf.Abs(entry.Data.CameraTurnBack - 1.5f) < 0.01f,
                  "编译：爆裂踢 CameraTurnBack=1.5，实际 " + entry.Data.CameraTurnBack.ToString("F2"));
            SkillEntry punish;
            Check(SkillLibrary.TryGet("player_warrior_attack_chengjiebo", out punish) && punish.Data != null
                  && Mathf.Abs(punish.Data.CameraTurnBack - 5f) < 0.01f, "编译：惩罚攻击 CameraTurnBack=5");
            SkillEntry qiu;
            Check(SkillLibrary.TryGet("player_sorceress_attack_huoqiu_ex", out qiu) && qiu.Data != null
                  && Mathf.Abs(qiu.Data.CameraTurnBack - 2.5f) < 0.01f, "编译：火球术EX CameraTurnBack=2.5");
            SkillEntry chong;
            Check(SkillLibrary.TryGet("player_cleric_attack_chongjizhishou", out chong) && chong.Data != null
                  && Mathf.Abs(chong.Data.CameraTurnBack - 1f) < 0.01f, "编译：脚本缺 CameraTurnBack 缺省 1");
            var dashRaw = NewFramework.OriginalRes.SkillDataLoader.Load("player_archer_dash");
            Check(dashRaw != null && Mathf.Abs(dashRaw.cameraTurnBack - 0.1f) < 0.01f,
                  "解析：冲刺 CameraTurnBack=0.1");
        }

        /// <summary>
        /// 原版 XFxData 放置字段：偏移 / 缩放 / 挂目标（TargetBased）/ 贴地 / Destroy_Delay。
        /// 这些字段此前只解析 Fx/At/End/Bone/Follow，摆放参数全丢。
        /// </summary>
        private static void TestSkillFxPlacement()
        {
            var duchi = NewFramework.OriginalRes.SkillDataLoader.Load("player_academic_attack_duchi");
            Check(duchi != null && duchi.fxScales != null && duchi.fxScales.Count == duchi.fxs.Count
                  && duchi.fxOffsets != null && duchi.fxOffsets.Count == duchi.fxs.Count,
                  "解析：FX 偏移/缩放列表与 fxs 平行");
            if (duchi != null && duchi.fxScales != null && duchi.fxScales.Count > 1)
            {
                Check(Mathf.Abs(duchi.fxScales[1].x - 1.1f) < 0.01f,
                      "解析：毒刺 Clip03 ScaleX=1.1，实际 " + duchi.fxScales[1].x.ToString("F2"));
                Check(Mathf.Abs(duchi.fxOffsets[1].z - 4f) < 0.01f,
                      "解析：毒刺 Clip03 OffsetZ=4，实际 " + duchi.fxOffsets[1].z.ToString("F2"));
            }

            var stick = NewFramework.OriginalRes.SkillDataLoader.Load("player_archer_attack_feikonglianshe_ex");
            bool stickOk = false;
            if (stick != null && stick.fxStickToGround != null)
                for (int i = 0; i < stick.fxStickToGround.Count; i++) stickOk |= stick.fxStickToGround[i];
            Check(stickOk, "解析：空中连射 StickToGround=true");

            var homing = NewFramework.OriginalRes.SkillDataLoader.Load("player_archer_attack_zhuizongjian");
            bool targetOk = false;
            if (homing != null && homing.fxTargetBased != null)
                for (int i = 0; i < homing.fxTargetBased.Count; i++) targetOk |= homing.fxTargetBased[i];
            Check(targetOk, "解析：追踪箭 Type=TargetBased");

            var destroy = NewFramework.OriginalRes.SkillDataLoader.Load("player_academic_attack_bingzhushifang");
            bool destroyOk = false;
            if (destroy != null && destroy.fxDestroyDelays != null)
                for (int i = 0; i < destroy.fxDestroyDelays.Count; i++)
                    if (Mathf.Abs(destroy.fxDestroyDelays[i] - 1f) < 0.01f) destroyOk = true;
            Check(destroyOk, "解析：冰柱释放 Destroy_Delay=1");

            // 受击 FX：Fx_Follow（只显式写 false）/ Fx_StickToGround
            var sanlian = NewFramework.OriginalRes.SkillDataLoader.Load("player_academic_attack_sanlianshe");
            bool hitNoFollow = false;
            if (sanlian != null && sanlian.hits != null)
                for (int i = 0; i < sanlian.hits.Count; i++) hitNoFollow |= !sanlian.hits[i].Fx_Follow;
            Check(hitNoFollow, "解析：受击 FX Fx_Follow=false");

            var jufeng = NewFramework.OriginalRes.SkillDataLoader.Load("player_archer_attack_jufengwu_end");
            bool hitStick = false;
            if (jufeng != null && jufeng.hits != null)
                for (int i = 0; i < jufeng.hits.Count; i++) hitStick |= jufeng.hits[i].Fx_StickToGround;
            Check(hitStick, "解析：受击 FX Fx_StickToGround=true");
        }

        /// <summary>
        /// 原版 Mob（召唤物）与 Manipulation（位移操控）字段（P9-4.77/4.78）：
        /// 解析 → 编译成时间轴事件 → 表现层消费。
        /// </summary>
        private static void TestMobAndManipulation()
        {
            // 召唤：学者连珠之塔（真实脚本 Mob At≈0.867 / TemplateID 252 / OffsetZ 2）
            SkillLibrary.Init();
            SkillEntry mobEntry;
            if (SkillLibrary.TryGet("player_academic_attack_lianjuzhita", out mobEntry) && mobEntry.Data != null)
            {
                XSkillTimelineEvent mobEvent = null;
                var seg = mobEntry.Data.Segments[0];
                for (int i = 0; i < seg.Events.Count; i++)
                    if (seg.Events[i].Type == XSkillEventType.Mob) { mobEvent = seg.Events[i]; break; }

                Check(mobEvent != null, "编译：连珠之塔含 Mob 事件");
                var mob = mobEvent != null ? mobEvent.Payload as NewFramework.Combat.Presentation.XMobUnitData : null;
                Check(mob != null && mob.TemplateID == 252,
                      "编译：Mob TemplateID=252，实际 " + (mob != null ? mob.TemplateID.ToString() : "null"));
                Check(mob != null && Mathf.Abs(mob.At - 0.867f) < 0.02f,
                      "编译：Mob At≈0.867，实际 " + (mob != null ? mob.At.ToString("F3") : "null"));
                Check(mob != null && Mathf.Abs(mob.Offset_At_Z - 2f) < 0.01f,
                      "解析：Mob OffsetZ=2，实际 " + (mob != null ? mob.Offset_At_Z.ToString("F2") : "null"));
                Check(mob != null && !mob.LifewithinSkill, "解析：Mob 缺省不随技能销毁");
            }
            else
            {
                Check(false, "技能库未编译 player_academic_attack_lianjuzhita");
            }

            // 位移操控：魔法师召唤黑洞（_hero 变体不在技能名册，走强制加载）
            SkillEntry manEntry;
            if (SkillLibrary.TryGetForced("player_sorceress_attack_zhaohuanheidong_hero", out manEntry) && manEntry.Data != null)
            {
                XSkillTimelineEvent manEvent = null;
                var seg = manEntry.Data.Segments[0];
                for (int i = 0; i < seg.Events.Count; i++)
                    if (seg.Events[i].Type == XSkillEventType.Manipulation) { manEvent = seg.Events[i]; break; }

                Check(manEvent != null, "编译：黑洞含 Manipulation 事件");
                Check(manEvent != null && manEvent.HasEnd && Mathf.Abs(manEvent.End - 2.433f) < 0.02f,
                      "编译：Manipulation 为 At~End 持续事件");
                var man = manEvent != null ? manEvent.Payload as NewFramework.Combat.Presentation.XManipulationData : null;
                Check(man != null && Mathf.Abs(man.OffsetZ - 7f) < 0.01f,
                      "解析：黑洞 OffsetZ=7，实际 " + (man != null ? man.OffsetZ.ToString("F2") : "null"));
                Check(man != null && Mathf.Abs(man.Degree - 360f) < 0.01f, "解析：黑洞 Degree=360");
                Check(man != null && Mathf.Abs(man.Radius - 3f) < 0.01f && Mathf.Abs(man.Force - 2f) < 0.01f,
                      "解析：黑洞 Radius=3 Force=2");
            }
            else
            {
                Check(false, "未编译 player_sorceress_attack_zhaohuanheidong_hero");
            }
        }

        /// <summary>
        /// 原版 XFxData.Combined / XBaseData.Index（P9-4.79）：
        /// 火球术是 TypeToken=3 组合技，两条 FX 都声明 Combined=true；
        /// 组合阶段按 Index 排序（0=start / 1=loop / 2=end）。
        /// </summary>
        private static void TestCombinedFxAndIndex()
        {
            var raw = NewFramework.OriginalRes.SkillDataLoader.Load("player_sorceress_attack_huoqiu");
            Check(raw != null && raw.fxCombined != null && raw.fxs != null && raw.fxCombined.Count == raw.fxs.Count,
                  "解析：FX Combined 列表与 fxs 平行");
            bool allCombined = raw != null && raw.fxCombined != null && raw.fxCombined.Count > 0;
            if (raw != null && raw.fxCombined != null)
                for (int i = 0; i < raw.fxCombined.Count; i++) allCombined &= raw.fxCombined[i];
            Check(allCombined, "解析：火球术 FX 全部 Combined=true");

            SkillEntry huoqiu;
            if (SkillLibrary.TryGet("player_sorceress_attack_huoqiu", out huoqiu) && huoqiu.Data != null)
            {
                Check(huoqiu.Data.Type == XSkillType.Combined, "编译：火球术为组合技");
                var phases = huoqiu.Data.Combined;
                Check(phases != null && phases.Count == 3, "编译：火球术 3 个组合阶段");
                if (phases != null && phases.Count == 3)
                {
                    Check(phases[0].Index == 0 && phases[1].Index == 1 && phases[2].Index == 2,
                          "编译：组合阶段按 Index 升序");
                    Check(phases[0].Name != null && phases[0].Name.EndsWith("_start", System.StringComparison.Ordinal)
                          && phases[1].Name != null && phases[1].Name.EndsWith("_loop", System.StringComparison.Ordinal)
                          && phases[2].Name != null && phases[2].Name.EndsWith("_end", System.StringComparison.Ordinal),
                          "编译：阶段顺序 start → loop → end");
                }
            }
            else
            {
                Check(false, "技能库未编译 player_sorceress_attack_huoqiu");
            }
        }

        /// <summary>
        /// 原版 Chain（技能链）与顶层施法字段（P9-4.80）：
        /// 重磅炸弹 0.5s → Monster_duck_bomb（TemplateID 251）；
        /// NeedTarget/SkillPosition/Cast_Range_Lower 解析。
        /// </summary>
        private static void TestChainAndCastFields()
        {
            var bomb = NewFramework.OriginalRes.SkillDataLoader.Load("player_academic_attack_zhongbangzhadan");
            Check(bomb != null && bomb.chain != null, "解析：重磅炸弹含 Chain");
            if (bomb != null && bomb.chain != null)
            {
                Check(Mathf.Abs(bomb.chain.At - 0.5f) < 0.01f,
                      "解析：Chain At=0.5，实际 " + bomb.chain.At.ToString("F2"));
                Check(bomb.chain.TemplateID == 251,
                      "解析：Chain TemplateID=251，实际 " + bomb.chain.TemplateID);
                Check(bomb.chain.Name == "Monster_duck_bomb", "解析：Chain Name=Monster_duck_bomb");
            }
            Check(bomb != null && !bomb.needTarget, "解析：重磅炸弹 NeedTarget=false");

            SkillEntry entry;
            if (SkillLibrary.TryGet("player_academic_attack_zhongbangzhadan", out entry) && entry.Data != null)
            {
                Check(entry.Data.Chain != null, "编译：Data.Chain 已接入");
                var runtime = XSkillRuntimeFactory.Create(entry.Data) as XSkillRuntimeBase;
                Check(runtime != null, "运行时：创建重磅炸弹运行时");
                if (runtime != null)
                {
                    XCastChain fired = null;
                    runtime.OnChain += c => fired = c;
                    string reason;
                    runtime.TryCast(out reason);
                    Step(runtime, 0.55f);
                    Check(fired != null && fired.Name == "Monster_duck_bomb",
                          "运行时：0.5s 触发技能链");
                }
            }
            else
            {
                Check(false, "技能库未编译 player_academic_attack_zhongbangzhadan");
            }

            // 其余顶层字段：只解析，无引擎消费方可考
            var shou = NewFramework.OriginalRes.SkillDataLoader.Load("player_academic_attack_naodianbotoushe");
            Check(shou != null && Mathf.Abs(shou.castRangeLower - 2f) < 0.01f,
                  "解析：Cast_Range_Lower=2");
            var a2 = NewFramework.OriginalRes.SkillDataLoader.Load("player_warrior_attack_a2");
            Check(a2 != null && a2.skillPosition == 1, "解析：战士 A2 SkillPosition=1");
        }

        /// <summary>
        /// 原版 Script/XScriptData 钩子（P9-4.81）：冲击之手 Result=CallBomber、
        /// 冲锋 Update=checkInput；无 Script 节点不启用。
        /// </summary>
        private static void TestScriptHooksRealData()
        {
            var raw = NewFramework.OriginalRes.SkillDataLoader.Load("player_cleric_attack_chongjizhishou");
            Check(raw != null && raw.script != null, "解析：冲击之手含 Script");
            if (raw != null && raw.script != null)
            {
                Check(raw.script.ResultHook == "CallBomber", "解析：Result 钩子 CallBomber");
                Check(string.IsNullOrEmpty(raw.script.StartHook) && string.IsNullOrEmpty(raw.script.UpdateHook)
                      && string.IsNullOrEmpty(raw.script.StopHook), "解析：其余钩子为空");
                Check(raw.script.Enabled, "解析：脚本 Enabled");
            }

            SkillEntry entry;
            if (SkillLibrary.TryGet("player_cleric_attack_chongjizhishou", out entry) && entry.Data != null)
            {
                Check(entry.Data.Script != null && entry.Data.Script.ResultHook == "CallBomber",
                      "编译：Data.Script 已接入");
                var calls = new List<string>();
                var hooks = new XSkillScriptHooks(entry.Data, (name, args) => { calls.Add(name); return null; });
                hooks.Begin();
                hooks.Update(0.02f);
                hooks.Result(0, 10f);
                hooks.End();
                Check(calls.Count == 1 && calls[0] == "CallBomber", "钩子：仅 Result 触发 CallBomber");
                Check(hooks.StartCount == 1 && hooks.UpdateCount == 1
                      && hooks.ResultCount == 1 && hooks.StopCount == 1,
                      "钩子：Start/Update/Result/Stop 生命周期计数");
            }
            else
            {
                Check(false, "技能库未编译 player_cleric_attack_chongjizhishou");
            }

            var charge = NewFramework.OriginalRes.SkillDataLoader.Load("player_warrior_charge");
            Check(charge != null && charge.script != null && charge.script.UpdateHook == "checkInput",
                  "解析：冲锋 Update 钩子 checkInput");

            var huo = NewFramework.OriginalRes.SkillDataLoader.Load("player_sorceress_attack_huoqiu");
            Check(huo != null && huo.script == null, "解析：无 Script 节点时不启用钩子");
        }

        /// <summary>
        /// 原版 Logical.Exstring 扩展脚本钩子：施法累计时间到 Exstring_At 触发一次
        /// Exstring_&lt;标签&gt;（如 Exstring_zhaohuan）。真实数据：小鬼强化 zhaohuan@1.2。
        /// </summary>
        private static void TestExstringHook()
        {
            SkillLibrary.Init();

            SkillEntry buff;
            if (!SkillLibrary.TryGetForced("monster_hopgoblin_buff", out buff) || buff.Data == null
                || buff.Data.Logical == null || string.IsNullOrEmpty(buff.Data.Logical.Exstring))
            {
                Check(false, "Exstring：monster_hopgoblin_buff 编译失败");
                return;
            }

            Check(buff.Data.Logical.Exstring == "zhaohuan"
                  && Mathf.Abs(buff.Data.Logical.Exstring_At - 1.2f) < 0.001f,
                  "Exstring：编译透传 zhaohuan@1.2");

            var calls = new List<string>();
            var hooks = new XSkillScriptHooks(buff.Data, (name, args) => { calls.Add(name); return null; });
            hooks.Begin();
            hooks.Update(0.5f);
            Check(hooks.ExstringCount == 0, "Exstring：累计 0.5s 未到 1.2s 不触发");
            hooks.Update(1.0f);
            Check(hooks.ExstringCount == 1, "Exstring：累计 1.5s 到点触发一次");
            hooks.Update(2.0f);
            Check(hooks.ExstringCount == 1, "Exstring：不重复触发");
            Check(calls.Contains("Exstring_zhaohuan"), "Exstring：钩子名 Exstring_zhaohuan");
            Check(hooks.StartCount == 1 && hooks.ResultCount == 0 && hooks.StopCount == 0,
                  "Exstring：Update 期间不误触 Result/Stop");

            hooks.End();
            Check(hooks.StopCount == 1, "Exstring：End 正常收尾");
        }

        /// <summary>
        /// 13/14（含 15/16）是连段阶段位：第 N 段声明 QTE=12+N，第 N+1 段掩码 = bit(12+N)。
        /// 连段必须按"段内时间"判定，否则第 2 段之后拿不到 14/15；学者两招靠互相声明窗口接续。
        /// </summary>
        private static void TestComboStageBits()
        {
            SkillLibrary.Init();

            SkillEntry a1;
            Check(SkillLibrary.TryGet("player_warrior_attack_a1", out a1) && a1.Data != null
                  && a1.Data.Segments.Count >= 3, "战士普攻连段编译出多段");
            if (a1 == null || a1.Data == null || a1.Data.Segments.Count < 3)
            {
                Check(false, "战士普攻连段段数不足");
                return;
            }

            Check(a1.Data.SegmentLogical.Count == a1.Data.Segments.Count, "每段各有独立逻辑窗口");
            Check(HasQTEWindow(a1.Data.GetSegmentLogical(0), 13), "第 1 段声明阶段位 13");
            Check(HasQTEWindow(a1.Data.GetSegmentLogical(1), 14), "第 2 段声明阶段位 14");
            Check(HasQTEWindow(a1.Data.GetSegmentLogical(2), 15), "第 3 段声明阶段位 15");

            // 段内时间：第 1 段 0.5s 落在 13 窗口（0.37~0.83）
            var rt = XSkillRuntimeFactory.Create(a1.Data);
            string reason;
            rt.TryCast(out reason);
            Step(rt, 0.5f);
            Check(rt.Machine.SegmentIndex == 0, "仍在第 1 段");
            Check(a1.Data.GetSegmentLogical(0).QTEActive(13, rt.Machine.SegmentTime),
                  "第 1 段段内 0.5s 处于 13 窗口");

            // 换段后段内时间重置（否则第 2 段会被第 1 段的 CastTime 判错）
            var rt2 = XSkillRuntimeFactory.Create(a1.Data);
            rt2.TryCast(out reason);
            Step(rt2, 0.5f);
            Check(rt2.TryInput(XSkillInput.Attack(), out reason), "后摇内排队第 2 段");
            Step(rt2, 0.9f);
            Check(rt2.Machine.SegmentIndex == 1, "已推进到第 2 段");
            Check(rt2.Machine.SegmentTime < 0.3f, "换段后段内时间重置");

            // 学者两招互为接续：冰锥刺声明 13 阶段、岩浆穿刺掩码含 13；岩浆穿刺声明 14、冰锥刺掩码含 14
            SkillEntry hanbing;
            Check(SkillLibrary.TryGet("player_academic_attack_hanbingchuoci", out hanbing) && hanbing.Data != null
                  && hanbing.Data.Logical != null, "加载冰锥刺");
            if (hanbing != null && hanbing.Data != null && hanbing.Data.Logical != null)
            {
                Check(hanbing.Data.Logical.CanCastAtQTEAny(1 << 14), "冰锥刺掩码含 14 阶段位");
                var hrt = XSkillRuntimeFactory.Create(hanbing.Data);
                hrt.TryCast(out reason);
                Step(hrt, 0.2f);
                Check(hanbing.Data.Logical.QTEActive(13, hrt.Machine.SegmentTime), "冰锥刺 0.2s 处于 13 阶段");
            }

            SkillEntry yanjiang;
            Check(SkillLibrary.TryGet("player_academic_attack_yanjiangchuoci", out yanjiang) && yanjiang.Data != null
                  && yanjiang.Data.Logical != null
                  && yanjiang.Data.Logical.CanCastAtQTEAny(1 << 13), "岩浆穿刺掩码含 13 阶段位");

            SkillEntry pick;
            Check(SkillLibrary.TryGetCastableAtQTE(5, 1 << 13, out pick, null, "player_academic_attack_hanbingchuoci")
                  && pick != null && pick.SkillId == "player_academic_attack_yanjiangchuoci",
                  "冰锥刺(13) → 岩浆穿刺（排除自身）");
            Check(SkillLibrary.TryGetCastableAtQTE(5, 1 << 14, out pick, null, "player_academic_attack_yanjiangchuoci")
                  && pick != null && pick.SkillId == "player_academic_attack_hanbingchuoci",
                  "岩浆穿刺(14) → 冰锥刺");

            // 战士：13 阶段位只命中连段（Combo 被排除），不应接出普攻分支
            Check(!SkillLibrary.TryGetCastableAtQTE(1, 1 << 13, out pick), "战士 13 阶段位无独立接续技能");
        }

        /// <summary>At 时刻链到下一技能且只触发一次。</summary>
        private static void TestChain()
        {
            XSkillData data = BuildData(XSkillType.Arts);
            data.Chain = new XCastChain { At = 0.1f, TemplateID = 42, Name = "NextSkill" };

            var runtime = new XArtsRuntime(data);
            int fired = 0;
            int template = 0;
            runtime.OnChain += chain =>
            {
                fired++;
                template = chain.TemplateID;
            };

            string reason;
            runtime.TryCast(out reason);
            Step(runtime, 0.08f);
            Check(fired == 0, "0.08s 未到链接触发时刻");

            Step(runtime, 0.08f);
            Check(fired == 1, "到达 At 后触发一次，实际 " + fired);
            Check(template == 42, "链接技能模板 id 42");

            Step(runtime, 0.3f);
            Check(fired == 1, "只触发一次，实际 " + fired);
        }

        /// <summary>组合技阶段按时间窗口切换，Override_Presentation 随阶段生效。</summary>
        private static void TestCombinedPhases()
        {
            XSkillData data = BuildData(XSkillType.Combined);
            data.Combined.Add(new XCombinedData { Name = "Phase0", At = 0f, End = 0.2f });
            data.Combined.Add(new XCombinedData { Name = "Phase1", At = 0.2f, End = 0.4f, Override_Presentation = true });

            var runtime = new XCombinedRuntime(data);
            var phases = new List<string>();
            runtime.OnPhaseChanged += (index, phase) => phases.Add(phase.Name);

            string reason;
            Check(runtime.TryCast(out reason), "组合技起手成功");

            Step(runtime, 0.1f);
            Check(runtime.CurrentPhaseIndex == 0, "0.1s 处于 Phase0，实际 " + runtime.CurrentPhaseIndex);
            Check(!runtime.CurrentOverridePresentation, "Phase0 不覆盖表现");

            Step(runtime, 0.16f);
            Check(runtime.CurrentPhaseIndex == 1, "0.26s 自动切到 Phase1，实际 " + runtime.CurrentPhaseIndex);
            Check(runtime.CurrentOverridePresentation, "Phase1 Override_Presentation 生效");
            Check(phases.Count == 2 && phases[0] == "Phase0" && phases[1] == "Phase1",
                "阶段事件顺序 Phase0→Phase1: " + string.Join(",", phases.ToArray()));

            Check(runtime.TryInput(XSkillInput.Phase(0), out reason), "阶段窗口内可提前切回 Phase0: " + reason);
            Check(runtime.CurrentPhaseIndex == 0, "手动切回 Phase0 生效");
        }

        // ============================================================
        //  工具
        // ============================================================

        private static XSkillData BuildData(XSkillType type)
        {
            XSkillData d = XSkillData.CreateThreeStageCombo(9201, "运行时测试", 0.5f);
            d.Type = type;
            d.ComboWindow = 0.3f;
            for (int i = 0; i < d.Segments.Count; i++)
            {
                d.Segments[i].WindUp = 0.1f;
                d.Segments[i].Active = 0.05f;
                d.Segments[i].Recovery = 0.1f;
            }
            return d;
        }

        private static void Step(ISkillRuntime runtime, float seconds)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(seconds / Dt));
            for (int i = 0; i < steps; i++) runtime.Tick(Dt);
        }

        private static string CurrentSegmentCommand(XJAComboRuntime runtime)
        {
            XSkillSegment seg = runtime.Machine.CurrentSegment;
            return seg != null ? seg.Command : null;
        }

        /// <summary>逻辑窗口里是否声明了指定 QTE 状态（窗口有效：End &gt; At）。</summary>
        private static bool HasQTEWindow(XSkillLogicalData logical, int qte)
        {
            if (logical == null || logical.QTEData == null) return false;
            for (int i = 0; i < logical.QTEData.Count; i++)
            {
                XQTEData q = logical.QTEData[i];
                if (q != null && q.QTE == qte && q.End > q.At) return true;
            }
            return false;
        }

        /// <summary>技能脚本是否在自身窗口里声明了指定 QTE 状态位。</summary>
        private static bool SkillDeclaresWindow(string skillId, int qte)
        {
            SkillEntry entry;
            if (!SkillLibrary.TryGet(skillId, out entry) || entry == null || entry.Data == null) return false;
            return HasQTEWindow(entry.Data.Logical, qte);
        }

        /// <summary>以父技能为当前施法时，指定阶段位是否精确接到期望的末段技能。</summary>
        private static bool EndChainMatches(int classTag, string parentId, int qte, string expectedEndId)
        {
            SkillEntry entry;
            if (!SkillLibrary.TryGetCastableAtQTE(classTag, 1 << qte, out entry, null, parentId)) return false;
            return entry != null && entry.SkillId == expectedEndId;
        }

        private static void Check(bool condition, string label)
        {
            _total++;
            if (condition)
            {
                _pass++;
                XDebug.singleton.AddLog("[P9-4.9] PASS " + label);
            }
            else
            {
                _failures.Add(label);
                XDebug.singleton.AddErrorLog("[P9-4.9] FAIL " + label);
            }
        }
    }
}
