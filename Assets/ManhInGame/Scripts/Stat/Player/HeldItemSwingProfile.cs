using System;
using UnityEngine;
namespace Nightfall.Stats
{
    [Serializable]
    public sealed class HeldItemSwingProfile
    {
        public string itemCode;
        public bool enabled = true;
        [Min(.05f)] public float duration = .28f;
        public bool scaleWithAttackSpeed = true;
        [Tooltip("Pivot offset in the camera socket's resting local axes.")]
        public Vector3 pivot;
        public Vector3 position = new Vector3(-.10f, -.10f, .06f);
        public Vector3 euler = new Vector3(25, 55, 25);
        public AnimationCurve translationCurve = DefaultCurve();
        public AnimationCurve rotationCurve = DefaultCurve();
        // Fast strike, short impact hold, slower recovery. All times are normalized.
        public static AnimationCurve DefaultCurve() => new AnimationCurve(
            new Keyframe(0, 0, 0, 0), new Keyframe(.16f, -.12f, 0, 0),
            new Keyframe(.43f, 1, 0, 0), new Keyframe(.59f, 1, 0, 0),
            new Keyframe(1, 0, 0, 0));
        public static AnimationCurve LightCurve() => new AnimationCurve(
            new Keyframe(0, 0, 0, 0), new Keyframe(.4f, 1, 0, 0), new Keyframe(1, 0, 0, 0));
        public static bool IsOldDefault(AnimationCurve c)
        {
            if (c == null || c.length != 3) return false;
            var k = c.keys;
            return Mathf.Abs(k[0].time) < .001f && Mathf.Abs(k[0].value) < .001f &&
                Mathf.Abs(k[1].time - .5f) < .001f && Mathf.Abs(k[1].value - 1) < .001f &&
                Mathf.Abs(k[2].time - 1) < .001f && Mathf.Abs(k[2].value) < .001f &&
                Mathf.Abs(k[0].outTangent - 3.14f) < .01f && Mathf.Abs(k[2].inTangent + 3.14f) < .01f;
        }
    }
}
