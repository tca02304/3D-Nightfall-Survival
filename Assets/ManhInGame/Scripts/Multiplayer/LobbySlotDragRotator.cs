using UnityEngine;
using UnityEngine.EventSystems;

namespace Nightfall.Multiplayer
{
    /// <summary>
    /// Allows dragging horizontally on a Multiplayer Lobby 3D player card to rotate the character 360°,
    /// and double-clicking to smoothly reset facing the camera.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LobbySlotDragRotator : MonoBehaviour, IDragHandler, IPointerClickHandler
    {
        [SerializeField] private LobbyPlayerPreviewStage stage;
        [SerializeField, Range(0, 3)] private int slotIndex;
        [SerializeField] private float dragSensitivity = 0.55f;

        public void Configure(LobbyPlayerPreviewStage ownerStage, int index)
        {
            stage = ownerStage;
            slotIndex = index;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (stage == null || eventData == null) return;
            stage.AddUserYaw(slotIndex, -eventData.delta.x * dragSensitivity);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (stage == null || eventData == null) return;
            if (eventData.clickCount >= 2)
                stage.ResetUserYaw(slotIndex);
        }
    }
}
