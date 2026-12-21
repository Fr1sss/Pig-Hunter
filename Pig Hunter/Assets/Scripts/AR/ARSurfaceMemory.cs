using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

namespace PigHunter.AR
{

    [RequireComponent(typeof(ARAnchorManager))]
    public sealed class ARSurfaceMemory : MonoBehaviour
    {
        private readonly Dictionary<GameObject, ARAnchor> saved = new Dictionary<GameObject, ARAnchor>(); // пара зона и якорь
        private ARAnchorManager anchors;

        private void Awake() { anchors = GetComponent<ARAnchorManager>(); }

        public async Awaitable<bool> Remember(GameObject surface)
        {
            if (surface == null || anchors == null || anchors.subsystem == null) return false;
            Vector3 centre = surface.transform.position;
            surface.transform.SetParent(transform, true);  // меняем родителя зоны с сохранением мирового положения, поворота и размера
            try
            {
                var result = await anchors.TryAddAnchorAsync(new Pose(centre, surface.transform.rotation)); // await приостанавливает Remember при попытке создания якоря
                if (!result.status.IsSuccess() || result.value == null) return false;
                if (this == null || surface == null) // проверка на наличие: таких же экземпляров или зон
                {
                    RemoveAnchor(result.value);
                    return false;
                }
                surface.transform.SetParent(result.value.transform, true); // делаем якорь родителем зоны с сохранением положения в мире
                saved[surface] = result.value; // сохр. связь между зоной и якорем по ключу surface
                return true;
            }
            catch (System.Exception exception)
            {
                Debug.LogWarning("не удалось создать якорь" + exception.Message);
                return false;
            }
        }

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
            if (anchor != null && anchors != null && anchors.isActiveAndEnabled && anchors.subsystem != null)
                anchors.TryRemoveAnchor(anchor);
        }
    }
}
