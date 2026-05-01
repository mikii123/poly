using Poly;
using UnityEngine;

/// <summary>
/// Demonstrates [PolySerialize] with Unity Object references.
/// Setup:
///   1. Add EnemyController to a GameObject, drag it into DamageTarget / InteractTarget.
///   2. Add PickupItem to another GameObject, drag it into InteractTarget.
///   3. Use the buttons to test at runtime.
/// </summary>
public class PolyUnityRefExample : PolyBehaviour
{
    [Header("Unity Object References via [PolySerialize]")]
    [PolySerialize] public IDamageable  DamageTarget;
    [PolySerialize] public IInteractable InteractTarget;

    [Header("Settings")]
    public int DamageAmount = 25;

    [Button("Deal Damage", ButtonSize.Large)]
    private void DealDamage()
    {
        if (DamageTarget == null) { Debug.LogWarning("No DamageTarget assigned."); return; }
        DamageTarget.TakeDamage(DamageAmount);
    }

    [Button("Interact")]
    private void DoInteract()
    {
        if (InteractTarget == null) { Debug.LogWarning("No InteractTarget assigned."); return; }
        InteractTarget.Interact(gameObject);
    }

    [Button("Print Targets", ButtonSize.Small)]
    private void PrintTargets()
    {
        Debug.Log($"DamageTarget:   {DamageTarget?.GetType().Name ?? "null"}");
        Debug.Log($"InteractTarget: {InteractTarget?.GetType().Name ?? "null"}");
    }
}
