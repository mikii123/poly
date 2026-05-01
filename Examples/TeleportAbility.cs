using System;
using UnityEngine;

[Serializable]
public class TeleportAbility : IAbility
{
    public string  Name   => "Teleport";
    public Vector3 Offset = Vector3.forward * 5f;
    public void Activate() => Debug.Log($"Teleport by {Offset}");
}
