#if USE_UNI_LUA
using LuaAPI = UniLua.Lua;
using RealStatePtr = UniLua.ILuaState;
using LuaCSFunction = UniLua.CSharpFunctionDelegate;
#else
using LuaAPI = XLua.LuaDLL.Lua;
using RealStatePtr = System.IntPtr;
using LuaCSFunction = XLua.LuaDLL.lua_CSFunction;
#endif

using XLua;
using System.Collections.Generic;


namespace XLua.CSObjectWrap
{
    using Utils = XLua.Utils;
    public class NewFrameworkCoreXDebugWrap 
    {
        public static void __Register(RealStatePtr L)
        {
			ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			System.Type type = typeof(NewFramework.Core.XDebug);
			Utils.BeginObjectRegister(type, L, translator, 0, 13, 3, 3);
			
			Utils.RegisterFunc(L, Utils.METHOD_IDX, "AddLog", _m_AddLog);
			Utils.RegisterFunc(L, Utils.METHOD_IDX, "AddGreenLog", _m_AddGreenLog);
			Utils.RegisterFunc(L, Utils.METHOD_IDX, "AddWarningLog", _m_AddWarningLog);
			Utils.RegisterFunc(L, Utils.METHOD_IDX, "AddWarningLog2", _m_AddWarningLog2);
			Utils.RegisterFunc(L, Utils.METHOD_IDX, "AddErrorLog", _m_AddErrorLog);
			Utils.RegisterFunc(L, Utils.METHOD_IDX, "AddErrorLog2", _m_AddErrorLog2);
			Utils.RegisterFunc(L, Utils.METHOD_IDX, "BeginProfile", _m_BeginProfile);
			Utils.RegisterFunc(L, Utils.METHOD_IDX, "RegisterGroupProfile", _m_RegisterGroupProfile);
			Utils.RegisterFunc(L, Utils.METHOD_IDX, "BeginGroupProfile", _m_BeginGroupProfile);
			Utils.RegisterFunc(L, Utils.METHOD_IDX, "EndProfile", _m_EndProfile);
			Utils.RegisterFunc(L, Utils.METHOD_IDX, "EndGroupProfile", _m_EndGroupProfile);
			Utils.RegisterFunc(L, Utils.METHOD_IDX, "InitProfiler", _m_InitProfiler);
			Utils.RegisterFunc(L, Utils.METHOD_IDX, "PrintProfiler", _m_PrintProfiler);
			
			
			Utils.RegisterFunc(L, Utils.GETTER_IDX, "OutputChannels", _g_get_OutputChannels);
            Utils.RegisterFunc(L, Utils.GETTER_IDX, "ShowLog", _g_get_ShowLog);
            Utils.RegisterFunc(L, Utils.GETTER_IDX, "ShowTimestamp", _g_get_ShowTimestamp);
            
			Utils.RegisterFunc(L, Utils.SETTER_IDX, "OutputChannels", _s_set_OutputChannels);
            Utils.RegisterFunc(L, Utils.SETTER_IDX, "ShowLog", _s_set_ShowLog);
            Utils.RegisterFunc(L, Utils.SETTER_IDX, "ShowTimestamp", _s_set_ShowTimestamp);
            
			
			Utils.EndObjectRegister(type, L, translator, null, null,
			    null, null, null);

		    Utils.BeginClassRegister(type, L, __CreateInstance, 1, 0, 0);
			
			
            
			
			
			
			Utils.EndClassRegister(type, L, translator);
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int __CreateInstance(RealStatePtr L)
        {
            
			try {
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
				if(LuaAPI.lua_gettop(L) == 1)
				{
					
					NewFramework.Core.XDebug gen_ret = new NewFramework.Core.XDebug();
					translator.Push(L, gen_ret);
                    
					return 1;
				}
				
			}
			catch(System.Exception gen_e) {
				return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
			}
            return LuaAPI.luaL_error(L, "invalid arguments to NewFramework.Core.XDebug constructor!");
            
        }
        
		
        
		
        
        
        
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_AddLog(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
                NewFramework.Core.XDebug gen_to_be_invoked = (NewFramework.Core.XDebug)translator.FastGetCSObj(L, 1);
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count >= 1&& (LuaTypes.LUA_TNONE == LuaAPI.lua_type(L, 2) || (LuaAPI.lua_isnil(L, 2) || LuaAPI.lua_type(L, 2) == LuaTypes.LUA_TSTRING))) 
                {
                    string[] _messages = translator.GetParams<string>(L, 2);
                    
                    gen_to_be_invoked.AddLog( _messages );
                    
                    
                    
                    return 0;
                }
                if(gen_param_count >= 2&& translator.Assignable<NewFramework.Core.XDebugColor>(L, 2)&& (LuaTypes.LUA_TNONE == LuaAPI.lua_type(L, 3) || (LuaAPI.lua_isnil(L, 3) || LuaAPI.lua_type(L, 3) == LuaTypes.LUA_TSTRING))) 
                {
                    NewFramework.Core.XDebugColor _color;translator.Get(L, 2, out _color);
                    string[] _messages = translator.GetParams<string>(L, 3);
                    
                    gen_to_be_invoked.AddLog( _color, _messages );
                    
                    
                    
                    return 0;
                }
                if(gen_param_count >= 2&& translator.Assignable<NewFramework.Core.XDebugChannel>(L, 2)&& (LuaTypes.LUA_TNONE == LuaAPI.lua_type(L, 3) || (LuaAPI.lua_isnil(L, 3) || LuaAPI.lua_type(L, 3) == LuaTypes.LUA_TSTRING))) 
                {
                    NewFramework.Core.XDebugChannel _channel;translator.Get(L, 2, out _channel);
                    string[] _messages = translator.GetParams<string>(L, 3);
                    
                    gen_to_be_invoked.AddLog( _channel, _messages );
                    
                    
                    
                    return 0;
                }
                if(gen_param_count >= 3&& translator.Assignable<NewFramework.Core.XDebugChannel>(L, 2)&& translator.Assignable<NewFramework.Core.XDebugColor>(L, 3)&& (LuaTypes.LUA_TNONE == LuaAPI.lua_type(L, 4) || (LuaAPI.lua_isnil(L, 4) || LuaAPI.lua_type(L, 4) == LuaTypes.LUA_TSTRING))) 
                {
                    NewFramework.Core.XDebugChannel _channel;translator.Get(L, 2, out _channel);
                    NewFramework.Core.XDebugColor _color;translator.Get(L, 3, out _color);
                    string[] _messages = translator.GetParams<string>(L, 4);
                    
                    gen_to_be_invoked.AddLog( _channel, _color, _messages );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to NewFramework.Core.XDebug.AddLog!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_AddGreenLog(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
                NewFramework.Core.XDebug gen_to_be_invoked = (NewFramework.Core.XDebug)translator.FastGetCSObj(L, 1);
            
            
                
                {
                    string[] _messages = translator.GetParams<string>(L, 2);
                    
                    gen_to_be_invoked.AddGreenLog( _messages );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_AddWarningLog(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
                NewFramework.Core.XDebug gen_to_be_invoked = (NewFramework.Core.XDebug)translator.FastGetCSObj(L, 1);
            
            
                
                {
                    string[] _messages = translator.GetParams<string>(L, 2);
                    
                    gen_to_be_invoked.AddWarningLog( _messages );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_AddWarningLog2(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
                NewFramework.Core.XDebug gen_to_be_invoked = (NewFramework.Core.XDebug)translator.FastGetCSObj(L, 1);
            
            
                
                {
                    string _format = LuaAPI.lua_tostring(L, 2);
                    object[] _args = translator.GetParams<object>(L, 3);
                    
                    gen_to_be_invoked.AddWarningLog2( _format, _args );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_AddErrorLog(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
                NewFramework.Core.XDebug gen_to_be_invoked = (NewFramework.Core.XDebug)translator.FastGetCSObj(L, 1);
            
            
                
                {
                    string[] _messages = translator.GetParams<string>(L, 2);
                    
                    gen_to_be_invoked.AddErrorLog( _messages );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_AddErrorLog2(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
                NewFramework.Core.XDebug gen_to_be_invoked = (NewFramework.Core.XDebug)translator.FastGetCSObj(L, 1);
            
            
                
                {
                    string _format = LuaAPI.lua_tostring(L, 2);
                    object[] _args = translator.GetParams<object>(L, 3);
                    
                    gen_to_be_invoked.AddErrorLog2( _format, _args );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_BeginProfile(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
                NewFramework.Core.XDebug gen_to_be_invoked = (NewFramework.Core.XDebug)translator.FastGetCSObj(L, 1);
            
            
                
                {
                    string _title = LuaAPI.lua_tostring(L, 2);
                    
                    gen_to_be_invoked.BeginProfile( _title );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_RegisterGroupProfile(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
                NewFramework.Core.XDebug gen_to_be_invoked = (NewFramework.Core.XDebug)translator.FastGetCSObj(L, 1);
            
            
                
                {
                    string _title = LuaAPI.lua_tostring(L, 2);
                    
                    gen_to_be_invoked.RegisterGroupProfile( _title );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_BeginGroupProfile(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
                NewFramework.Core.XDebug gen_to_be_invoked = (NewFramework.Core.XDebug)translator.FastGetCSObj(L, 1);
            
            
                
                {
                    string _title = LuaAPI.lua_tostring(L, 2);
                    
                    gen_to_be_invoked.BeginGroupProfile( _title );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_EndProfile(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
                NewFramework.Core.XDebug gen_to_be_invoked = (NewFramework.Core.XDebug)translator.FastGetCSObj(L, 1);
            
            
                
                {
                    
                    gen_to_be_invoked.EndProfile(  );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_EndGroupProfile(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
                NewFramework.Core.XDebug gen_to_be_invoked = (NewFramework.Core.XDebug)translator.FastGetCSObj(L, 1);
            
            
                
                {
                    string _title = LuaAPI.lua_tostring(L, 2);
                    
                    gen_to_be_invoked.EndGroupProfile( _title );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_InitProfiler(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
                NewFramework.Core.XDebug gen_to_be_invoked = (NewFramework.Core.XDebug)translator.FastGetCSObj(L, 1);
            
            
                
                {
                    
                    gen_to_be_invoked.InitProfiler(  );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_PrintProfiler(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
                NewFramework.Core.XDebug gen_to_be_invoked = (NewFramework.Core.XDebug)translator.FastGetCSObj(L, 1);
            
            
                
                {
                    
                    gen_to_be_invoked.PrintProfiler(  );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        
        
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_OutputChannels(RealStatePtr L)
        {
		    try {
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			
                NewFramework.Core.XDebug gen_to_be_invoked = (NewFramework.Core.XDebug)translator.FastGetCSObj(L, 1);
                LuaAPI.xlua_pushinteger(L, gen_to_be_invoked.OutputChannels);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_ShowLog(RealStatePtr L)
        {
		    try {
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			
                NewFramework.Core.XDebug gen_to_be_invoked = (NewFramework.Core.XDebug)translator.FastGetCSObj(L, 1);
                LuaAPI.lua_pushboolean(L, gen_to_be_invoked.ShowLog);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_ShowTimestamp(RealStatePtr L)
        {
		    try {
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			
                NewFramework.Core.XDebug gen_to_be_invoked = (NewFramework.Core.XDebug)translator.FastGetCSObj(L, 1);
                LuaAPI.lua_pushboolean(L, gen_to_be_invoked.ShowTimestamp);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _s_set_OutputChannels(RealStatePtr L)
        {
		    try {
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			
                NewFramework.Core.XDebug gen_to_be_invoked = (NewFramework.Core.XDebug)translator.FastGetCSObj(L, 1);
                gen_to_be_invoked.OutputChannels = LuaAPI.xlua_tointeger(L, 2);
            
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 0;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _s_set_ShowLog(RealStatePtr L)
        {
		    try {
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			
                NewFramework.Core.XDebug gen_to_be_invoked = (NewFramework.Core.XDebug)translator.FastGetCSObj(L, 1);
                gen_to_be_invoked.ShowLog = LuaAPI.lua_toboolean(L, 2);
            
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 0;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _s_set_ShowTimestamp(RealStatePtr L)
        {
		    try {
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			
                NewFramework.Core.XDebug gen_to_be_invoked = (NewFramework.Core.XDebug)translator.FastGetCSObj(L, 1);
                gen_to_be_invoked.ShowTimestamp = LuaAPI.lua_toboolean(L, 2);
            
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 0;
        }
        
		
		
		
		
    }
}
