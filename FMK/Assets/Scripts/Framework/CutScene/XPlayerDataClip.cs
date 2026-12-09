using System;
using UnityEngine;

namespace NewFramework.CutScene
{
    /// <summary>
    /// 玩家过场数据（对齐原版 XUtliPoolLib.XPlayerDataClip）。
    /// Clip1..Clip5 为 5 段动画资源名，AppearX/Y/Z 为过场出场（出生）点。
    /// </summary>
    [Serializable]
    public class XPlayerDataClip
    {
        public string Clip1;
        public string Clip2;
        public string Clip3;
        public string Clip4;
        public string Clip5;

        public float AppearX;
        public float AppearY;
        public float AppearZ;

        public Vector3 AppearPosition => new Vector3(AppearX, AppearY, AppearZ);

        /// <summary>按顺序返回 5 段动画名（空名保留占位，便于与原版顺序一致）。</summary>
        public string[] GetClipNames()
        {
            return new[] { Clip1, Clip2, Clip3, Clip4, Clip5 };
        }

        /// <summary>有效（非空）动画段数。</summary>
        public int ValidClipCount
        {
            get
            {
                int count = 0;
                string[] names = GetClipNames();
                for (int i = 0; i < names.Length; i++)
                {
                    if (!string.IsNullOrEmpty(names[i])) count++;
                }
                return count;
            }
        }
    }
}
