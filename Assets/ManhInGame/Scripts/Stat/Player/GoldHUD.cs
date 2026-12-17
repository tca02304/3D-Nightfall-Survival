using TMPro;
using UnityEngine;

namespace Nightfall.Stats
{
    public sealed class GoldHUD : MonoBehaviour
    {
        [SerializeField] private GoldWallet wallet;
        [SerializeField] private TMP_Text label;

        private bool subscribed;

        // Find the wallet from the Player hierarchy and refresh when HUD becomes visible.
        private void OnEnable()
        {
            if (wallet == null) wallet = GetComponentInParent<GoldWallet>();
            if (label == null) label = GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.text = "0";
            Connect();
        }

        // Retry once per frame until the asynchronously spawned Player supplies its wallet.
        private void Update() { if (wallet == null) subscribed = false; if (!subscribed) Connect(); }

        public void BindOwner(GoldWallet localWallet)
        {
            if (wallet != null && subscribed) wallet.GoldChanged -= Render;
            subscribed = false;
            wallet = localWallet;
            Connect();
        }

        // Subscribe once to the Player's authoritative wallet and paint the initial balance.
        private void Connect()
        {
            if (wallet == null || !Nightfall.Multiplayer.NetworkPlayerAuthorityBridge.IsObjectLocalAuthority(wallet))
                wallet = Nightfall.Multiplayer.NetworkPlayerAuthorityBridge.ResolveLocalPlayerComponent<GoldWallet>(this);
            if (wallet == null || subscribed) return;
            wallet.GoldChanged += Render;
            subscribed = true;
            Render(wallet.CurrentGold);
        }

        // Release the HUD subscription when disabled.
        private void OnDisable()
        {
            if (wallet != null && subscribed) wallet.GoldChanged -= Render;
            subscribed = false;
        }

        // Display the current wallet, never a second copy of gold state.
        private void Render(int amount) { if (label != null) label.text = amount.ToString("N0"); }
    }
}
