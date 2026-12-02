using TMPro;
using UnityEngine;

namespace Nightfall.Stats
{
    public sealed class PlayerDerivedStatsHUD : MonoBehaviour
    {
        [SerializeField] private PlayerStatProvider provider;
        [SerializeField] private GoldWallet wallet;
        [SerializeField] private TMP_Text output;
        private bool subscribed;

        // Locate and subscribe to the existing Player instance when the HUD is enabled.
        private void OnEnable() => Connect();

        // Reconnect if the world dynamically instantiates Player after the UI.
        private void Update()
        {
            if (!subscribed) Connect();
        }

        // Detach old runtime event handlers during scene transitions and UI shutdown.
        private void OnDisable()
        {
            if (provider != null) provider.StatsChanged -= Render;
            if (wallet != null) wallet.GoldChanged -= OnGoldChanged;
            subscribed = false;
        }

        // Bind only once and redraw final effective stats, not raw item data.
        private void Connect()
        {
            if (provider == null) provider = GetComponentInParent<PlayerStatProvider>() ?? FindFirstObjectByType<PlayerStatProvider>();
            if (wallet == null) wallet = GetComponentInParent<GoldWallet>() ?? FindFirstObjectByType<GoldWallet>();
            if (output == null) output = GetComponent<TMP_Text>();
            if (subscribed || provider == null || wallet == null || output == null) return;
            subscribed = true;
            provider.StatsChanged += Render;
            wallet.GoldChanged += OnGoldChanged;
            Render();
        }

        // Refresh the view when gold changes without storing a duplicate wallet balance.
        private void OnGoldChanged(int _) => Render();

        // Present the core calculated combat and movement values for verification and later HUD design.
        public void Render()
        {
            if (provider == null || wallet == null || output == null) return;
            output.text = $"ATK {provider.GetStat(StatType.Attack):0.#}  DEF {provider.GetStat(StatType.Defense):0.#}\n" +
                          $"ASPD {provider.GetStat(StatType.AttackSpeed):0.##}  MOVE {provider.GetStat(StatType.MoveSpeed):0.##}\n" +
                          $"CRIT {provider.GetStat(StatType.CriticalChance):P0}  GOLD {wallet.CurrentGold:N0}";
        }
    }
}
