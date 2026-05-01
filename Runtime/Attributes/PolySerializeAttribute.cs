using System;

namespace LELWare.Poly.Attributes
{
    /// <summary>
    /// Marks a field for polymorphic serialization.
    /// Supports interfaces, abstract classes, concrete classes, and structs.
    ///
    /// Requirements:
    ///   - The declaring class must inherit from PolyBehaviour or PolyObject.
    ///
    /// Usage:
    ///   [PolySerialize] public IAbility Ability;
    ///   [PolySerialize] public BaseStats Stats;
    ///   [PolySerialize] public List&lt;IDamageModifier&gt; Modifiers;
    /// </summary>
    [AttributeUsage(
        AttributeTargets.Field | AttributeTargets.Property,
        AllowMultiple = false,
        Inherited     = true)]
    public sealed class PolySerializeAttribute : Attribute { }
}
