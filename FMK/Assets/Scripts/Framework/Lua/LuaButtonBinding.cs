using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace NewFramework.Lua
{
    /// <summary>
    /// 把 UGUI Button 的点击转发到 Lua 函数。
    ///
    /// 由 <see cref="LuaUIBridge.BindButton"/> 动态挂载；
    /// 按钮销毁时自动移除监听，避免 Lua 回调打到已关闭的窗口。
    /// </summary>
    public sealed class LuaButtonBinding : MonoBehaviour
    {
        private Button _button;
        private UnityAction _handler;
        private string _luaFunction;
        private string _prefabKey;
        private string _path;

        public void Bind(Button button, string prefabKey, string path, string luaFunction)
        {
            Unbind();

            _button = button;
            _prefabKey = prefabKey;
            _path = path;
            _luaFunction = luaFunction;
            _handler = delegate
            {
                LuaScriptService.singleton.Call(_luaFunction, _prefabKey, _path);
            };

            _button.onClick.AddListener(_handler);
        }

        private void Unbind()
        {
            if (_button != null && _handler != null)
                _button.onClick.RemoveListener(_handler);

            _handler = null;
        }

        private void OnDestroy() => Unbind();
    }
}
