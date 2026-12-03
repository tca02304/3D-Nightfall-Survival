using UnityEngine;

namespace Nightfall.Stats
{
    [DisallowMultipleComponent]
    public sealed class PowerupRarityVisual : MonoBehaviour
    {
        [Header("World drop presentation")]
        [SerializeField] private Transform visualRoot;
        [SerializeField, Min(0f)] private float hoverHeight = 0.12f;
        [SerializeField, Min(0f)] private float hoverFrequency = 1.8f;
        [SerializeField] private float spinDegreesPerSecond = 65f;
        [SerializeField, Range(0f, 0.08f)] private float outlineThickness = 0.028f;
        [SerializeField, Min(0.1f)] private float auraRadius = 0.42f;

        private Transform aura;
        private LineRenderer auraLine;
        private Transform outlineParent;
        private SpriteRenderer mainSprite;
        private SpriteRenderer[] outlineSprites;
        private Vector3 visualRestPosition;
        private Quaternion visualRestRotation;
        private bool visualIs3D;
        private Color rarityColor = Color.white;
        private Material auraMaterial;
        private float visualPhase;

        // Bind to a powerup definition and create a colored ring plus eight sprite-outline segments.
        public void Configure(PowerupDefinitionSO definition)
        {
            if (definition == null) return;
            rarityColor = GetRarityColor(definition.Rarity);
            visualRoot = FindVisualRoot();
            if (visualRoot != null)
            {
                visualRestPosition = visualRoot.localPosition;
                visualRestRotation = visualRoot.localRotation;
                visualIs3D = visualRoot.GetComponentInChildren<MeshRenderer>(true) != null ||
                           visualRoot.GetComponentInChildren<SkinnedMeshRenderer>(true) != null;
            }
            mainSprite = visualRoot != null ? visualRoot.GetComponentInChildren<SpriteRenderer>(true) : null;
            BuildOutline();
            BuildAura();
        }

        // Find only a visual child and never move the pickup collider or Rigidbody.
        private Transform FindVisualRoot()
        {
            if (visualRoot != null) return visualRoot;
            Transform t = transform.Find("Visual");
            if (t != null) return t;
            t = transform.Find("Icon");
            if (t != null) return t;
            SpriteRenderer sprite = GetComponentInChildren<SpriteRenderer>(true);
            return sprite != null && sprite.transform != transform ? sprite.transform : null;
        }

        // Build a world-space aura that works for sprite and mesh powerup prefabs.
        private void BuildAura()
        {
            if (aura == null)
            {
                GameObject obj = new GameObject("RarityAura");
                aura = obj.transform;
                aura.SetParent(transform, false);
                aura.localPosition = new Vector3(0f, 0.05f, 0f);
                auraLine = obj.AddComponent<LineRenderer>();
                auraLine.useWorldSpace = false;
                auraLine.loop = true;
                auraLine.positionCount = 48;
                auraLine.widthMultiplier = 0.035f;
                auraLine.numCornerVertices = 2;
                Shader shader = Shader.Find("Sprites/Default");
                if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader != null) { auraMaterial = new Material(shader); auraLine.sharedMaterial = auraMaterial; }
                for (int i = 0; i < 48; i++)
                {
                    float angle = i * Mathf.PI * 2f / 48f;
                    auraLine.SetPosition(i, new Vector3(Mathf.Cos(angle) * auraRadius, 0f, Mathf.Sin(angle) * auraRadius));
                }
            }
            auraLine.startColor = rarityColor;
            auraLine.endColor = rarityColor;
        }

        // Add a true colored icon silhouette rather than a rectangular UI frame.
        private void BuildOutline()
        {
            if (mainSprite == null || mainSprite.sprite == null) return;
            if (outlineParent == null)
            {
                GameObject obj = new GameObject("RarityOutline");
                outlineParent = obj.transform;
                outlineParent.SetParent(mainSprite.transform, false);
                outlineSprites = new SpriteRenderer[8];
                for (int i = 0; i < outlineSprites.Length; i++)
                {
                    GameObject child = new GameObject("Edge_" + i);
                    child.transform.SetParent(outlineParent, false);
                    outlineSprites[i] = child.AddComponent<SpriteRenderer>();
                }
            }
            for (int i = 0; i < outlineSprites.Length; i++)
            {
                float a = i * Mathf.PI * 2f / outlineSprites.Length;
                var r = outlineSprites[i];
                r.transform.localPosition = new Vector3(Mathf.Cos(a) * outlineThickness, Mathf.Sin(a) * outlineThickness, 0.001f);
                r.sprite = mainSprite.sprite;
                r.color = rarityColor;
                r.sortingLayerID = mainSprite.sortingLayerID;
                r.sortingOrder = mainSprite.sortingOrder - 1;
                r.flipX = mainSprite.flipX;
                r.flipY = mainSprite.flipY;
            }
        }

        // Animate only presentation transforms so trigger detection remains stable.
        private void LateUpdate()
        {
            visualPhase += Time.deltaTime;
            if (visualRoot != null)
            {
                visualRoot.localPosition = visualRestPosition + Vector3.up * (Mathf.Sin(visualPhase * hoverFrequency * 2f * Mathf.PI) * hoverHeight);
                if (visualIs3D)
                    visualRoot.localRotation = visualRestRotation * Quaternion.Euler(0f, visualPhase * spinDegreesPerSecond, 0f);
            }
            if (aura != null)
            {
                aura.Rotate(Vector3.up, spinDegreesPerSecond * Time.deltaTime, Space.Self);
                aura.localPosition = new Vector3(0f, 0.05f + Mathf.Sin(visualPhase * hoverFrequency * 2f * Mathf.PI) * 0.03f, 0f);
            }
        }

        // Return three rarity colors shared by all spawned powerup visuals.
        private static Color GetRarityColor(PowerupRarity rarity)
        {
            switch (rarity)
            {
                case PowerupRarity.Rare: return new Color(0.23f, 0.58f, 1f);
                case PowerupRarity.Legendary: return new Color(1f, 0.74f, 0.16f);
                default: return new Color(0.92f, 0.95f, 1f);
            }
        }

        // Release the per-object material produced by the aura line.
        private void OnDestroy()
        {
            if (auraMaterial != null) Destroy(auraMaterial);
        }
    }
}
