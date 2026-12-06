using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Nightfall.Crafting
{
    public sealed class FurnacePanelUI : MonoBehaviour
    {
        [SerializeField] private FurnaceController furnace;
        [SerializeField] private Image oreIcon, fuelIcon, outputIcon;
        [SerializeField] private TMP_Text oreCount, fuelCount, outputCount, remainingFuelLabel;
        [SerializeField] private Slider progress;
        [SerializeField] private TMP_Text statusLabel;
        private FurnaceController subscribed;

        // Subscribe the panel to the selected furnace only when the panel is active.
        private void OnEnable()
        {
            EnsureStatusLabel();
            EnsureNonOverlappingPosition();
            Subscribe();
            Refresh();
        }

        private void EnsureNonOverlappingPosition()
        {
            var rt = transform as RectTransform;
            var parentRt = transform.parent as RectTransform;
            if (rt == null || parentRt == null) return;
            float parentH = parentRt.rect.height;
            float parentW = parentRt.rect.width;
            if (parentH <= 1f || parentW <= 1f) return;

            // Keep FurnacePanel docked cleanly in the upper band above Inventory slots and inside viewport bounds.
            float scale = Mathf.Min(1f, (parentW - 40f) / Mathf.Max(1f, rt.rect.width), (parentH * 0.44f) / Mathf.Max(1f, rt.rect.height));
            scale = Mathf.Clamp(scale, 0.55f, 1f);
            rt.localScale = new Vector3(scale, scale, 1f);
            float halfPanelH = rt.rect.height * 0.5f * scale;
            float topY = (parentH * 0.5f) - halfPanelH - 18f;
            rt.anchoredPosition = new Vector2(0f, Mathf.Max(80f, topY));
        }

        // Closing the UI unsubscribes presentation without stopping furnace processing.
        private void OnDisable() { if (subscribed != null) subscribed.OnFurnaceChanged -= Refresh; subscribed = null; }

        // Bind a dynamically placed furnace when the existing interact system opens the panel.
        public void Bind(FurnaceController target) { furnace = target; if (isActiveAndEnabled) Subscribe(); Refresh(); }

        private void EnsureStatusLabel()
        {
            if (statusLabel != null) return;
            var existing = transform.Find("StatusLabel");
            if (existing != null)
            {
                statusLabel = existing.GetComponent<TMP_Text>();
                if (statusLabel != null) return;
            }
            var go = new GameObject("StatusLabel", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(120f, -143f);
            rt.sizeDelta = new Vector2(280f, 28f);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            if (remainingFuelLabel != null && remainingFuelLabel.font != null) tmp.font = remainingFuelLabel.font;
            tmp.fontSize = 14f;
            tmp.alignment = TextAlignmentOptions.Right;
            tmp.color = new Color(0.95f, 0.85f, 0.55f, 1f);
            tmp.raycastTarget = false;
            statusLabel = tmp;
        }

        // Keep only one subscription even when the same furnace is opened repeatedly.
        private void Subscribe()
        {
            if (subscribed == furnace) return;
            if (subscribed != null) subscribed.OnFurnaceChanged -= Refresh;
            subscribed = furnace;
            if (subscribed != null) subscribed.OnFurnaceChanged += Refresh;
        }

        // Refresh material icons, exact amounts, burn credits, and progress using existing item data.
        public void Refresh()
        {
            RenderSlot(oreIcon, oreCount, furnace != null ? furnace.OreId : 0, furnace != null ? furnace.OreAmount : 0);
            RenderSlot(fuelIcon, fuelCount, furnace != null ? furnace.FuelId : 0, furnace != null ? furnace.FuelAmount : 0);
            RenderSlot(outputIcon, outputCount, furnace != null ? furnace.OutputId : 0, furnace != null ? furnace.OutputAmount : 0);
            if (statusLabel != null) statusLabel.text = furnace != null ? furnace.Status : "No furnace";
            if (progress != null) progress.normalizedValue = furnace != null ? furnace.Progress01 : 0f;
            if (remainingFuelLabel != null) remainingFuelLabel.text = "Fuel credits: " + (furnace != null ? furnace.RemainingFuelUses : 0);
        }

        // Render only the item image, never disable the entire furnace slot object.
        private static void RenderSlot(Image icon, TMP_Text text, int id, int amount)
        {
            var d = ItemDatabase.Instance != null ? ItemDatabase.Instance.GetDefinitionById(id) : null;
            if (icon != null) { icon.sprite = d != null ? d.Icon : null; icon.enabled = amount > 0 && icon.sprite != null; icon.preserveAspect = true; }
            if (text != null) text.text = amount > 0 ? amount.ToString() : string.Empty;
        }

        // Support inventory drag-drop handlers without introducing a second inventory manager.
        public bool InsertOreFromSlot(int slotIndex, int amount) => furnace != null && furnace.TryInsertOreFromSlot(slotIndex, amount);

        // Support inventory drag-drop handlers for the fuel slot.
        public bool InsertFuelFromSlot(int slotIndex, int amount) => furnace != null && furnace.TryInsertFuelFromSlot(slotIndex, amount);

        // Collect finished products with one click on the output slot; no Start or Refund buttons.
        public void TakeAllOutput() { if (furnace != null) furnace.TakeOutput(); }

        // Close the panel through UIManager so cursor and in-game hotbar are restored together.
        public void ClosePanel()
        {
            if (UIManager.Instance != null) UIManager.Instance.CloseFurnace();
            else gameObject.SetActive(false);
        }
    }
}
