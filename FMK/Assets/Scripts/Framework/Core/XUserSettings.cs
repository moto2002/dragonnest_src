namespace NewFramework.Core
{
    /// <summary>
    /// 用户设置门面：把"需要跨启动保留"的通用设置（语言、帧率上限等）收敛到一处，
    /// 底层走 <see cref="XSaveService"/>。业务专属设置请自行用 XSaveService 扩展键。
    /// </summary>
    public static class XUserSettings
    {
        /// <summary>语言键（zh / en）。</summary>
        public const string KeyLanguage = "user.language";

        /// <summary>帧率上限键（0 或缺失 = 平台默认）。</summary>
        public const string KeyFrameRate = "user.frameRate";

        /// <summary>当前语言（默认 zh）。</summary>
        public static string Language
        {
            get { return XSaveService.singleton.Store.GetString(KeyLanguage, "zh"); }
            set { XSaveService.singleton.Store.SetString(KeyLanguage, value); }
        }

        /// <summary>用户设定的帧率上限（0 = 未设置，用平台默认）。</summary>
        public static int FrameRateCap
        {
            get { return XSaveService.singleton.Store.GetInt(KeyFrameRate, 0); }
            set { XSaveService.singleton.Store.SetInt(KeyFrameRate, value); }
        }

        /// <summary>把已保存的帧率上限应用到 <see cref="XFramePolicy"/>；未设置走平台默认。</summary>
        public static void ApplyFrameRate()
        {
            int cap = FrameRateCap;
            XFramePolicy.Apply(cap > 0 ? cap : (int?)null);
        }

        /// <summary>把设置落盘（有修改才写）。</summary>
        public static bool Save()
        {
            return XSaveService.singleton.FlushIfDirty();
        }
    }
}
