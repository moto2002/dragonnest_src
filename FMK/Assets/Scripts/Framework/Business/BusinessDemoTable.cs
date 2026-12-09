using NewFramework.Table;

namespace NewFramework.Business
{
    /// <summary>
    /// 烹饪/钓鱼演示表（P9-6.1）。
    ///
    /// 原版 CookingFoodInfo / CookingLevel / FishInfo 继承旧版 CVSReader，尚未生成泛型表；
    /// 这里先用最小三字段表打通“表 → 业务对象 → UI”链路。
    /// 真实表生成后，把对应 IXxxService.Load 的参数替换为真实表类型即可。
    /// </summary>
    public sealed class BusinessDemoTable : CVSReader<BusinessDemoTable.RowData>
    {
        public class RowData
        {
            public int id;
            public string name;
            public string desc;
        }
    }
}
