using System;
using UnityEngine;

namespace Nightfall.Multiplayer
{
    /// <summary>
    /// Curated 10-color survival palette for Player customization in Multiplayer Lobby & GamePlay.
    /// Applies colors cleanly to the character's BodyMaterial on SkinnedMeshRenderer ("Cube")
    /// without mutating shared material assets, and persists local selection via PlayerPrefs.
    /// </summary>
    public static class PlayerColorCustomization
    {
        public const string ColorPrefKey = "Nightfall_PlayerColorIndex";

        public static readonly Color[] Palette =
        {
            new Color(0.88f, 0.70f, 0.54f, 1f), // 0: Warm Sand (Default)
            new Color(0.86f, 0.28f, 0.28f, 1f), // 1: Crimson Red
            new Color(0.24f, 0.52f, 0.94f, 1f), // 2: Ocean Blue
            new Color(0.22f, 0.72f, 0.44f, 1f), // 3: Emerald Green
            new Color(0.95f, 0.72f, 0.18f, 1f), // 4: Sun Gold
            new Color(0.58f, 0.36f, 0.92f, 1f), // 5: Royal Purple
            new Color(0.94f, 0.47f, 0.18f, 1f), // 6: Sunset Orange
            new Color(0.92f, 0.37f, 0.62f, 1f), // 7: Rose Pink
            new Color(0.18f, 0.78f, 0.84f, 1f), // 8: Sky Cyan
            new Color(0.30f, 0.34f, 0.42f, 1f), // 9: Obsidian Slate
        };

        public static readonly string[] PaletteNames =
        {
            "Sand", "Crimson", "Ocean", "Emerald", "Gold",
            "Purple", "Orange", "Rose", "Cyan", "Slate"
        };

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        public static int Count => Palette.Length;

        public static int ClampIndex(int index)
        {
            if (Palette.Length == 0) return 0;
            return ((index % Palette.Length) + Palette.Length) % Palette.Length;
        }

        public static Color GetColor(int index) => Palette[ClampIndex(index)];

        public static string GetColorName(int index) => PaletteNames[ClampIndex(index)];

        public static int GetSavedColorIndex()
        {
            return ClampIndex(PlayerPrefs.GetInt(ColorPrefKey, 0));
        }

        public static void SaveColorIndex(int index)
        {
            PlayerPrefs.SetInt(ColorPrefKey, ClampIndex(index));
        }

        /// <summary>
        /// Applies the chosen palette color to the character's BodyMaterial on its main SkinnedMeshRenderer ("Cube").
        /// Uses MaterialPropertyBlock or per-instance material so other players and project assets are never affected.
        /// </summary>
        public static bool ApplyColorToCharacter(GameObject characterRoot, int colorIndex)
        {
            if (characterRoot == null) return false;
            Color targetColor = GetColor(colorIndex);

            SkinnedMeshRenderer bodySmr = null;
            foreach (var smr in characterRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr != null && string.Equals(smr.name, "Cube", StringComparison.OrdinalIgnoreCase))
                {
                    bodySmr = smr;
                    break;
                }
            }
            if (bodySmr == null)
                bodySmr = characterRoot.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (bodySmr == null) return false;

            Material[] mats = Application.isPlaying ? bodySmr.materials : bodySmr.sharedMaterials;
            if (mats == null || mats.Length == 0) return false;

            int bodySlot = -1;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] != null && mats[i].name.IndexOf("BodyMaterial", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    bodySlot = i;
                    break;
                }
            }
            if (bodySlot < 0)
                bodySlot = mats.Length >= 2 ? 1 : 0;

            Material targetMat = mats[bodySlot];
            if (targetMat == null) return false;

            if (Application.isPlaying)
            {
                if (targetMat.HasProperty(BaseColorId)) targetMat.SetColor(BaseColorId, targetColor);
                if (targetMat.HasProperty(ColorId)) targetMat.SetColor(ColorId, targetColor);
                bodySmr.materials = mats;
            }
            else
            {
                var block = new MaterialPropertyBlock();
                bodySmr.GetPropertyBlock(block, bodySlot);
                block.SetColor(BaseColorId, targetColor);
                block.SetColor(ColorId, targetColor);
                bodySmr.SetPropertyBlock(block, bodySlot);
            }

            return true;
        }
    }
}
