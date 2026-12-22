using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace PigHunter.AR
{

    [RequireComponent(typeof(ARAnchorManager))]
    public sealed class ARSurfaceMemory : MonoBehaviour
    {
        private readonly Dictionary<GameObject, ARAnchor> saved = new Dictionary<GameObject, ARAnchor>(); // пара зона и якорь
        private ARAnchorManager anchors;

        // получает менеджер якорей
        private void Awake() { anchors = GetComponent<ARAnchorManager>(); }

        // создаёт якорь для зоны
        public async Awaitable<bool> Remember(GameObject surface)
        {
            if (surface == null || anchors == null || anchors.subsystem == null) return false;
            Vector3 centre = surface.transform.position;
            surface.transform.SetParent(transform, true);  // меняем родителя зоны с сохранением мирового положения, поворота и размера
            try
            {
                var result = await anchors.TryAddAnchorAsync(new Pose(centre, surface.transform.rotation)); // await приостанавливает Remember при попытке создания якоря
                if (!result.status.IsSuccess() || result.value == null) return false;
                if (this == null || surface == null) // проверка на сохранность: компонента и зоны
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
            if (anchor != null && anchors != null && anchors.isActiveAndEnabled && anchors.subsystem != null)
                anchors.TryRemoveAnchor(anchor);
        }
    }
}
