using System;
using System.Collections.Generic;
using System.Reflection;

namespace ShapeOfDreamsStarChart.Lobby
{
    /// <summary>
    /// Cached reflection helpers for clipboard access (zero IMGUIModule compile dependency),
    /// safe Dew.UI / Dew.Contents cross-version calls, and optional DewIdentityChange interop.
    /// </summary>
    internal static class ReflectionHelper
    {
        private static bool _clipboardSearched;
        private static PropertyInfo _clipboardProp;

        private static bool _identitySearched;
        private static Func<bool> _identityEnabled;
        private static Func<string, string> _identityStorageHero;

        private static readonly Dictionary<string, Type> TypeCache =
            new Dictionary<string, Type>(StringComparer.Ordinal);
        private static readonly Dictionary<string, MemberInfo> MemberCache =
            new Dictionary<string, MemberInfo>(StringComparer.Ordinal);
        private static readonly Dictionary<string, MethodInfo> MethodCache =
            new Dictionary<string, MethodInfo>(StringComparer.Ordinal);

        public static bool CopyToClipboard(string text)
        {
            if (text == null) text = string.Empty;
            try
            {
                EnsureClipboardProp();
                if (_clipboardProp != null)
                {
                    _clipboardProp.SetValue(null, text, null);
                    return true;
                }
            }
            catch
            {
            }
            return false;
        }

        public static bool TryReadClipboard(out string text)
        {
            text = string.Empty;
            try
            {
                EnsureClipboardProp();
                if (_clipboardProp != null)
                {
                    object val = _clipboardProp.GetValue(null, null);
                    text = val as string ?? string.Empty;
                    return true;
                }
            }
            catch
            {
            }
            return false;
        }

        public static string ResolveStorageHero(string heroKey)
        {
            if (string.IsNullOrEmpty(heroKey)) return string.Empty;
            try
            {
                EnsureIdentityInterop();
                if (_identityEnabled != null && _identityStorageHero != null && _identityEnabled())
                {
                    string mapped = _identityStorageHero(heroKey);
                    if (!string.IsNullOrEmpty(mapped)) return mapped;
                }
            }
            catch
            {
            }
            return heroKey;
        }

        public static Type FindType(string fullName)
        {
            if (string.IsNullOrEmpty(fullName)) return null;
            Type cached;
            if (TypeCache.TryGetValue(fullName, out cached)) return cached;

            Type found = Type.GetType(fullName, false);
            if (found == null)
            {
                Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    try
                    {
                        found = asms[i].GetType(fullName, false);
                        if (found != null) break;
                    }
                    catch
                    {
                    }
                }
            }
            TypeCache[fullName] = found;
            return found;
        }

        public static object ReadMember(object target, string memberName)
        {
            if (target == null || string.IsNullOrEmpty(memberName)) return null;
            Type t = target.GetType();
            string cacheKey = t.FullName + "." + memberName;
            MemberInfo mi;
            if (!MemberCache.TryGetValue(cacheKey, out mi))
            {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                mi = (MemberInfo)t.GetField(memberName, flags) ?? (MemberInfo)t.GetProperty(memberName, flags);
                MemberCache[cacheKey] = mi;
            }
            if (mi == null) return null;
            try
            {
                FieldInfo fi = mi as FieldInfo;
                if (fi != null) return fi.GetValue(target);
                PropertyInfo pi = mi as PropertyInfo;
                if (pi != null && pi.GetIndexParameters().Length == 0) return pi.GetValue(target, null);
            }
            catch
            {
            }
            return null;
        }

        public static object ReadStaticMember(Type type, string memberName)
        {
            if (type == null || string.IsNullOrEmpty(memberName)) return null;
            string cacheKey = "S:" + type.FullName + "." + memberName;
            MemberInfo mi;
            if (!MemberCache.TryGetValue(cacheKey, out mi))
            {
                const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy;
                mi = (MemberInfo)type.GetField(memberName, flags) ?? (MemberInfo)type.GetProperty(memberName, flags);
                MemberCache[cacheKey] = mi;
            }
            if (mi == null) return null;
            try
            {
                FieldInfo fi = mi as FieldInfo;
                if (fi != null) return fi.GetValue(null);
                PropertyInfo pi = mi as PropertyInfo;
                if (pi != null && pi.GetIndexParameters().Length == 0) return pi.GetValue(null, null);
            }
            catch
            {
            }
            return null;
        }

        public static int ReadInt(object target, string memberName, int fallback)
        {
            object v = ReadMember(target, memberName);
            if (v is int) return (int)v;
            if (v is short) return (short)v;
            if (v is byte) return (byte)v;
            if (v is long) return (int)(long)v;
            return fallback;
        }

        public static bool ReadBool(object target, string memberName, bool fallback)
        {
            object v = ReadMember(target, memberName);
            return v is bool ? (bool)v : fallback;
        }

        public static string ReadString(object target, string memberName)
        {
            object v = ReadMember(target, memberName);
            return v as string ?? string.Empty;
        }

        public static bool TryInvoke(object target, string methodName, object[] args, out object result)
        {
            result = null;
            if (target == null || string.IsNullOrEmpty(methodName)) return false;
            Type t = target.GetType();
            int argCount = args == null ? 0 : args.Length;
            string cacheKey = t.FullName + "::" + methodName + "#" + argCount;
            MethodInfo mi;
            if (!MethodCache.TryGetValue(cacheKey, out mi))
            {
                MethodInfo[] all = t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                for (int i = 0; i < all.Length; i++)
                {
                    if (string.Equals(all[i].Name, methodName, StringComparison.Ordinal) &&
                        all[i].GetParameters().Length == argCount)
                    {
                        mi = all[i];
                        break;
                    }
                }
                MethodCache[cacheKey] = mi;
            }
            if (mi == null) return false;
            try
            {
                result = mi.Invoke(target, args);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool TryInvokeStatic(Type type, string methodName, object[] args, out object result)
        {
            result = null;
            if (type == null || string.IsNullOrEmpty(methodName)) return false;
            int argCount = args == null ? 0 : args.Length;
            string cacheKey = "S:" + type.FullName + "::" + methodName + "#" + argCount;
            MethodInfo mi;
            if (!MethodCache.TryGetValue(cacheKey, out mi))
            {
                MethodInfo[] all = type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                for (int i = 0; i < all.Length; i++)
                {
                    if (string.Equals(all[i].Name, methodName, StringComparison.Ordinal) &&
                        all[i].GetParameters().Length == argCount)
                    {
                        mi = all[i];
                        break;
                    }
                }
                MethodCache[cacheKey] = mi;
            }
            if (mi == null) return false;
            try
            {
                result = mi.Invoke(null, args);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void EnsureClipboardProp()
        {
            if (_clipboardSearched) return;
            _clipboardSearched = true;
            Type guiUtil = Type.GetType("UnityEngine.GUIUtility, UnityEngine.IMGUIModule", false);
            if (guiUtil == null) guiUtil = FindType("UnityEngine.GUIUtility");
            if (guiUtil != null)
            {
                _clipboardProp = guiUtil.GetProperty("systemCopyBuffer", BindingFlags.Public | BindingFlags.Static);
            }
        }

        private static void EnsureIdentityInterop()
        {
            if (_identitySearched) return;
            _identitySearched = true;
            Type mapper = FindType("DewIdentityChange.config.LoadoutPageMapper");
            if (mapper == null) return;
            PropertyInfo enabledProp = mapper.GetProperty("IsIdentityEnabled", BindingFlags.Public | BindingFlags.Static);
            MethodInfo enabledGet = enabledProp != null ? enabledProp.GetGetMethod() : null;
            MethodInfo storageMethod = mapper.GetMethod("GetStorageHeroType", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);
            if (enabledGet != null && storageMethod != null)
            {
                _identityEnabled = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), enabledGet);
                _identityStorageHero = (Func<string, string>)Delegate.CreateDelegate(typeof(Func<string, string>), storageMethod);
            }
        }
    }
}
