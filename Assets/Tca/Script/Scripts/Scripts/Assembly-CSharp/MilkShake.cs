using UnityEngine;

namespace MilkShake
{
    //[CreateAssetMenu(fileName = "New Shake Preset", menuName = "MilkShake/Shake Preset")]
    //public class ShakePreset : ScriptableObject
    //{
    //    public float Strength = 1f;
    //    public float Roughness = 1f;
    //    public float FadeIn = 0.1f;
    //    public float FadeOut = 0.5f;
    //}

    //public class ShakeInstance
    //{
    //    public float StrengthScale { get; set; } = 1f;
    //    public float RoughnessScale { get; set; } = 1f;
    //}


    //public class Shaker : MonoBehaviour
    //{
    //    public ShakeInstance Shake(ShakePreset preset)
    //    {
    //        return new ShakeInstance();
    //    }
    //}

    [CreateAssetMenu(fileName = "New Shake Preset", menuName = "MilkShake/Shake Preset")]
    public class ShakePreset : ScriptableObject, IShakeParameters
    {
        [Header("Shake Type")]
        [SerializeField]
        private ShakeType shakeType;

        [Header("Shake Strength")]
        [SerializeField]
        private float strength;

        [SerializeField]
        private float roughness;

        [Header("Fade")]
        [SerializeField]
        private float fadeIn;

        [SerializeField]
        private float fadeOut;

        [Header("Shake Influence")]
        [SerializeField]
        private Vector3 positionInfluence;

        [SerializeField]
        private Vector3 rotationInfluence;

        public ShakeType ShakeType
        {
            get
            {
                return shakeType;
            }
            set
            {
                shakeType = value;
            }
        }

        public float Strength
        {
            get
            {
                return strength;
            }
            set
            {
                strength = value;
            }
        }

        public float Roughness
        {
            get
            {
                return roughness;
            }
            set
            {
                roughness = value;
            }
        }

        public float FadeIn
        {
            get
            {
                return fadeIn;
            }
            set
            {
                fadeIn = value;
            }
        }

        public float FadeOut
        {
            get
            {
                return fadeOut;
            }
            set
            {
                fadeOut = value;
            }
        }

        public Vector3 PositionInfluence
        {
            get
            {
                return positionInfluence;
            }
            set
            {
                positionInfluence = value;
            }
        }

        public Vector3 RotationInfluence
        {
            get
            {
                return rotationInfluence;
            }
            set
            {
                rotationInfluence = value;
            }
        }
    }


}