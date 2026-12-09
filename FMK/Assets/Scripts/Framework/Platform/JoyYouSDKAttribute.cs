using System;
using System.Collections.Generic;
using System.Text;
using NewFramework.Core;

namespace NewFramework.Platform
{
    /// <summary>
    /// 渠道 SDK 初始化标记特性的抽象基类。每个渠道（腾讯、小米、华为等）通过
    /// 继承此类并标注 [InitAndroidTencentAttribute] 之类的特性，在运行时由
    /// ChannelScan 通过反射自动发现。
    /// 对应原工程 Assets.SDK.JoyYouSDKAttribute。
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = true, AllowMultiple = false)]
    public abstract class JoyYouSDKAttribute : Attribute
    {
        /// <summary>
        /// 参数收集器：让子类把 appId/appKey 等散参数组装成一个 JSON 字符串。
        /// 对应原工程 ParamsCollector。
        /// </summary>
        public class ParamsCollector
        {
            private readonly Dictionary<string, object> _paramsDict = new Dictionary<string, object>();

            public ParamsCollector AddItemPair(string key, object value)
            {
                _paramsDict[key] = value;  // 用索引器代替 Add 避免重复 key 抛异常
                return this;
            }

            /// <summary>
            /// 把收集到的键值对格式化成一个简单的 JSON 字符串。
            /// 数值类型不包引号，字符串类型包引号。
            /// </summary>
            public string GetJsonData()
            {
                var sb = new StringBuilder();
                sb.Append("{");
                int i = 0;
                foreach (var kv in _paramsDict)
                {
                    sb.Append('"').Append(kv.Key).Append("\":");
                    if (kv.Value is string || kv.Value is char)
                    {
                        sb.Append('"').Append(kv.Value).Append('"');
                    }
                    else
                    {
                        sb.Append(kv.Value);
                    }
                    if (i < _paramsDict.Count - 1)
                    {
                        sb.Append(",");
                    }
                    i++;
                }
                sb.Append("}");
                return sb.ToString();
            }
        }

        /// <summary>
        /// 渠道唯一标识，子类必须返回。运行时用此值匹配平台。
        /// </summary>
        public abstract string NAME { get; }

        public int appId { get; }
        public string appKey { get; }
        public string notifyObjName { get; }
        public bool logEnable { get; }
        public int rechargeAmount { get; }
        public bool isLongConnect { get; }
        public bool rechargeEnable { get; }
        public string closeRechargeAlertMsg { get; protected set; }
        public bool isOriLandscapeLeft { get; }
        public bool isOriLandscapeRight { get; }
        public bool isOriPortrait { get; }
        public bool isOriPortraitUpsideDown { get; }

        protected JoyYouSDKAttribute(
            int appId,
            string appKey,
            string noficationObjectName,
            bool isLongConnect,
            bool rechargeEnable,
            int rechargeAmount,
            string closeRechargeAlertMsg,
            bool isOriPortrait,
            bool isOriLandscapeLeft,
            bool isOriLandscapeRight,
            bool isOriPortraitUpsideDown,
            bool logEnable)
        {
            this.appId = appId;
            this.appKey = appKey;
            this.notifyObjName = noficationObjectName;
            this.logEnable = logEnable;
            this.rechargeAmount = rechargeAmount;
            this.isLongConnect = isLongConnect;
            this.rechargeEnable = rechargeEnable;
            this.closeRechargeAlertMsg = closeRechargeAlertMsg;
            this.isOriLandscapeLeft = isOriLandscapeLeft;
            this.isOriLandscapeRight = isOriLandscapeRight;
            this.isOriPortrait = isOriPortrait;
            this.isOriPortraitUpsideDown = isOriPortraitUpsideDown;
        }

        /// <summary>
        /// 默认的 SDK 初始化钩子。子类可 override 以接入真实渠道 SDK。
        /// </summary>
        public virtual void InitSDK()
        {
            PlatformDebug.Log($"------SDK Init Description Class------ : {GetType()}");
            // 真正接入时调用 Native SDK；框架层仅打日志。
        }

        /// <summary>
        /// 检查 NAME 是否匹配给定渠道名（用于运行时筛选）。
        /// </summary>
        public bool IsPlatformMatched(string name)
        {
            return !string.IsNullOrEmpty(name) && name == NAME;
        }
    }
}
