using System;

[Serializable]
public abstract class BaseStats
{
    public int MaxHealth = 100;
    public int Level     = 1;
}

[Serializable] public class WarriorStats : BaseStats { public float Armor = 50f; }
[Serializable] public class MageStats    : BaseStats { public float Mana  = 200f; }

[Serializable]
public struct DamageInfo
{
    public float      Amount;
    public DamageType Type;
    public bool       IsCritical;
}

public enum DamageType { Physical, Fire, Ice, Lightning }
