using UnityEngine;

namespace MilkShake
{
    [CreateAssetMenu(fileName = "New Shake Preset", menuName = "MilkShake/Shake Preset")]
    public class ShakePreset : ScriptableObject
    {
        public float Strength = 1f;
        public float Roughness = 1f;
        public float FadeIn = 0.1f;
        public float FadeOut = 0.5f;
    }

    public class ShakeInstance
    {
        public float StrengthScale { get; set; } = 1f;
        public float RoughnessScale { get; set; } = 1f;
    }

    public class Shaker : MonoBehaviour
    {
        public ShakeInstance Shake(ShakePreset preset)
        {
            return new ShakeInstance();
        }
    }
}