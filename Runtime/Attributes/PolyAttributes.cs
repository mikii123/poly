using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace LELWare.Poly.Attributes
{
    // -------------------------------------------------------------------------
    //  [Button]
    // -------------------------------------------------------------------------

    public enum ButtonSize { Small = 20, Medium = 28, Large = 36 }

    /// <summary>
    /// Renders a clickable button in the Inspector that invokes the decorated method.
    /// The method must have no parameters.
    /// Usage: [Button], [Button("Label")], [Button(ButtonSize.Large)]
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, Inherited = true)]
    public sealed class ButtonAttribute : Attribute
    {
        public string     Label { get; }
        public ButtonSize Size  { get; }

        public ButtonAttribute()                              => Size = ButtonSize.Medium;
        public ButtonAttribute(string label)                  { Label = label; Size = ButtonSize.Medium; }
        public ButtonAttribute(ButtonSize size)               => Size = size;
        public ButtonAttribute(string label, ButtonSize size) { Label = label; Size = size; }
    }

    // -------------------------------------------------------------------------
    //  [ShowIf] / [HideIf]
    // -------------------------------------------------------------------------

    /// <summary>
    /// Shows the field only when the condition evaluates to true.
    /// conditionMember: name of a bool field, bool property, or parameterless bool method.
    /// Usage: [ShowIf("isAdvanced")] or [ShowIf("mode", Mode.Advanced)]
    /// </summary>
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, Inherited = true)]
    public sealed class ShowIfAttribute : PropertyAttribute
    {
        public string ConditionMember { get; }
        public object CompareValue   { get; }
        public bool   HasCompare     { get; }

        public ShowIfAttribute(string member)                    => ConditionMember = member;
        public ShowIfAttribute(string member, object compareVal) { ConditionMember = member; CompareValue = compareVal; HasCompare = true; }
    }

    /// <summary>
    /// Hides the field when the condition evaluates to true.
    /// Usage: [HideIf("isSimple")] or [HideIf("mode", Mode.Basic)]
    /// </summary>
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, Inherited = true)]
    public sealed class HideIfAttribute : PropertyAttribute
    {
        public string ConditionMember { get; }
        public object CompareValue   { get; }
        public bool   HasCompare     { get; }

        public HideIfAttribute(string member)                    => ConditionMember = member;
        public HideIfAttribute(string member, object compareVal) { ConditionMember = member; CompareValue = compareVal; HasCompare = true; }
    }

    // -----------------------------------------------------------------------------
    //  Editor drawers for ShowIf / HideIf
    // -----------------------------------------------------------------------------
#if UNITY_EDITOR
    internal static class ConditionEvaluator
    {
        internal static bool Evaluate(SerializedProperty prop, string member, object compareVal, bool hasCompare)
        {
            object owner = GetOwner(prop);
            if (owner == null) return true;

            var type  = owner.GetType();
            var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            // Field
            var fi = FindField(type, member, flags);
            if (fi != null) return Compare(fi.GetValue(owner), compareVal, hasCompare);

            // Property
            var pi = type.GetProperty(member, flags);
            if (pi != null) return Compare(pi.GetValue(owner), compareVal, hasCompare);

            // Method ()
            var mi = type.GetMethod(member, flags, null, Type.EmptyTypes, null);
            if (mi != null) return Compare(mi.Invoke(owner, null), compareVal, hasCompare);

            Debug.LogWarning($"[Poly] ShowIf/HideIf: member '{member}' not found on {type.Name}");
            return true;
        }

        private static bool Compare(object value, object compareVal, bool hasCompare) =>
            hasCompare ? Equals(value, compareVal) : IsTruthy(value);

        private static bool IsTruthy(object v)
        {
            if (v is bool b) return b;
            if (v == null)   return false;
            try { return !v.Equals(Activator.CreateInstance(v.GetType())); } catch { return true; }
        }

        private static FieldInfo FindField(Type t, string name, BindingFlags flags)
        {
            while (t != null && t != typeof(object))
            {
                var f = t.GetField(name, flags);
                if (f != null) return f;
                t = t.BaseType;
            }
            return null;
        }

        private static object GetOwner(SerializedProperty prop)
        {
            object obj  = prop.serializedObject.targetObject;
            var    path = prop.propertyPath.Replace(".Array.data[", "[");
            var    parts = path.Split('.');

            for (int i = 0; i < parts.Length - 1; i++)
            {
                var p = parts[i];
                if (p.Contains("["))
                {
                    int bi  = p.IndexOf('[');
                    var fn  = p[..bi];
                    int idx = int.Parse(p[(bi + 1)..p.IndexOf(']')]);
                    obj = GetFieldValue(obj, fn);
                    if (obj is IList list) obj = list[idx];
                }
                else obj = GetFieldValue(obj, p);
                if (obj == null) return null;
            }
            return obj;
        }

        private static object GetFieldValue(object obj, string name)
        {
            if (obj == null) return null;
            var t = obj.GetType();
            while (t != null)
            {
                var f = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (f != null) return f.GetValue(obj);
                t = t.BaseType;
            }
            return null;
        }
    }

    [CustomPropertyDrawer(typeof(ShowIfAttribute))]
    public sealed class ShowIfDrawer : PropertyDrawer
    {
        bool Visible(SerializedProperty p) { var a = (ShowIfAttribute)attribute; return ConditionEvaluator.Evaluate(p, a.ConditionMember, a.CompareValue, a.HasCompare); }
        public override float GetPropertyHeight(SerializedProperty p, GUIContent l) => Visible(p) ? EditorGUI.GetPropertyHeight(p, l, true) : 0f;
        public override void OnGUI(Rect r, SerializedProperty p, GUIContent l) { if (Visible(p)) EditorGUI.PropertyField(r, p, l, true); }
    }

    [CustomPropertyDrawer(typeof(HideIfAttribute))]
    public sealed class HideIfDrawer : PropertyDrawer
    {
        bool Hidden(SerializedProperty p) { var a = (HideIfAttribute)attribute; return ConditionEvaluator.Evaluate(p, a.ConditionMember, a.CompareValue, a.HasCompare); }
        public override float GetPropertyHeight(SerializedProperty p, GUIContent l) => Hidden(p) ? 0f : EditorGUI.GetPropertyHeight(p, l, true);
        public override void OnGUI(Rect r, SerializedProperty p, GUIContent l) { if (!Hidden(p)) EditorGUI.PropertyField(r, p, l, true); }
    }

#endif
}