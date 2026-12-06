using UnityEngine;
namespace Nightfall.Stats
{
    public sealed class PlayerPowerupHUDBinder : MonoBehaviour
    {
        private bool bound;
        private float next;
        private void Update()
        {
            if (bound || Time.unscaledTime < next) return;
            next = Time.unscaledTime + 1f;
            foreach (var t in GetComponentsInChildren<RectTransform>(true))
                if ((t.name == "PowerupGrid" || t.name == "PowerupsGrid")) { Attach(t); return; }
            foreach (var t in FindObjectsByType<RectTransform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if ((t.name == "PowerupGrid" || t.name == "PowerupsGrid")) { Attach(t); return; }
        }
        private void Attach(RectTransform t)
        {
            if (t.GetComponent<PowerupGridHUD>() == null) t.gameObject.AddComponent<PowerupGridHUD>();
            if (t.GetComponent<PowerupDrawerUI>() == null) t.gameObject.AddComponent<PowerupDrawerUI>();
            bound = true;
        }
    }
}
