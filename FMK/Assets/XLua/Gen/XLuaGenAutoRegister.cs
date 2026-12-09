#if USE_UNI_LUA
using LuaAPI = UniLua.Lua;
using RealStatePtr = UniLua.ILuaState;
using LuaCSFunction = UniLua.CSharpFunctionDelegate;
#else
using LuaAPI = XLua.LuaDLL.Lua;
using RealStatePtr = System.IntPtr;
using LuaCSFunction = XLua.LuaDLL.lua_CSFunction;
#endif

using System;
using System.Collections.Generic;
using System.Reflection;

// P6-3b asmdef 拆分：本文件原含 XLua_Gen_Initer_Register__（注册全部 wrap），
// 因其引用 GameUI 类型（GameUI_*Wrap），移至 Assets/XLua/GenProject/
// （Assembly-CSharp 程序集）以避免 XLua → GameUI → NewFramework.Lua → XLua 循环依赖。
// 此处仅保留必须与 XLua 同程序集的 partial 扩展（InternalGlobals 字段初始化）。
namespace XLua
{
	internal partial class InternalGlobals
    {
	    static InternalGlobals()
		{
		    extensionMethodMap = new Dictionary<Type, IEnumerable<MethodInfo>>()
			{

			};

			genTryArrayGetPtr = StaticLuaCallbacks.__tryArrayGet;
            genTryArraySetPtr = StaticLuaCallbacks.__tryArraySet;
		}
	}
}
