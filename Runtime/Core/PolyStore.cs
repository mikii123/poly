using System;
using System.Collections.Generic;
using UnityEngine;

namespace LELWare.Poly.Core
{
    /// <summary>
    /// Stores JSON payload and type discriminator for one [PolySerialize] field.
    /// Serialized natively by Unity as plain strings — clean git diffs.
    /// </summary>
    [Serializable]
    public class PolyEntry
    {
        [SerializeField] public string FieldName = "";
        [SerializeField] public string TypeName  = "";
        [SerializeField] public string Json      = "{}";
    }

    /// <summary>
    /// Container for all PolyEntry records belonging to one component.
    /// Also stores Unity Object references separately so Unity never loses them
    /// even when the concrete type changes (mirrors how Odin handles this).
    /// </summary>
    [Serializable]
    public class PolyStore
    {
        [SerializeField] public List<PolyEntry>          Entries    = new();
        [SerializeField] public List<string>             RefKeys    = new();   // parallel to UnityRefs
        [SerializeField] public List<UnityEngine.Object> UnityRefs  = new();  // Unity Object references

        // ── JSON entries ──────────────────────────────────────────────────

        public bool TryGet(string fieldName, out PolyEntry entry)
        {
            foreach (var e in Entries) if (e.FieldName == fieldName) { entry = e; return true; }
            entry = null;
            return false;
        }

        public PolyEntry GetOrCreate(string fieldName)
        {
            if (TryGet(fieldName, out var e)) return e;
            var ne = new PolyEntry { FieldName = fieldName };
            Entries.Add(ne);
            return ne;
        }

        public void Set(string fieldName, string typeName, string json)
        {
            var e = GetOrCreate(fieldName);
            e.TypeName = typeName;
            e.Json     = json;
        }

        public void Remove(string fieldName) => Entries.RemoveAll(e => e.FieldName == fieldName);

        // ── Unity Object references ───────────────────────────────────────

        /// <summary>
        /// Stores a Unity Object reference under a key (typically fieldName).
        /// Keeps the reference list tight — no nulls for missing keys.
        /// </summary>
        public void SetUnityRef(string key, UnityEngine.Object obj)
        {
            int idx = RefKeys.IndexOf(key);
            if (idx >= 0) { UnityRefs[idx] = obj; return; }
            RefKeys.Add(key);
            UnityRefs.Add(obj);
        }

        public UnityEngine.Object GetUnityRef(string key)
        {
            int idx = RefKeys.IndexOf(key);
            return idx >= 0 ? UnityRefs[idx] : null;
        }

        public void RemoveUnityRef(string key)
        {
            int idx = RefKeys.IndexOf(key);
            if (idx < 0) return;
            RefKeys.RemoveAt(idx);
            UnityRefs.RemoveAt(idx);
        }

        public void Clear() { Entries.Clear(); RefKeys.Clear(); UnityRefs.Clear(); }
    }
}
