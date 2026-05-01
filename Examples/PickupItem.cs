using UnityEngine;

public class PickupItem : MonoBehaviour, IInteractable
{
    [SerializeField] private string _itemName = "Health Potion";

    public string InteractionPrompt => $"Pick up {_itemName}";

    public void Interact(GameObject interactor)
    {
        Debug.Log($"{interactor.name} picked up {_itemName}!");
        Destroy(gameObject);
    }
}
