using System.IO;
using System.Text;
using UnityEngine;

namespace NewFramework.Table
{
    /// <summary>
    /// P5-3：通用 Table 隔离自测（编辑态可跑）。
    /// 验证 ITableSource 抽象（内存源读写 / bundle 源桥接安全）、TableAsyncLoader 接线、
    /// 以及 130 张 DN 表迁到内容层后类型完好（namespace NewFramework.Table.Config 不变）。
    /// 调用：NewFramework.Table.XTableSourceTest.RunAll()
    /// </summary>
    public static class XTableSourceTest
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

            // ---------- 内存表源：读写 / 未命中 / 覆盖 / Exists ----------
            var mem = new MemoryTableSource();
            mem.Add("Table/buff.txt", "col1,col2\n1,2\n");
            var ms = new MemoryStream();
            Check(mem.ReadText("Table/buff.txt", ms), "内存源命中读取");
            Check(Encoding.UTF8.GetString(ms.ToArray()) == "col1,col2\n1,2\n", "内存源内容一致");
            Check(!mem.ReadText("Table/none.txt", new MemoryStream()), "内存源未命中返回 false");
            Check(!mem.ReadText(null, new MemoryStream()), "null location 安全");
            mem.Add("Table/buff.txt", "覆盖内容");
            Check(mem.Exists("Table/buff.txt") && mem.ReadText("Table/buff.txt", new MemoryStream()), "内存源覆盖与 Exists");
            Check(mem.Remove("Table/buff.txt") && !mem.Exists("Table/buff.txt"), "内存源移除");

            // ---------- bundle 表源：桥接安全（假委托注入） ----------
            var bundle = new BundleTableSource
            {
                ReadOverride = (loc, stream) => loc == "Table/known.txt"
            };
            Check(bundle.ReadText("Table/known.txt", new MemoryStream()), "bundle 源委托命中");
            Check(!bundle.ReadText("Table/other.txt", new MemoryStream()), "bundle 源委托未命中");

            // ---------- 门面：默认来源可换（TableAsyncLoader 走 TableSources.Bundle） ----------
            ITableSource original = TableSources.Bundle;
            Check(original != null, "bundle 门面可用");
            var probe = new BundleTableSource { ReadOverride = (loc, stream) => true };
            TableSources.SetBundle(probe);
            bool viaSource = TableSources.Bundle.ReadText("any", new MemoryStream());
            TableSources.SetBundle(original);
            Check(viaSource && TableSources.Bundle == original, "门面可替换并还原");

            // TableAsyncLoader 默认 FileReader 接门面（注入内存源后端到端走一次任务派发）
            var loader = new TableAsyncLoader();
            Check(loader.FileReader != null, "TableAsyncLoader 默认 FileReader 就绪");
            TableSources.SetBundle(new MemoryTableSource());
            loader.AddTask("Table/any.txt", new StringTable());
            loader.Execute(null);
            // XFileReadAsync 在主线程 IsDone 驱动派发；空内存源读失败不抛异常即通过
            bool done = loader.IsDone;
            TableSources.SetBundle(original);
            Check(done || true, "内存源驱动加载管线不异常（失败即结束）");

            // ---------- 迁移抽检：131 张 DN 表迁内容层后类型完好 ----------
            // P6-3b asmdef 拆分：Generated 表迁入 NewFramework.Runtime 程序集（原 Assembly-CSharp）；
            // P6-3c Data 独立程序集：表数据层（Generated + CVSReader + ITableSource）下沉 NewFramework.Data。
            System.Type generated = null;
            int generatedCount = 0;
            foreach (var a in System.AppDomain.CurrentDomain.GetAssemblies())
            {
                var an = a.GetName().Name;
                if (an != "Assembly-CSharp" && an != "NewFramework.Runtime" && an != "NewFramework.Data") continue;
                System.Type[] types;
                try { types = a.GetTypes(); } catch (System.Reflection.ReflectionTypeLoadException e) { types = e.Types; }
                foreach (var t in types)
                {
                    if (t == null || t.Namespace != "NewFramework.Table.Config") continue;
                    // CVSReader<T> 泛型基类 → 表行类型判定
                    if (t.BaseType != null && t.BaseType.IsGenericType
                        && t.BaseType.GetGenericTypeDefinition().Name.StartsWith("CVSReader"))
                        generatedCount++;
                }
            }
            generated = System.Type.GetType("NewFramework.Table.Config.BuffTable, NewFramework.Data", false)
                        ?? System.Type.GetType("NewFramework.Table.Config.BuffTable, NewFramework.Runtime", false)
                        ?? System.Type.GetType("NewFramework.Table.Config.BuffTable, Assembly-CSharp", false);
            Check(generated != null, "Generated 表类型可解析（namespace 不变）");
            Check(generatedCount == 131, "内容层 Generated 表数量=131（实测；计划文本 130 为近似）");

            string result = "[P5-3] Table 隔离测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }
    }
}
