using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace PigHunter.AR
{
    [RequireComponent(typeof(ARRaycastManager), typeof(ARSurfaceMemory), typeof(PigHunt))]
    public sealed class ARSurfaceDrawing : MonoBehaviour
    {
        [SerializeField] private GameObject zonePrefab;
        [SerializeField] private ARSpaceUI spaceUI;
        [SerializeField, Min(1f)] private float maximumDistance = 8f;
        [SerializeField, Min(0.4f)] private float minimumSize = 0.4f;

        private readonly List<ARRaycastHit> hits = new();
        private ARRaycastManager raycasts;
        private ARPlaneManager planes;
        private ARSurfaceMemory memory;
        private GameObject draft, pending, selected;
        private Vector3 first, basePosition;
        private Vector3? dragPoint;
        private bool drawing;
        public PigHunt Hunt { get; private set; }
        public bool CanShowSlingshot => Hunt.Hunting;
        public bool CanUseSlingshot => Hunt.CanShoot && Tracking;
        public bool CanFinishDrawing => drawing || selected != null;
        public bool CanStartHunt => !Hunt.Started && !CanFinishDrawing && pending == null
            && Tracking && Hunt.Zones.Count > 0;
        public string Hint { get; private set; }
        private static bool Tracking => ARSession.state == ARSessionState.SessionTracking;
        public bool OverUI(Vector2 position) => spaceUI.Contains(position);

        private void Awake()
        {
            raycasts = GetComponent<ARRaycastManager>();
            planes = GetComponent<ARPlaneManager>();
            memory = GetComponent<ARSurfaceMemory>();
            Hunt = GetComponent<PigHunt>();
        }

        private void Update()
        {
            var touch = Touchscreen.current?.primaryTouch;
            if (spaceUI.InMenu || Hunt.Started || pending != null || !Tracking || touch == null
                || touch.phase.ReadValue() == TouchPhase.Canceled || MultipleTouches())
            {
                CancelGesture();
                return;
            }
            Vector2 position = touch.position.ReadValue();
            Ray ray = Camera.main.ScreenPointToRay(position);
            if (touch.press.wasPressedThisFrame)
            {
                if (OverUI(position)) return;
                dragPoint = null;
                if (drawing)
                {
                    if (!Surface(position, out first))
                    {
                        Hint = "Выберите горизонтальную поверхность";
                        return;
                    }
                    draft = Instantiate(zonePrefab, first, Quaternion.identity, transform);
                    draft.transform.localScale = new Vector3(minimumSize, 1, minimumSize);
                }
                else
                {
                    bool found = false;
                    foreach (var zone in Hunt.Zones)
                    {
                        if (!memory.IsTracked(zone) ||
                            !zone.GetComponent<BoxCollider>().Raycast(ray, out _, maximumDistance)) continue;
                        if (selected != zone) Select(zone);
                        found = true;
                        break;
                    }
                    if (!found) return;
                }
            }

            if (draft != null)
            {
                var plane = new Plane(Vector3.up, first);
                if (!plane.Raycast(ray, out float distance) || distance > maximumDistance)
                {
                    // У горизонта сохраняем последний доступный размер.
                    if (touch.press.wasReleasedThisFrame) SaveZone();
                    return;
                }
                Vector3 end = ray.GetPoint(distance);
                Vector3 delta = end - first;
                // Второй угол лежит на плоскости первого. Пропуски глубины не отменяют жест.
                float width = Mathf.Max(minimumSize, Mathf.Abs(delta.x));
                float length = Mathf.Max(minimumSize, Mathf.Abs(delta.z));
                draft.transform.position = (first + end) / 2;
                draft.transform.localScale = new Vector3(width, 1, length);
                Hint = $"{width * 100:0} × {length * 100:0} см";
                if (touch.press.wasReleasedThisFrame) SaveZone();
            }
            else if (selected != null && memory.IsTracked(selected) && (touch.press.wasPressedThisFrame || dragPoint.HasValue))
            {
                Transform zone = selected.transform;
                var plane = new Plane(Vector3.up, zone.position);
                if (!touch.press.isPressed || !plane.Raycast(ray, out float distance) || distance > maximumDistance)
                {
                    dragPoint = null;
                    return;
                }
                Vector3 point = ray.GetPoint(distance);
                if (dragPoint.HasValue)
                {
                    Vector3 move = point - dragPoint.Value;
                    if (FloorHeight(zone, zone.position + move) > zone.position.y + 0.02f || Blocked(zone, move))
                    {
                        Hint = "На пути препятствие";
                        dragPoint = point;
                        return;
                    }
                    Hint = "Переместите зону или задайте высоту";
                    Vector3 before = zone.localPosition;
                    zone.position += move;
                    basePosition += zone.localPosition - before;
                }
                dragPoint = point;
            }
        }

        private bool Blocked(Transform zone, Vector3 move)
        {
            Vector3 x = zone.TransformVector(Vector3.right * 0.5f);
            Vector3 z = zone.TransformVector(Vector3.forward * 0.5f);
            // Проверяем проекцию прямоугольника на нормаль стены и вдоль неё.
            float Radius(Vector3 axis) => Mathf.Abs(Vector3.Dot(axis, x)) + Mathf.Abs(Vector3.Dot(axis, z));
            foreach (var wall in planes.trackables)
            {
                if (wall.alignment != PlaneAlignment.Vertical || wall.trackingState == TrackingState.None) continue;
                Vector3 normal = wall.normal;
                Vector3 side = Vector3.Cross(Vector3.up, normal).normalized;
                Vector3 offset = zone.position - wall.center;
                Vector2 extent = wall.extents;
                float height = Mathf.Abs(wall.transform.right.y) * extent.x + Mathf.Abs(wall.transform.forward.y) * extent.y;
                if (offset.y > height || offset.y + 0.22f < -height) continue;
                float distance = Vector3.Dot(offset, normal);
                float approach = -Mathf.Sign(distance) * Vector3.Dot(move, normal);
                float gap = Mathf.Abs(distance) - Radius(normal) - 0.02f;
                if (approach <= 0 || approach < gap) continue;
                float width = Mathf.Abs(Vector3.Dot(side, wall.transform.right)) * extent.x
                    + Mathf.Abs(Vector3.Dot(side, wall.transform.forward)) * extent.y;
                Vector3 contact = offset + move * Mathf.Clamp01(gap / approach);
                if (Mathf.Abs(Vector3.Dot(side, contact)) <= width + Radius(side)) return true;
            }

            // Мебель без плоскости проверяем по глубине вдоль передних краёв.
            var camera = Camera.main;
            int steps = Mathf.CeilToInt(move.magnitude / 0.1f);
            if (steps > 8) return true;
            for (int i = 1; i <= steps; i++)
            {
                Vector3 centre = zone.position + move * ((float)i / steps) + Vector3.up * 0.1f;
                for (int a = -1; a <= 1; a++)
                for (int b = -1; b <= 1; b++)
                {
                    if (a * Vector3.Dot(move, x) <= 0 && b * Vector3.Dot(move, z) <= 0) continue;
                    Vector3 sample = centre + a * x + b * z;
                    Vector3 pixel = camera.WorldToScreenPoint(sample);
                    if (pixel.z > 0 && camera.pixelRect.Contains(pixel)
                        && raycasts.Raycast(pixel, hits, TrackableType.Depth)
                        && hits[0].distance + 0.04f < Vector3.Distance(camera.transform.position, sample))
                        return true;
                }
            }
            return false;
        }

        private static bool MultipleTouches()
        {
            int count = 0;
            foreach (var finger in Touchscreen.current.touches)
                if (finger.press.isPressed && ++count > 1) return true;
            return false;
        }

        private bool Surface(Vector2 position, out Vector3 point)
        {
            point = default;
            if (!raycasts.Raycast(position, hits, TrackableType.Depth | TrackableType.PlaneWithinPolygon))
                return false;
            foreach (var hit in hits)
            {
                if (hit.distance > maximumDistance || Vector3.Angle(hit.pose.rotation * Vector3.up, Vector3.up) > 20) continue;
                point = hit.pose.position;
                return true;
            }
            return false;
        }

        private async void SaveZone()
        {
            var zone = draft;
            pending = zone;
            draft = null;
            Hint = "Закрепляем зону…";
            bool anchored = await memory.Remember(zone);
            if (!anchored && pending == zone && Tracking)
            {
                await Awaitable.WaitForSecondsAsync(0.25f);
                if (pending == zone && Tracking) anchored = await memory.Remember(zone);
            }
            if (pending != zone || !anchored)
            {
                if (memory != null) memory.Forget(zone);
                if (pending == zone)
                {
                    pending = null;
                    Hint = "Не удалось создать AR-якорь. Повторите жест";
                }
                return;
            }
            pending = null;
            Hunt.AddZone(zone);
            drawing = false;
            Select(zone);
        }

        private void CancelGesture()
        {
            dragPoint = null;
            if (draft != null) Destroy(draft);
            draft = null;
        }

        public void ToggleDrawing()
        {
            if (Hunt.Started || pending != null) return;
            bool begin = !CanFinishDrawing;
            EndEdit();
            drawing = begin;
            if (drawing)
            {
                Hint = "Проведите от одного угла к другому";
            }
        }

        private void Select(GameObject zone)
        {
            selected = zone;
            basePosition = zone.transform.localPosition;
            Hint = "Переместите зону или задайте высоту";
            spaceUI.ShowHeight(true);
        }

        public void ChangeSelectedHeight(float offset)
        {
            if (selected == null || !Tracking || !memory.IsTracked(selected)) return;
            Transform zone = selected.transform;
            Vector3 origin = zone.parent.TransformPoint(basePosition);
            float minimum = FloorHeight(zone, zone.position) - origin.y;
            float height = Mathf.Max(offset, minimum);
            zone.position = origin + Vector3.up * height;
            spaceUI.SetHeight(height);
            Hint = offset < minimum ? "Достигнута поверхность" : "Переместите зону или задайте высоту";
        }

        private float FloorHeight(Transform zone, Vector3 position)
        {
            // Якорь сохраняет исходную высоту даже при потере плоскости.
            float floor = zone.parent.position.y;
            foreach (var plane in planes.trackables)
            {
                if (plane.alignment != PlaneAlignment.HorizontalUp || plane.trackingState != TrackingState.Tracking) continue;
                float y = plane.center.y;
                if (y <= floor) continue;
                if ((plane.classifications & PlaneClassifications.Floor) == 0)
                {
                    if (y > zone.position.y + 0.05f) continue;
                    Vector3 delta = position - plane.center;
                    if (Mathf.Abs(Vector3.Dot(delta, plane.transform.right)) > plane.extents.x ||
                        Mathf.Abs(Vector3.Dot(delta, plane.transform.forward)) > plane.extents.y) continue;
                }
                floor = y;
            }
            return floor;
        }

        public void DeleteSelected()
        {
            if (selected != null) Hunt.RemoveZone(selected);
            EndEdit();
        }

        public void EndEdit()
        {
            CancelGesture();
            pending = selected = null;
            drawing = false;
            Hint = null;
            spaceUI.ShowHeight(false);
        }

        public void ShowZones(bool show)
        {
            foreach (var zone in Hunt.Zones)
                foreach (var renderer in zone.GetComponentsInChildren<Renderer>(true))
                    if (renderer.gameObject.layer == zone.layer) renderer.enabled = show;
        }

        public void StartHunt()
        {
            if (!CanStartHunt) return;
            ShowZones(false);
            Hunt.StartHunt();
        }

        public void ResetZones()
        {
            if (Hunt.Started) return;
            EndEdit();
            while (Hunt.Zones.Count > 0) Hunt.RemoveZone(Hunt.Zones[0]);
        }

        private void OnDisable()
        {
            pending = null;
            CancelGesture();
        }
    }
}
