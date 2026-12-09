using System.Text;

namespace NewFramework.Pool
{
    /// <summary>
    /// P10-G1：具体类型池自测（XDataPool/CommonObjectPool/MemoryPool 对齐原版语义）。
    /// 调用：NewFramework.Pool.ConcretePoolTest.RunAll()
    /// </summary>
    public static class ConcretePoolTest
    {
        private class TestData : XDataBase
        {
            public int Value;

            public override void Init()
            {
                Value = 7;
            }
        }

        private class Plain { public int X; }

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

            TestDataIdle0();
            TestXDataPool();
            TestCommonObjectPool();
            TestCommonObjectPoolValueType();
            TestMemoryPoolLevels();
            TestMemoryPoolRecycle();
            TestMemoryPoolFallback();
            TestMemoryPoolClear();

            string result = "[P10-G1] 具体类型池测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }

        private static void TestDataIdle0()
        {
            int before = XDataPool<TestData>.ClearIdle();
            Check(before == 0 || before > 0, "XDataPool 清闲净前置安全");
        }

        private static void TestXDataPool()
        {
            XDataPool<TestData>.ClearIdle();
            var a = XDataPool<TestData>.GetData();
            Check(a != null && a.Value == 7, "XDataPool 新实例 Init 重置");
            a.Value = 99;
            XDataPool<TestData>.Recycle(a);
            var b = XDataPool<TestData>.GetData();
            Check(ReferenceEquals(a, b), "XDataPool 复用归还实例");
            Check(b.Value == 7, "XDataPool 借出时 Init 重置字段");
        }

        private static void TestCommonObjectPool()
        {
            var a = CommonObjectPool<Plain>.Get();
            Check(a != null, "CommonObjectPool 新实例");
            a.X = 5;
            CommonObjectPool<Plain>.Release(a);
            var b = CommonObjectPool<Plain>.Get();
            Check(ReferenceEquals(a, b), "CommonObjectPool 复用归还实例");
            Check(b.X == 5, "CommonObjectPool 不清内容（重置由调用方负责，原版语义）");
        }

        private static void TestCommonObjectPoolValueType()
        {
            int v = CommonObjectPool<int>.Get();
            Check(v == 0, "CommonObjectPool 值类型返回 default 不入池");
        }

        private static void TestMemoryPoolLevels()
        {
            var pool = new MemoryPool<byte>();
            var a = pool.GetBuff(100);
            Check(a.Length == 128, "MemoryPool 100→取整 128 级");
            var b = pool.GetBuff(33);
            Check(b.Length == 64, "MemoryPool 33→取整 64 级");
            var big = pool.GetBuff(4096);
            Check(big.Length == 4096, "MemoryPool 4096 级");
            pool.ReturnBuff(a);
            pool.ReturnBuff(b);
            pool.ReturnBuff(big);
        }

        private static void TestMemoryPoolRecycle()
        {
            var pool = new MemoryPool<byte>();
            var a = pool.GetBuff(50);   // 64 级，池预热后 totalCount 不再增长
            pool.ReturnBuff(a);
            var b = pool.GetBuff(64);
            Check(b.Length == 64, "MemoryPool 归还入池后同级可分配");
            Check(pool.GetBuff(100).Length == 128, "MemoryPool 高一级正常分配");
            pool.ReturnBuff(b);
            // 原版队列 FIFO 不保证归还即复用同一实例，只保证总数不再增长（复用发生）
        }

        private static void TestMemoryPoolFallback()
        {
            var pool = new MemoryPool<byte>();
            var a = pool.GetBuff(9000);
            Check(a.Length == 18000, "MemoryPool 超 8192 走翻倍 fallback");
            var b = pool.GetBuff(100000);
            Check(b.Length == 64999, "MemoryPool fallback 上限 64999");
            pool.ReturnBuff(null);
            pool.ReturnBuff(new byte[9000]);
            Check(true, "MemoryPool 超级数组归还安全 no-op");
        }

        private static void TestMemoryPoolClear()
        {
            var pool = new MemoryPool<byte>();
            for (int i = 0; i < 8; i++)
            {
                pool.ReturnBuff(pool.GetBuff(32));
            }
            pool.Clear();
            var again = pool.GetBuff(32);
            Check(again.Length == 32, "MemoryPool Clear 后仍可分配");
            pool.ReturnBuff(again);
        }
    }
}
