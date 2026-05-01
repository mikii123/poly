using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using LELWare.Poly.Attributes;
using UnityEngine;

namespace LELWare.Poly.Core 
{
    /// <summary>
    /// Base class for MonoBehaviours that use [PolySerialize].
    /// Change your component's base class from MonoBehaviour to PolyBehaviour.
    ///
    /// Usage:
    ///   public class MyComponent : PolyBehaviour
    ///   {
    ///       [PolySerialize] public IAbility Ability;
    ///       [PolySerialize] public BaseStats Stats;
    ///   }
    /// </summary>
    public abstract class PolyBehaviour : MonoBehaviour, ISerializationCallbackReceiver
    {
        [SerializeField, HideInInspector]
        private PolyStore _polyStore = new();

        public virtual void OnBeforeSerialize()  => PolySerializer.Serialize(this, _polyStore);
        public virtual void OnAfterDeserialize() => PolySerializer.Deserialize(this, _polyStore);

        internal PolyStore PolyStore => _polyStore;
    }

    /// <summary>
    /// Base class for ScriptableObjects that use [PolySerialize].
    ///
    /// Usage:
    ///   [CreateAssetMenu]
    ///   public class MyData : PolyObject
    ///   {
    ///       [PolySerialize] public IReward Reward;
    ///   }
    /// </summary>
    public abstract class PolyObject : ScriptableObject, ISerializationCallbackReceiver
    {
        [SerializeField, HideInInspector]
        private PolyStore _polyStore = new();

        public virtual void OnBeforeSerialize()  => PolySerializer.Serialize(this, _polyStore);
        public virtual void OnAfterDeserialize() => PolySerializer.Deserialize(this, _polyStore);

        internal PolyStore PolyStore => _polyStore;
    }

    // -------------------------------------------------------------------------

    public static class PolySerializer
    {
        private static readonly BindingFlags Flags =
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        /// <summary>
        /// Called by Unity before serialization.
        /// Reads [PolySerialize] fields and writes JSON + type name to the store.
        /// Unity Object references are NOT written here — they live in store.UnityRefs.
        /// </summary>
        public static void Serialize(object target, PolyStore store)
        {
            foreach (var member in GetPolyMembers(target.GetType()))
            {
                // ── Poly dictionary (Dictionary<IKey, IVal>, etc.) ──
                if (IsPolyDictionary(member.ValueType))
                {
                    SerializePolyDict(member.Name, member.GetValue(target) as IDictionary, store);
                    continue;
                }

                // ── Poly collection (List<IFoo>, IFoo[], etc.) ──
                if (IsPolyCollection(member.ValueType))
                {
                    SerializePolyList(member.Name, member.GetValue(target) as IList, store);
                    continue;
                }

                object value = member.GetValue(target);

                // If the current value is a Unity Object, store it as a ref — don't JSON-serialize it.
                if (value is UnityEngine.Object unityObj)
                {
                    store.SetUnityRef(member.Name, unityObj);
                    store.Remove(member.Name); // clear any stale JSON entry
                    continue;
                }

                if (value == null)
                {
                    store.Remove(member.Name);
                    // Keep Unity ref intact — user may reassign later.
                    continue;
                }

                store.Set(member.Name, value.GetType().AssemblyQualifiedName, PolyJson.Serialize(value));
            }
        }

        /// <summary>
        /// Called by Unity after deserialization.
        /// Restores [PolySerialize] fields from the store.
        /// Unity Object references take priority over JSON entries.
        /// </summary>
        public static void Deserialize(object target, PolyStore store)
        {
            foreach (var member in GetPolyMembers(target.GetType()))
            {
                // ── Poly dictionary ──
                if (IsPolyDictionary(member.ValueType))
                {
                    member.SetValue(target, DeserializePolyDict(member.Name, member.ValueType, store));
                    continue;
                }

                // ── Poly collection ──
                if (IsPolyCollection(member.ValueType))
                {
                    member.SetValue(target, DeserializePolyList(member.Name, member.ValueType, store));
                    continue;
                }

                // Priority 1: Unity Object reference
                var unityRef = store.GetUnityRef(member.Name);
                if (unityRef != null)
                {
                    // Extract component if the member type is an interface/abstract and ref is a GameObject
                    object resolved = ResolveUnityRef(unityRef, member.ValueType);
                    if (resolved != null) { member.SetValue(target, resolved); continue; }
                }

                // Priority 2: JSON entry
                if (!store.TryGet(member.Name, out var entry) || string.IsNullOrEmpty(entry.TypeName))
                {
                    member.SetValue(target, null);
                    continue;
                }

                var type = Type.GetType(entry.TypeName);
                if (type == null)
                {
                    Debug.LogWarning($"[{nameof(PolySerializer)}] Type '{entry.TypeName}' not found for member '{member.Name}'. Possible refactor.");
                    member.SetValue(target, null);
                    continue;
                }

                try { member.SetValue(target, PolyJson.Deserialize(entry.Json, type)); }
                catch (Exception e) { Debug.LogError($"[{nameof(PolySerializer)}] Deserialization error for '{member.Name}': {e.Message}"); member.SetValue(target, null); }
            }
        }

        /// <summary>
        /// Resolves a Unity Object to the field's declared type.
        /// Handles: exact match, Component → interface, GameObject → component → interface.
        /// </summary>
        public static object ResolveUnityRef(UnityEngine.Object unityRef, Type fieldType)
        {
            if (unityRef == null) return null;

            // Direct assignability (e.g. MonoBehaviour stored as MonoBehaviour field)
            if (fieldType.IsInstanceOfType(unityRef)) return unityRef;

            // Component that implements the interface / inherits the abstract class
            if (unityRef is Component comp)
            {
                if (fieldType.IsInstanceOfType(comp)) return comp;
                // Search other components on the same GameObject
                foreach (var c in comp.GetComponents<Component>())
                    if (fieldType.IsInstanceOfType(c)) return c;
            }

            // GameObject → search all components
            if (unityRef is GameObject go)
                foreach (var c in go.GetComponents<Component>())
                    if (fieldType.IsInstanceOfType(c)) return c;

            return null;
        }

        public static PolyMember[] GetPolyMembers(Type type)
        {
            var result = new System.Collections.Generic.List<PolyMember>();
            var t = type;
            while (t != null && t != typeof(MonoBehaviour)
                             && t != typeof(ScriptableObject)
                             && t != typeof(PolyBehaviour)
                             && t != typeof(PolyObject)
                             && t != typeof(object))
            {
                foreach (var f in t.GetFields(Flags | BindingFlags.DeclaredOnly))
                    if (!f.IsStatic && f.IsDefined(typeof(PolySerializeAttribute), true))
                        result.Add(new PolyMember(f));

                foreach (var p in t.GetProperties(Flags | BindingFlags.DeclaredOnly))
                {
                    if (!p.IsDefined(typeof(PolySerializeAttribute), true)) continue;
                    if (p.GetIndexParameters().Length > 0) continue; // skip indexers
                    if (!p.CanRead || !p.CanWrite)
                    {
                        Debug.LogWarning($"[{nameof(PolySerializer)}] Property '{t.Name}.{p.Name}' is marked [PolySerialize] but lacks both get and set accessors — skipped.");
                        continue;
                    }
                    var getter = p.GetGetMethod(true);
                    if (getter != null && getter.IsStatic) continue;
                    result.Add(new PolyMember(p));
                }

                t = t.BaseType;
            }
            return result.ToArray();
        }

        // ── Poly dictionary helpers ─────────────────────────────────────

        public static (Type key, Type val)? GetPolyDictKeyValueTypes(Type t)
        {
            if (t == null || !t.IsGenericType) return null;
            var def = t.GetGenericTypeDefinition();
            if (def == typeof(Dictionary<,>) || def == typeof(IDictionary<,>)
                || def == typeof(IReadOnlyDictionary<,>))
            {
                var args = t.GetGenericArguments();
                return (args[0], args[1]);
            }
            return null;
        }

        public static bool IsPolyDictionary(Type fieldType)
        {
            return GetPolyDictKeyValueTypes(fieldType) != null;
        }

        private static void SerializePolyDict(string fieldName, IDictionary dict, PolyStore store)
        {
            // Null dictionary → no marker entry, so deserialize won't auto-create one.
            if (dict == null)
            {
                store.Remove(fieldName);
                CleanupDictEntries(store, fieldName, 0);
                return;
            }

            int count = dict.Count;
            store.Set(fieldName, "PolyDict", count.ToString());
            CleanupDictEntries(store, fieldName, count);

            int i = 0;
            foreach (DictionaryEntry entry in dict)
            {
                SerializeDictElement(store, $"{fieldName}{{{i}}}.key", entry.Key);
                SerializeDictElement(store, $"{fieldName}{{{i}}}.value", entry.Value);
                i++;
            }
        }

        private static void SerializeDictElement(PolyStore store, string key, object elem)
        {
            if (elem is UnityEngine.Object unityObj)
            {
                store.SetUnityRef(key, unityObj);
                store.Remove(key);
            }
            else if (elem == null)
            {
                store.Remove(key);
                store.RemoveUnityRef(key);
            }
            else
            {
                store.Set(key, elem.GetType().AssemblyQualifiedName, PolyJson.Serialize(elem));
                store.RemoveUnityRef(key);
            }
        }

        private static IDictionary DeserializePolyDict(string fieldName, Type fieldType, PolyStore store)
        {
            // No marker entry → user never initialized this dictionary; keep it null.
            if (!store.TryGet(fieldName, out var countEntry)) return null;
            int.TryParse(countEntry.Json, out int count);

            var kv = GetPolyDictKeyValueTypes(fieldType);
            if (kv == null) return null;

            var concreteType = (fieldType.IsInterface || fieldType.IsAbstract)
                ? typeof(Dictionary<,>).MakeGenericType(kv.Value.key, kv.Value.val)
                : fieldType;
            IDictionary dict;
            try { dict = (IDictionary)Activator.CreateInstance(concreteType); }
            catch { return null; }

            for (int i = 0; i < count; i++)
            {
                object k = DeserializeDictElement(store, $"{fieldName}{{{i}}}.key", kv.Value.key);
                object v = DeserializeDictElement(store, $"{fieldName}{{{i}}}.value", kv.Value.val);
                if (k != null) dict[k] = v;
            }

            return dict;
        }

        private static object DeserializeDictElement(PolyStore store, string key, Type elemType)
        {
            var unityRef = store.GetUnityRef(key);
            if (unityRef != null)
                return ResolveUnityRef(unityRef, elemType);

            if (store.TryGet(key, out var entry) && !string.IsNullOrEmpty(entry.TypeName))
            {
                var type = Type.GetType(entry.TypeName);
                if (type != null)
                    try { return PolyJson.Deserialize(entry.Json, type); } catch { }
            }
            return null;
        }

        private static void CleanupDictEntries(PolyStore store, string fieldName, int keepCount)
        {
            string prefix = fieldName + "{";
            store.Entries.RemoveAll(e =>
            {
                if (!e.FieldName.StartsWith(prefix)) return false;
                int br = e.FieldName.IndexOf('}', prefix.Length);
                if (br < 0) return false;
                return int.TryParse(e.FieldName.Substring(prefix.Length, br - prefix.Length), out int idx)
                    && idx >= keepCount;
            });
            for (int i = store.RefKeys.Count - 1; i >= 0; i--)
            {
                if (!store.RefKeys[i].StartsWith(prefix)) continue;
                int br = store.RefKeys[i].IndexOf('}', prefix.Length);
                if (br >= 0
                    && int.TryParse(store.RefKeys[i].Substring(prefix.Length, br - prefix.Length), out int idx)
                    && idx >= keepCount)
                {
                    store.RefKeys.RemoveAt(i);
                    store.UnityRefs.RemoveAt(i);
                }
            }
        }

        // ── Poly collection helpers ──────────────────────────────────────

        public static Type GetPolyListElementType(Type t)
        {
            if (t == null) return null;
            if (t.IsArray) return t.GetElementType();
            if (!t.IsGenericType) return null;

            // Concrete types that implement non-generic IList (e.g. List<T>, subclasses)
            if (typeof(IList).IsAssignableFrom(t))
                return t.GetGenericArguments()[0];

            // Generic collection interfaces don't extend non-generic IList, check explicitly
            var def = t.GetGenericTypeDefinition();
            if (def == typeof(IList<>)       || def == typeof(ICollection<>)
             || def == typeof(IEnumerable<>) || def == typeof(IReadOnlyList<>)
             || def == typeof(IReadOnlyCollection<>))
                return t.GetGenericArguments()[0];

            return null;
        }

        public static bool IsPolyCollection(Type fieldType)
        {
            return GetPolyListElementType(fieldType) != null;
        }

        private static void SerializePolyList(string fieldName, IList list, PolyStore store)
        {
            // Null list → no marker entry, so deserialize won't auto-create one.
            if (list == null)
            {
                store.Remove(fieldName);
                CleanupListEntries(store, fieldName, 0);
                return;
            }

            int count = list.Count;
            store.Set(fieldName, "PolyList", count.ToString());
            CleanupListEntries(store, fieldName, count);

            for (int i = 0; i < count; i++)
            {
                string key  = $"{fieldName}[{i}]";
                object elem = list[i];

                if (elem is UnityEngine.Object unityObj)
                {
                    store.SetUnityRef(key, unityObj);
                    store.Remove(key);
                }
                else if (elem == null)
                {
                    store.Remove(key);
                    store.RemoveUnityRef(key);
                }
                else
                {
                    store.Set(key, elem.GetType().AssemblyQualifiedName, PolyJson.Serialize(elem));
                    store.RemoveUnityRef(key);
                }
            }
        }

        private static IList DeserializePolyList(string fieldName, Type fieldType, PolyStore store)
        {
            // No marker entry → user never initialized this list; keep it null.
            if (!store.TryGet(fieldName, out var countEntry)) return null;
            int.TryParse(countEntry.Json, out int count);

            Type elemType = GetPolyListElementType(fieldType);
            IList list;
            if (fieldType.IsArray)
                list = Array.CreateInstance(elemType, count);
            else
            {
                // Interface/abstract field types (e.g. IList<T>) can't be instantiated;
                // fall back to List<T>.
                var concreteType = (fieldType.IsInterface || fieldType.IsAbstract)
                    ? typeof(List<>).MakeGenericType(elemType)
                    : fieldType;
                try { list = (IList)Activator.CreateInstance(concreteType); }
                catch { return null; }
            }

            for (int i = 0; i < count; i++)
            {
                string key  = $"{fieldName}[{i}]";
                object elem = null;

                var unityRef = store.GetUnityRef(key);
                if (unityRef != null)
                {
                    elem = ResolveUnityRef(unityRef, elemType);
                }
                else if (store.TryGet(key, out var entry) && !string.IsNullOrEmpty(entry.TypeName))
                {
                    var type = Type.GetType(entry.TypeName);
                    if (type != null)
                        try { elem = PolyJson.Deserialize(entry.Json, type); } catch { }
                }

                if (fieldType.IsArray) ((Array)list).SetValue(elem, i);
                else                   list.Add(elem);
            }

            return list;
        }

        private static void CleanupListEntries(PolyStore store, string fieldName, int keepCount)
        {
            string prefix = fieldName + "[";
            store.Entries.RemoveAll(e =>
            {
                if (!e.FieldName.StartsWith(prefix)) return false;
                int br = e.FieldName.IndexOf(']', prefix.Length);
                return br > prefix.Length
                    && int.TryParse(e.FieldName.Substring(prefix.Length, br - prefix.Length), out int idx)
                    && idx >= keepCount;
            });
            for (int i = store.RefKeys.Count - 1; i >= 0; i--)
            {
                if (!store.RefKeys[i].StartsWith(prefix)) continue;
                int br = store.RefKeys[i].IndexOf(']', prefix.Length);
                if (br > prefix.Length
                    && int.TryParse(store.RefKeys[i].Substring(prefix.Length, br - prefix.Length), out int idx)
                    && idx >= keepCount)
                {
                    store.RefKeys.RemoveAt(i);
                    store.UnityRefs.RemoveAt(i);
                }
            }
        }
    }
}
