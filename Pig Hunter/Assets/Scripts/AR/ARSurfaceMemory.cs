using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

namespace PigHunter.AR
{
    // Keeps saved geometry independent of ARCore plane merging and boundary updates.
    [RequireComponent(typeof(ARAnchorManager))]
    public sealed class ARSurfaceMemory : MonoBehaviour
    {
        private readonly Dictionary<GameObject, ARAnchor> saved = new Dictionary<GameObject, ARAnchor>();
        private ARAnchorManager anchors;

        private void Awake() { anchors = GetComponent<ARAnchorManager>(); }

        public async Awaitable<bool> Remember(GameObject surface)
        {
            if (surface == null || anchors == null || anchors.subsystem == null) return false;
            var line = surface.GetComponent<LineRenderer>();
            Vector3 centre = Vector3.zero;
            for (int i = 0; i < line.positionCount; i++)
                centre += surface.transform.TransformPoint(line.GetPosition(i));
            centre /= Mathf.Max(1, line.positionCount);
            // Detach before awaiting: the original plane can disappear during the request.
            surface.transform.SetParent(transform, true);
            try
            {
                var result = await anchors.TryAddAnchorAsync(new Pose(centre, surface.transform.rotation));
                if (!result.status.IsSuccess() || result.value == null) return false;
                if (this == null || surface == null)
                {
                    RemoveAnchor(result.value);
                    return false;
                }
                surface.transform.SetParent(result.value.transform, true);
                saved[surface] = result.value;
                Debug.Log("Pig Hunter: surface anchored, " + result.value.trackableId);
                return true;
            }
            catch (System.Exception exception)
            {
                Debug.LogWarning("Pig Hunter: surface anchor could not be created: " + exception.Message);
                return false;
            }
        }

        public void Forget(GameObject surface)
        {
            if (surface == null) return;
            if (saved.TryGetValue(surface, out ARAnchor anchor))
            {
                surface.transform.SetParent(transform, true);
                saved.Remove(surface);
                RemoveAnchor(anchor);
            }
            Destroy(surface);
        }

        public bool IsTracked(GameObject surface)
        {
            return surface != null && saved.TryGetValue(surface, out ARAnchor anchor) && anchor != null
                && anchor.trackingState == UnityEngine.XR.ARSubsystems.TrackingState.Tracking;
        }

        private void OnDestroy()
        {
            var oldAnchors = new List<ARAnchor>(saved.Values);
            saved.Clear();
            foreach (var anchor in oldAnchors) RemoveAnchor(anchor);
        }

        private void RemoveAnchor(ARAnchor anchor)
        {
            // During scene teardown the manager can already be disabled.
            if (anchor != null && anchors != null && anchors.isActiveAndEnabled && anchors.subsystem != null)
                anchors.TryRemoveAnchor(anchor);
        }
    }
}
