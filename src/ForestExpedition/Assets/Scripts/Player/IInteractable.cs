using UnityEngine;

namespace ForestExpedition.Player
{
    /// <summary>Implemented by scenery that reacts to a nearby stick tap or interaction.</summary>
    public interface IInteractable
    {
        string InteractionPrompt { get; }
        void Interact(Vector3 point, Vector3 normal);
    }
}
