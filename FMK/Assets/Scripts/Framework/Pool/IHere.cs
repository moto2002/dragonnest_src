namespace NewFramework.Pool
{
    /// <summary>
    /// 堆元素位置接口。原版 XUtliPoolLib.IHere。
    /// XHeap 元素在堆中的索引（-1 = 不在堆里）。Swap/Adjust/PopHeapAt 都用它做 O(1) 位置维护。
    /// </summary>
    public interface IHere
    {
        int Here { get; set; }
    }
}
