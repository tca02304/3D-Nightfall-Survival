using UnityEngine;
using UnityEngine.EventSystems;

namespace Nightfall.Crafting
{
    [DisallowMultipleComponent]
    public sealed class FurnaceOutputClick : MonoBehaviour, IPointerClickHandler
    {
        [SerializeField] private FurnacePanelUI panel;

        // Collect completed products on a left click; empty output or full inventory remains unchanged.
        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left && panel != null)
                panel.TakeAllOutput();
        }
    }
}
