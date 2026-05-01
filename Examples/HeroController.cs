using System;
using System.Collections.Generic;
using Poly;
using UnityEngine;

public class HeroController : PolyBehaviour
{
    [Header("Polymorphic — interfaces")]
    [PolySerialize] public IAbility PrimaryAbility;
    [PolySerialize] public IAbility SecondaryAbility;

    [Header("Polymorphic — abstract class")]
    [PolySerialize] public BaseStats Stats;

    [Header("Polymorphic — struct")]
    [PolySerialize] public DamageInfo BaseDamage;

    [Header("Polymorphic — collection")]
    [PolySerialize] public IList<IAbility> PolyList;
    [PolySerialize] public IList<IInteractable> RefList;
    [PolySerialize] public IList<string> NativeList;

    [Header("Polymorphic — dictionary")] 
    [PolySerialize] public IDictionary<string, string> NativeSet;
    [PolySerialize] public IDictionary<string, IAbility> NativeRefSet;
    [PolySerialize] public IDictionary<IAbility, IInteractable> RefSet;

    [Header("ShowIf / HideIf")]
    public bool IsElite = false;

    [ShowIf("IsElite")]  public float  EliteMultiplier = 1.5f;
    [HideIf("IsElite")]  public string BasicHint       = "Regular hero";

    public DamageType Element = DamageType.Fire;
    [ShowIf("Element", DamageType.Fire)] public float BurnDuration = 3f;
    [ShowIf("Element", DamageType.Ice)]  public float FreezeChance = 0.25f;

    [Button("Use Primary Ability", ButtonSize.Large)]
    private void UsePrimary() => PrimaryAbility?.Activate();

    [Button("Use Secondary Ability")]
    private void UseSecondary() => SecondaryAbility?.Activate();

    [Button("Print Stats")]
    private void PrintStats()
    {
        if (Stats == null) { Debug.Log("No stats assigned."); return; }
        Debug.Log($"HP={Stats.MaxHealth} Level={Stats.Level} [{Stats.GetType().Name}]");
    }

    [Button("Reset All", ButtonSize.Small)]
    private void ResetAll()
    {
        PrimaryAbility   = null;
        SecondaryAbility = null;
        Stats            = null;
    }
}
