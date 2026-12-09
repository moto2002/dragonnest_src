using System.Collections.Generic;
using UnityEngine;
using GameUI;
using NewFramework.Core;
using NewFramework.Combat;
using NewFramework.Table.Config;

namespace NewFramework.Table
{
    /// <summary>
    /// P9-4.13 真实配置表自测（纯 C#）。
    ///
    /// 调用方式：Editor Play 中用 execute_code 调
    ///   NewFramework.Table.OriginalTableTest.RunAll()
    ///
    /// 覆盖：StreamingAssets/Tables/*.bytes 原版二进制读取（含 Seq 引用键）、
    ///       bufflist 真实数据断言、XBuffTableProvider 映射、缺表回退，
    ///       以及其它已导出表的格式探测（仅记录，不计入断言）。
    /// </summary>
    public static class OriginalTableTest
    {
        private static int _pass;
        private static int _total;
        private static readonly List<string> _failures = new List<string>();

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            _failures.Clear();

            TestBuffListFile();
            TestBuffProviderFromRealTable();
            TestBattleCommandFile();
            TestMissingTable();
            ProbeOtherTables();

            bool ok = _failures.Count == 0;
            string summary = "[P9-4.13] 真实配置表测试 " + (ok ? "PASS " : "FAIL ")
                             + _pass + "/" + _total;
            XDebug.singleton.AddLog(summary);
            for (int i = 0; i < _failures.Count; i++)
                XDebug.singleton.AddErrorLog("[P9-4.13] 失败: " + _failures[i]);
            return summary;
        }

        // ============================================================
        //  bufflist
        // ============================================================

        private static void TestBuffListFile()
        {
            Check(OriginalTableLoader.Exists("bufflist"), "bufflist.bytes 存在");

            var table = new BuffTable();
            bool ok = OriginalTableLoader.TryLoad("bufflist", table, out int rows, out string error);
            Check(ok, "bufflist 原版二进制加载成功" + (error == null ? "" : ": " + error));
            if (!ok) return;

            Check(rows == 2195, "bufflist 行数 = 2195 (实际 " + rows + ")");
            Check(table.Table.Count == 2195, "Table 集合数量 = 2195");

            var first = table.Table[0];
            Check(first.BuffID == 1 && first.BuffLevel == 1, "首行 BuffID=1 BuffLevel=1");
            Check(first.BuffName == "无敌", "首行 BuffName = 无敌 (实际 " + first.BuffName + ")");
            Check(Mathf.Approximately(first.BuffDuration, -1f), "首行 BuffDuration = -1");

            var mid = table.Table[379];
            Check(mid.BuffID == 5008 && mid.BuffName == "测试：buff触发防御",
                  "第 380 行 BuffID=5008 名称匹配");

            var last = table.Table[table.Table.Count - 1];
            Check(last.BuffID == 6709, "末行 BuffID=6709 (实际 " + last.BuffID + ")");

            BuffTable.RowData buff5 = null;
            for (int i = 0; i < table.Table.Count; i++)
            {
                if (table.Table[i].BuffID == 5 && table.Table[i].BuffLevel == 1)
                {
                    buff5 = table.Table[i];
                    break;
                }
            }
            Check(buff5 != null, "存在 BuffID=5 Lv1");
            if (buff5 != null)
            {
                Check(buff5.BuffName == "攻击Buff", "BuffID=5 名称 = 攻击Buff");
                var attr = buff5.BuffChangeAttribute;
                Check(attr.Items != null && attr.Items.Length == 3, "BuffID=5 属性组 = 3 个 float");
                if (attr.Items != null && attr.Items.Length == 3)
                {
                    Check(Mathf.Approximately(attr.Items[0], 11f) && Mathf.Approximately(attr.Items[1], 50f),
                          "BuffID=5 属性 = [11,50,0]");
                }
            }
        }

        private static void TestBuffProviderFromRealTable()
        {
            var table = new BuffTable();
            if (!OriginalTableLoader.TryLoad("bufflist", table, out _, out _)) return;

            var provider = new XBuffTableProvider();
            Check(provider.Load(table), "XBuffTableProvider 接受真实表");
            Check(provider.RowCount == 2195, "provider RowCount = 2195 (实际 " + provider.RowCount + ")");

            var buff = provider.Create(5, 1);
            Check(buff != null, "provider.Create(5,1) 非空");
            if (buff != null)
            {
                Check(buff.Name == "攻击Buff", "Create(5,1).Name = 攻击Buff");
                Check(buff.Modifiers.Count == 1, "Create(5,1) 属性修正 1 条");
                if (buff.Modifiers.Count == 1)
                {
                    Check((int)buff.Modifiers[0].Attribute == 11, "属性类型 = 11");
                    Check(Mathf.Approximately(buff.Modifiers[0].Value, 50f), "属性值 = 50");
                }
            }

            Check(GameUIFlow.BuffTableSource.StartsWith("bufflist.bytes"),
                  "GameUIFlow.BuffTableSource 指向真实表 (实际 " + GameUIFlow.BuffTableSource + ")");
        }

        // ============================================================
        //  其它真实表
        // ============================================================

        private static void TestBattleCommandFile()
        {
            var table = new BattleCommandTable();
            bool ok = OriginalTableLoader.TryLoad("battlecommand", table, out int rows, out string error);
            Check(ok, "battlecommand 加载成功" + (error == null ? "" : ": " + error));
            if (!ok) return;
            Check(rows == 3, "battlecommand 行数 = 3 (实际 " + rows + ")");
            Check(table.Table[0].name.Length > 0, "battlecommand 首行 name 非空");
        }

        private static void TestMissingTable()
        {
            var table = new BuffTable();
            bool ok = OriginalTableLoader.TryLoad("__no_such_table__", table, out int rows, out string error);
            Check(!ok && rows == 0, "缺表返回失败且行数为 0");
            Check(!string.IsNullOrEmpty(error), "缺表给出可读原因");
        }

        /// <summary>已导出但尚未接入玩法的表：只探测格式是否可用，不计入断言。</summary>
        private static void ProbeOtherTables()
        {
            Probe("professionskill", new ProfSkillTable());
            Probe("shop", new ShopTable());
            Probe("randomtask", new RandomTaskTable());
            Probe("scenefxtable", new SceneFxTable());
            Probe("stringtable", new Config.StringTable());
        }

        private static void Probe(string file, CVSReader table)
        {
            if (OriginalTableLoader.TryLoad(file, table, out int rows, out string error))
                XDebug.singleton.AddLog("[P9-4.13] 真实表 " + file + " 可用, rows=" + rows);
            else
                XDebug.singleton.AddLog("[P9-4.13] 真实表 " + file + " 暂不可用: " + error);
        }

        private static void Check(bool condition, string label)
        {
            _total++;
            if (condition)
            {
                _pass++;
                XDebug.singleton.AddLog("[P9-4.13] PASS " + label);
            }
            else
            {
                _failures.Add(label);
                XDebug.singleton.AddErrorLog("[P9-4.13] FAIL " + label);
            }
        }
    }
}
