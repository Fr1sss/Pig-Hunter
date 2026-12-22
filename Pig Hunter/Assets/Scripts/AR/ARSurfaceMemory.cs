using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace PigHunter.AR
{
    public sealed class ARSurfaceMemory : MonoBehaviour
    {
        private readonly Dictionary<GameObject, ARAnchor> saved = new Dictionary<GameObject, ARAnchor>(); // пара зона и якорь
        private ARAnchorManager anchors;

        // получает менеджер якорей
        private void Awake() { anchors = GetComponent<ARAnchorManager>(); }

        // создаёт якорь для зоны
        public async Awaitable<bool> Remember(GameObject surface)
        {
            if (anchors.subsystem == null) return false;
            var pose = new Pose(surface.transform.position, surface.transform.rotation);
            var result = await anchors.TryAddAnchorAsync(pose);
            if (!result.status.IsSuccess()) return false;

            // Пока создавался якорь, зону или сам компонент могли удалить.
            if (this == null || surface == null)
            {
                RemoveAnchor(result.value);
                return false;
            }
            surface.transform.SetParent(result.value.transform, true); // сохраняем положение зоны в мире
            saved[surface] = result.value;
            return true;
        }

        // освобождает якорь зоны
        public void Forget(GameObject surface)
        {
            if (surface == null) return;
            if (saved.TryGetValue(surface, out ARAnchor anchor))
            {
                saved.Remove(surface);
                RemoveAnchor(anchor);
            }
            Destroy(surface);
        }

        // проверяет отслеживание зоны
        public bool IsTracked(GameObject surface)
        {
            return surface != null && saved.TryGetValue(surface, out ARAnchor anchor) && anchor != null
                && anchor.trackingState == TrackingState.Tracking;
        }
      
        // удаляет якорь
        private void RemoveAnchor(ARAnchor anchor)
        {
            if (anchor != null && anchors != null && anchors.isActiveAndEnabled)
                anchors.TryRemoveAnchor(anchor);
        }
    }
}
