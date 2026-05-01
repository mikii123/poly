using System;
using UnityEngine;

[Serializable]
public class FireballAbility : IAbility
{
    public string Name   => "Fireball";
    public float  Damage = 50f;
    public float  Radius = 3f;
    public Color  Color  = Color.red;
    public void Activate() => Debug.Log($"Fireball! damage={Damage} radius={Radius}");
}
