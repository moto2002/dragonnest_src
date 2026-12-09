using System.Text;
using UnityEngine;
using NewFramework.OriginalRes;

namespace NewFramework.Content
{
    /// <summary>
    /// P7-5：动画事件文档与校验自测（纯 C# 合成 OAnim；P8-2 起含一处真实产物缓存失效断言）。
    /// 调用：NewFramework.Content.AnimEventDocumentTest.RunAll()
    /// </summary>
    public static class AnimEventDocumentTest
    {
        private static int _pass;
        private static int _total;
        private static readonly StringBuilder Fails = new StringBuilder();

        private static void Check(bool cond, string label)
        {
            _total++;
            if (cond) _pass++;
            else Fails.AppendLine("FAIL: " + label);
        }

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            Fails.Length = 0;

            TestBuildFromRaw();
            TestBuildLegacy();
            TestToRawEvents();
            TestNullRaw();
            TestClearAllAnimCache();
            TestValidatorValid();
            TestValidatorTime();
            TestValidatorFunction();
            TestValidatorDuplicate();
            TestValidatorPredicate();
            TestValidatorNullDoc();

            string result = "[P7-5] 动画事件测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }

        /// <summary>P8-2：ClearAllAnimCache 失效（真实产物只读；anims 缺失时跳过）。</summary>
        private static void TestClearAllAnimCache()
        {
            var first = OriginalResLoader.LoadAnim("Monster_hopgoblin_idle");
            if (first == null)
            {
                Check(true, "全清缓存：anims 产物缺失，跳过");
                return;
            }
            var cached = OriginalResLoader.LoadAnim("Monster_hopgoblin_idle");
            Check(ReferenceEquals(first, cached), "全清缓存：重复加载应命中同一实例");
            OriginalResLoader.ClearAllAnimCache();
            var reloaded = OriginalResLoader.LoadAnim("Monster_hopgoblin_idle");
            Check(reloaded != null && !ReferenceEquals(first, reloaded), "全清缓存：清空后应重新解析为新实例");
        }

        /// <summary>合成带原版事件的动画（模拟补导后的 oanim）。</summary>
        private static OriginalResLoader.OAnim Raw()
        {
            return new OriginalResLoader.OAnim
            {
                name = "goblin_attack1",
                duration = 1.2f,
                loop = false,
                sampleRate = 30f,
                events = new[]
                {
                    new OriginalResLoader.OAnimEvent { t = 0.4f, fn = "PlayAttackFx", f = 0.5f, i = 2 },
                    new OriginalResLoader.OAnimEvent { t = 0.6f, fn = "PlayAttackSnd" },
                },
            };
        }

        private static AnimEventDocument RawDoc()
        {
            return new AnimEventDocument { AnimName = "v_anim", Duration = 1.0f };
        }

        private static void TestBuildFromRaw()
        {
            AnimEventDocument doc = AnimEventDocumentBuilder.FromRaw(Raw(), "goblin_attack1");
            Check(doc.AnimName == "goblin_attack1" && Mathf.Approximately(doc.Duration, 1.2f) && !doc.Loop,
                "文档头字段应来自 Raw");
            Check(doc.Events.Count == 2, "原版事件应全部带出");
            Check(doc.Events[0].Time == 0.4f && doc.Events[0].Function == "PlayAttackFx"
                && Mathf.Approximately(doc.Events[0].FloatParam, 0.5f) && doc.Events[0].IntParam == 2
                && doc.Events[0].Enabled, "首事件参数应完整映射");
            Check(doc.Events[1].Function == "PlayAttackSnd", "次事件应映射");
        }

        private static void TestBuildLegacy()
        {
            // 旧产物无 events 字段：文档为空事件列表
            var legacy = new OriginalResLoader.OAnim { name = "old_anim", duration = 0.8f };
            AnimEventDocument doc = AnimEventDocumentBuilder.FromRaw(legacy, "old_anim");
            Check(doc.Events.Count == 0 && doc.AnimName == "old_anim", "旧产物应得到空事件文档");

            // Raw.name 优先于传入名
            var renamed = AnimEventDocumentBuilder.FromRaw(legacy, "other");
            Check(renamed.AnimName == "old_anim", "Raw 自带名称应优先");
        }

        private static void TestToRawEvents()
        {
            AnimEventDocument doc = AnimEventDocumentBuilder.FromRaw(Raw(), "goblin_attack1");
            OriginalResLoader.OAnimEvent[] back = AnimEventDocumentBuilder.ToRawEvents(doc);
            Check(back != null && back.Length == 2, "写回应保留全部事件");
            Check(back[0].t == 0.4f && back[0].fn == "PlayAttackFx", "写回首事件应一致");

            // 停用事件不写回
            doc.Events[0].Enabled = false;
            back = AnimEventDocumentBuilder.ToRawEvents(doc);
            Check(back.Length == 1 && back[0].fn == "PlayAttackSnd", "停用事件应被剔除");

            doc.Events[1].Enabled = false;
            Check(AnimEventDocumentBuilder.ToRawEvents(doc) == null, "全部停用应返回 null");

            Check(AnimEventDocumentBuilder.ToRawEvents(null) == null, "null 文档应返回 null");
        }

        private static void TestNullRaw()
        {
            AnimEventDocument doc = AnimEventDocumentBuilder.FromRaw(null, "empty");
            Check(doc.AnimName == "empty" && doc.Events.Count == 0, "空 Raw 应返回仅含名称的空文档");
        }

        private static void TestValidatorValid()
        {
            var report = AnimEventValidator.Validate(AnimEventDocumentBuilder.FromRaw(Raw(), "goblin_attack1"));
            Check(!report.HasErrors, "合法文档应无错误");
            Check(report.Warnings.Count == 0, "合法文档应无警告");
        }

        private static void TestValidatorTime()
        {
            var doc = RawDoc();
            doc.Events.Add(new AnimEventDoc { Time = -0.1f, Function = "F1" });
            doc.Events.Add(new AnimEventDoc { Time = 1.5f, Function = "F2" });
            var report = AnimEventValidator.Validate(doc);
            Check(report.Errors.Count == 2, "负时刻与超时长应各报一条错误");

            var edge = RawDoc();
            edge.Events.Add(new AnimEventDoc { Time = 1.01f, Function = "F" });
            Check(!AnimEventValidator.Validate(edge).HasErrors, "边缘容差内不应报错");

            var zero = RawDoc();
            zero.Duration = 0f;
            var report2 = AnimEventValidator.Validate(zero);
            Check(!report2.HasErrors && report2.Warnings.Count == 1, "非法时长应只给警告");
        }

        private static void TestValidatorFunction()
        {
            var doc = RawDoc();
            doc.Events.Add(new AnimEventDoc { Time = 0.5f, Function = "" });
            Check(AnimEventValidator.Validate(doc).HasErrors, "缺函数名应报错");
        }

        private static void TestValidatorDuplicate()
        {
            var doc = RawDoc();
            doc.Events.Add(new AnimEventDoc { Time = 0.5f, Function = "Same" });
            doc.Events.Add(new AnimEventDoc { Time = 0.5f, Function = "Same" });
            var report = AnimEventValidator.Validate(doc);
            Check(!report.HasErrors, "同刻同函数重复是警告不是错误");
            Check(report.Warnings.Count == 1, "重复应给一条警告");
        }

        private static void TestValidatorPredicate()
        {
            var doc = RawDoc();
            doc.Events.Add(new AnimEventDoc { Time = 0.4f, Function = "PlayAttackFx", RefKey = "Fx/ghost" });
            doc.Events.Add(new AnimEventDoc { Time = 0.6f, Function = "PlayAttackSnd", RefKey = "snd/ghost" });
            var report = AnimEventValidator.Validate(doc,
                fx => fx != "Fx/ghost", snd => snd != "snd/ghost");
            Check(!report.HasErrors, "引用缺失是警告不是错误");
            Check(report.Warnings.Count == 2, "FX 与音效缺失应各一条警告");
        }

        private static void TestValidatorNullDoc()
        {
            Check(AnimEventValidator.Validate(null).HasErrors, "null 文档应报错");
        }
    }
}
