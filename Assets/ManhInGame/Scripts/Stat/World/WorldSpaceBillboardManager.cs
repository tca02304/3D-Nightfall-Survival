using System.Collections.Generic;
using UnityEngine;

namespace Nightfall.Stats
{
    public interface IWorldSpaceBillboard
    {
        Transform BillboardTransform { get; }
        bool LockYRotationOnly { get; }
        bool IsBillboardActive { get; }
        void OnBillboardUpdated(Camera cam);
    }

    // Centralized single-LateUpdate manager that faces all active World Space Health Bars toward the player camera.
    [DefaultExecutionOrder(950)]
    public sealed class WorldSpaceBillboardManager : MonoBehaviour
    {
        private static WorldSpaceBillboardManager instance;
        private readonly List<IWorldSpaceBillboard> entries = new List<IWorldSpaceBillboard>(64);
        private readonly HashSet<IWorldSpaceBillboard> entrySet = new HashSet<IWorldSpaceBillboard>();
        private Camera cachedCamera;

        public static WorldSpaceBillboardManager EnsureInstance()
        {
            if (instance != null) return instance;
            var go = new GameObject("WorldSpaceBillboardManager");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<WorldSpaceBillboardManager>();
            return instance;
        }

        public static void Register(IWorldSpaceBillboard target)
        {
            if (target == null) return;
            var mgr = EnsureInstance();
            if (mgr.entrySet.Add(target))
                mgr.entries.Add(target);
        }

        public static void Unregister(IWorldSpaceBillboard target)
        {
            if (target == null || instance == null) return;
            if (instance.entrySet.Remove(target))
                instance.entries.Remove(target);
        }

        public static Camera GetActiveCamera()
        {
            var mgr = instance != null ? instance : EnsureInstance();
            return mgr.ResolveCamera();
        }

        private Camera ResolveCamera()
        {
            if (cachedCamera != null && cachedCamera.isActiveAndEnabled) return cachedCamera;
            cachedCamera = Camera.main;
            if (cachedCamera != null && cachedCamera.isActiveAndEnabled) return cachedCamera;

            var cams = Camera.allCameras;
            for (int i = 0; i < cams.Length; i++)
            {
                var c = cams[i];
                if (c != null && c.isActiveAndEnabled && c.CompareTag("MainCamera"))
                {
                    cachedCamera = c;
                    return cachedCamera;
                }
            }
            return cachedCamera;
        }

        private void LateUpdate()
        {
            if (entries.Count == 0) return;

            Camera cam = ResolveCamera();
            if (cam == null) return;

            Quaternion fullRot = cam.transform.rotation;
            Vector3 flatForward = cam.transform.forward;
            flatForward.y = 0f;
            bool hasFlat = flatForward.sqrMagnitude > 0.0001f;
            Quaternion yOnlyRot = hasFlat ? Quaternion.LookRotation(flatForward.normalized, Vector3.up) : fullRot;

            for (int i = entries.Count - 1; i >= 0; i--)
            {
                var entry = entries[i];
                if (entry == null || (entry is UnityEngine.Object uo && uo == null))
                {
                    entrySet.Remove(entry);
                    entries.RemoveAt(i);
                    continue;
                }

                if (!entry.IsBillboardActive) continue;
                Transform t = entry.BillboardTransform;
                if (t == null || !t.gameObject.activeInHierarchy) continue;

                // Direct world-space rotation assignment guarantees upright orientation,
                // unaffected by parent Enemy/Tree/Rock rotation and never flipped upside down.
                t.rotation = entry.LockYRotationOnly ? yOnlyRot : fullRot;
                entry.OnBillboardUpdated(cam);
            }
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
            entries.Clear();
            entrySet.Clear();
        }
    }
}
