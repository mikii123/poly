using System;
using System.Reflection;

namespace LELWare.Poly.Core
{
    /// <summary>
    /// Uniform wrapper over <see cref="FieldInfo"/> and <see cref="PropertyInfo"/>
    /// so [PolySerialize] can target both fields and properties (with get/set accessors).
    /// </summary>
    public readonly struct PolyMember
    {
        public readonly MemberInfo   MemberInfo;
        public readonly FieldInfo    Field;
        public readonly PropertyInfo Property;

        public PolyMember(FieldInfo f)    { MemberInfo = f; Field = f;    Property = null; }
        public PolyMember(PropertyInfo p) { MemberInfo = p; Field = null; Property = p;    }

        public string Name      => MemberInfo.Name;
        public Type   ValueType => Field != null ? Field.FieldType : Property.PropertyType;
        public bool   IsField   => Field != null;

        public object GetValue(object target) =>
            Field != null ? Field.GetValue(target) : Property.GetValue(target);

        public void SetValue(object target, object value)
        {
            if (Field != null) Field.SetValue(target, value);
            else               Property.SetValue(target, value);
        }

        public bool IsDefined(Type attributeType, bool inherit) =>
            MemberInfo.IsDefined(attributeType, inherit);

        public T GetCustomAttribute<T>() where T : Attribute =>
            MemberInfo.GetCustomAttribute<T>();
    }
}
