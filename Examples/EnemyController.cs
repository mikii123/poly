using UnityEngine;

public class EnemyController : MonoBehaviour, IDamageable, IInteractable, IAbility
{
    [SerializeField] private int _maxHealth = 100;

    public int    Health            { get; private set; }
    public string InteractionPrompt => $"Attack {gameObject.name}";

    private void Awake() => Health = _maxHealth;

    public void TakeDamage(int amount)
    {
        Health = Mathf.Max(0, Health - amount);
        Debug.Log($"{name} took {amount} damage. HP: {Health}/{_maxHealth}");
        if (Health == 0) Debug.Log($"{name} defeated!");
    }

    public void Interact(GameObject interactor)
    {
        Debug.Log($"{interactor.name} interacts with {name}");
        TakeDamage(10);
    }

    public string Name => "";

    public void Activate()
    {
        
    }
}
