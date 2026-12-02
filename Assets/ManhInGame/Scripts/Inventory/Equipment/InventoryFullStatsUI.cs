using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Nightfall.Stats;
using DucThanh;

// Reuses current StatRow_* labels; additional rows are cloned from the existing design.
public sealed class InventoryFullStatsUI : MonoBehaviour
{
    private PlayerStatProvider provider;
    private PlayerStats health;
    private GoldWallet wallet;
    private readonly Dictionary<string, TMP_Text> values = new Dictionary<string, TMP_Text>();
    private float next;
    private static readonly string[] keys = { "HP", "Shield", "Armor", "Attack", "Speed", "Stamina", "Hunger", "Critical", "CritDamage", "AttackSpeed", "MaxHit", "Jump", "ExtraJumps", "LifeSteal", "HealthRegen", "StaminaRegen", "StaminaCost", "HungerDrain", "Mining", "ResourceDamage", "Loot", "Range", "Knockback", "Lightning", "LightningDamage", "Chunky", "ChunkyDamage", "Gold" };
    private void OnEnable() { next = 0; Cache(); }
    private void Cache()
    {
        if (values.Count > 0) return;
        Transform template = transform.Find("StatRow_HP");
        if (template == null) { Debug.LogWarning("[Inventory Stats] Missing StatRow_HP template", this); return; }
        var originalLayout = GetComponent<LayoutGroup>(); if (originalLayout != null) originalLayout.enabled = false;
        var scroll = gameObject.GetComponent<ScrollRect>() ?? gameObject.AddComponent<ScrollRect>();
        var viewportGO = new GameObject("StatsViewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
        viewportGO.transform.SetParent(transform, false);
        var viewport = (RectTransform)viewportGO.transform; viewport.anchorMin = Vector2.zero; viewport.anchorMax = Vector2.one; viewport.offsetMin = viewport.offsetMax = Vector2.zero;
        viewportGO.GetComponent<Image>().color = new Color(0, 0, 0, 0.01f);
        var contentGO = new GameObject("StatsContent", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        contentGO.transform.SetParent(viewport, false);
        var content = (RectTransform)contentGO.transform; content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(.5f, 1); content.anchoredPosition = Vector2.zero; content.sizeDelta = Vector2.zero;
        var layout = contentGO.GetComponent<VerticalLayoutGroup>(); layout.spacing = 2; layout.childControlHeight = true; layout.childControlWidth = true; layout.childForceExpandHeight = false; layout.childForceExpandWidth = true;
        contentGO.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.viewport = viewport; scroll.content = content; scroll.horizontal = false; scroll.vertical = true; scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 24;

        foreach (string key in keys)
        {
            Transform row = transform.Find("StatRow_" + key);
            if (row == null && template != null)
            {
                row = Instantiate(template.gameObject, content).transform;
                row.name = "StatRow_" + key;
                var label = row.Find("LabelText"); if (label != null && label.TryGetComponent<TMP_Text>(out var t)) t.text = key;
            }
            if (row == null) continue;
            row.SetParent(content, false);
            var element = row.GetComponent<LayoutElement>() ?? row.gameObject.AddComponent<LayoutElement>(); element.minHeight = element.preferredHeight = 32;
            foreach (var text in row.GetComponentsInChildren<TMP_Text>(true)) { text.enableAutoSizing = true; text.fontSizeMin = 10; text.fontSizeMax = 22; }
            var value = row.Find("ValueText");
            if (value != null && value.TryGetComponent<TMP_Text>(out var tmp)) values[key] = tmp;
        }
    }
    private void Update()
    {
        if (Time.unscaledTime < next) return; next = Time.unscaledTime + .2f;
        if (provider == null) { provider = FindFirstObjectByType<PlayerStatProvider>(); if (provider != null) { health = provider.GetComponent<PlayerStats>(); wallet = provider.GetComponent<GoldWallet>(); } }
        if (provider == null) return;
        float S(StatType t) => provider.GetStat(t);
        string N(StatType t) => S(t).ToString("0.##");
        string P(StatType t) => S(t).ToString("P0");
        Set("HP", health == null ? N(StatType.MaxHealth) : $"{health.CurrentHealth:0}/{health.MaxHealth:0}");
        Set("Shield", health == null ? N(StatType.MaxShield) : $"{health.CurrentShield:0}/{health.MaxShield:0}");
        Set("Armor", Mathf.Clamp(S(StatType.Defense), 0, 95).ToString("0.#") + "%");
        Set("Attack", N(StatType.Attack)); Set("Speed", N(StatType.MoveSpeed) + "x");
        Set("Stamina", health == null ? N(StatType.MaxStamina) : $"{health.CurrentStamina:0}/{health.MaxStamina:0}");
        Set("Hunger", health == null ? N(StatType.MaxHunger) : $"{health.CurrentHunger:0}/{health.MaxHunger:0}");
        Set("Critical", P(StatType.CriticalChance)); Set("CritDamage", N(StatType.CriticalDamage) + "x"); Set("AttackSpeed", N(StatType.AttackSpeed) + "x");
        float max = S(StatType.Attack) * (S(StatType.CriticalChance) > 0 ? S(StatType.CriticalDamage) : 1f);
        if (S(StatType.LightningChance) > 0) max += S(StatType.Attack) * S(StatType.LightningDamageMultiplier);
        if (S(StatType.ChunkyChance) > 0) max += S(StatType.Attack) * S(StatType.ChunkyDamageMultiplier);
        Set("MaxHit", max.ToString("0.#")); Set("Jump", N(StatType.JumpPower) + "x"); Set("ExtraJumps", N(StatType.ExtraJumps));
        Set("LifeSteal", P(StatType.LifeSteal)); Set("HealthRegen", N(StatType.HealthRegen) + "/s"); Set("StaminaRegen", N(StatType.StaminaRegen) + "/s");
        Set("StaminaCost", P(StatType.StaminaCostMultiplier)); Set("HungerDrain", P(StatType.HungerDrainMultiplier));
        Set("Mining", N(StatType.MiningPower)); Set("ResourceDamage", N(StatType.ResourceDamageMultiplier) + "x"); Set("Loot", N(StatType.LootMultiplier) + "x");
        Set("Range", N(StatType.AttackRange)); Set("Knockback", P(StatType.KnockbackChance)); Set("Lightning", P(StatType.LightningChance));
        Set("LightningDamage", P(StatType.LightningDamageMultiplier)); Set("Chunky", P(StatType.ChunkyChance)); Set("ChunkyDamage", N(StatType.ChunkyDamageMultiplier) + "x"); Set("Gold", wallet == null ? "-" : wallet.CurrentGold.ToString());
    }
    private void Set(string key, string text) { if (values.TryGetValue(key, out var tmp) && tmp != null) tmp.text = text; }
}
