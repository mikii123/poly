using System;
using Poly;
using UnityEngine;

[Serializable]
public class HealAbility : IAbility
{
    public string Name       => "Heal";
    public float  HealAmount = 30f;
    public bool   OverTime   = false;
    [ShowIf("OverTime")] public float Duration = 5f;
    public void Activate() => Debug.Log($"Heal {HealAmount}");
}
