using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace LELWare.Poly.Core
{
    /// <summary>
    /// Scans all project assemblies and caches concrete type implementations
    /// for every base type (interface, abstract class, or concrete class).
    /// Results are cached; scanning happens once per domain load.
    /// </summary>
    public static class TypeRegistry
    {
        private static readonly Dictionary<Type, List<Type>> _cache = new();
        private static Type[] _allConcreteTypes;

        static TypeRegistry() => Rebuild();

        // ── Public API ────────────────────────────────────────────────────

        /// <summary>
        /// Returns all concrete (instantiable) types that implement or inherit baseType,
        /// sorted alphabetically by name.
        /// </summary>
        public static IReadOnlyList<Type> GetImplementations(Type baseType)
        {
            if (baseType == null) return Array.Empty<Type>();
            if (_cache.TryGetValue(baseType, out var cached)) return cached;
            return _cache[baseType] = FindImplementations(baseType);
        }

        /// <summary>Human-readable type name, handles generics.</summary>
        public static string DisplayName(Type t)
        {
            if (t == null) return "(none)";
            if (!t.IsGenericType) return t.Name;
            var name = t.Name.Split('`')[0];
            var args = string.Join(", ", t.GetGenericArguments().Select(DisplayName));
            return $"{name}<{args}>";
        }

        public static string FullDisplayName(Type t) =>
            t == null ? "(none)" : $"{t.Namespace}.{DisplayName(t)}";

        /// <summary>Force cache rebuild (call after domain reload if needed).</summary>
        public static void Invalidate() { _cache.Clear(); _allConcreteTypes = null; Rebuild(); }

        // ── Private ───────────────────────────────────────────────────────

        private static void Rebuild()
        {
            try
            {
                _allConcreteTypes = AppDomain.CurrentDomain
                    .GetAssemblies()
                    .Where(IsProjectAssembly)
                    .SelectMany(SafeGetTypes)
                    .Where(IsConcrete)
                    .ToArray();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Poly] TypeRegistry rebuild error: {e.Message}");
                _allConcreteTypes = Array.Empty<Type>();
            }
        }

        private static List<Type> FindImplementations(Type baseType)
        {
            var result = new List<Type>();
            if (IsConcrete(baseType)) result.Add(baseType);
            foreach (var t in _allConcreteTypes)
            {
                if (t == baseType) continue;
                if (CanAssign(t, baseType)) result.Add(t);
            }

            // Constructed generics (e.g. List<IAbility>) never appear in assembly scans,
            // so inject List<T> explicitly for common collection interfaces.
            if (baseType.IsInterface && baseType.IsGenericType && !baseType.IsGenericTypeDefinition)
            {
                var def  = baseType.GetGenericTypeDefinition();
                var args = baseType.GetGenericArguments();
                if (def == typeof(IList<>)           || def == typeof(ICollection<>)
                 || def == typeof(IEnumerable<>)     || def == typeof(IReadOnlyList<>)
                 || def == typeof(IReadOnlyCollection<>))
                {
                    var listOfT = typeof(List<>).MakeGenericType(args);
                    if (!result.Contains(listOfT)) result.Add(listOfT);
                }
                if (args.Length == 2 && (def == typeof(IDictionary<,>) || def == typeof(IReadOnlyDictionary<,>)))
                {
                    var dictOfKV = typeof(Dictionary<,>).MakeGenericType(args);
                    if (!result.Contains(dictOfKV)) result.Add(dictOfKV);
                }
            }

            result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.Ordinal));
            return result;
        }

        private static bool CanAssign(Type concrete, Type baseType)
        {
            if (baseType.IsInterface)
                return concrete.GetInterfaces().Any(i => InterfaceMatches(i, baseType));

            if (baseType.IsGenericTypeDefinition)
            {
                var t = concrete;
                while (t != null && t != typeof(object))
                {
                    if (t.IsGenericType && t.GetGenericTypeDefinition() == baseType) return true;
                    t = t.BaseType;
                }
                return false;
            }

            return concrete.IsSubclassOf(baseType);
        }

        // Checks whether a concrete type's interface matches the target interface,
        // including proper generic type argument compatibility for closed generics.
        private static bool InterfaceMatches(Type ifaceOnConcrete, Type target)
        {
            if (ifaceOnConcrete == target) return true;
            if (!ifaceOnConcrete.IsGenericType || !target.IsGenericType) return false;
            if (ifaceOnConcrete.GetGenericTypeDefinition() != target.GetGenericTypeDefinition()) return false;

            var concreteArgs = ifaceOnConcrete.GetGenericArguments();
            var targetArgs   = target.GetGenericArguments();
            if (concreteArgs.Length != targetArgs.Length) return false;

            for (int i = 0; i < concreteArgs.Length; i++)
                if (!targetArgs[i].IsAssignableFrom(concreteArgs[i])) return false;

            return true;
        }

        private static bool IsConcrete(Type t) =>
            !t.IsAbstract && !t.IsInterface && !t.IsGenericTypeDefinition && !t.IsSpecialName;

        private static bool IsProjectAssembly(Assembly asm)
        {
            var n = asm.GetName().Name;
            return !n.StartsWith("System",     StringComparison.Ordinal)
                && !n.StartsWith("Microsoft.", StringComparison.Ordinal)
                && !n.StartsWith("Mono.",      StringComparison.Ordinal)
                && !n.StartsWith("mscorlib",   StringComparison.Ordinal)
                && !n.StartsWith("netstandard",StringComparison.Ordinal)
                && !n.StartsWith("nunit",      StringComparison.Ordinal)
                && !n.StartsWith("JetBrains",  StringComparison.Ordinal);
        }

        private static IEnumerable<Type> SafeGetTypes(Assembly asm)
        {
            try { return asm.GetTypes(); } catch { return Array.Empty<Type>(); }
        }
    }
}
