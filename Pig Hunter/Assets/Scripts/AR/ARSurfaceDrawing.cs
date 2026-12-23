using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace PigHunter.AR
{
    public sealed class ARSurfaceDrawing : MonoBehaviour
    {
        [SerializeField] private GameObject zonePrefab;
        [SerializeField] private ARSpaceUI spaceUI;
        [SerializeField, Min(1f)] private float maximumDistance = 8f;
        [SerializeField, Min(0.4f)] private float zoneSize = 0.4f;

        private readonly List<ARRaycastHit> hits = new();
        private ARRaycastManager raycasts;
        private ARPlaneManager planes;
        private ARSurfaceMemory memory;
        private GameObject pending, selected;
        private Vector3 basePosition;
        private Vector3? dragPoint;
        private bool drawing;
        private const string EditHint = "Переместите зону или задайте высоту";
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
            if (pending != null) return;
            if (spaceUI.InMenu || Hunt.Started || !Tracking || touch == null
                || touch.phase.ReadValue() == TouchPhase.Canceled)
            {
                CancelGesture();
                return;
            }
            var press = touch.press;
            if (press.wasPressedThisFrame)
            {
                dragPoint = null;
                Vector2 position = touch.position.ReadValue();
                if (OverUI(position)) return;
                if (drawing) PlaceZone(position);
                else BeginDrag(Camera.main.ScreenPointToRay(position));
            }
            else if (!press.isPressed) dragPoint = null;
            else if (dragPoint is Vector3 previous && memory.IsTracked(selected))
                MoveZone(Camera.main.ScreenPointToRay(touch.position.ReadValue()), previous);
        }

        private void BeginDrag(Ray ray)
        {
            foreach (var zone in Hunt.Zones)
            {
                if (!memory.IsTracked(zone) || !zone.GetComponent<BoxCollider>().Raycast(ray, out _, maximumDistance)) continue;
                if (selected != zone) Select(zone);
                dragPoint = PointOnPlane(ray, zone.transform.position);
                return;
            }
        }

        private void MoveZone(Ray ray, Vector3 previous)
        {
            Transform zone = selected.transform;
            dragPoint = PointOnPlane(ray, zone.position);
            if (dragPoint is not Vector3 point) return;
            Vector3 move = point - previous;
            bool blocked = FloorHeight(zone, zone.position + move) > zone.position.y + 0.02f || Blocked(zone, move);
            Hint = blocked ? "На пути препятствие" : EditHint;
            if (blocked) return;
            zone.position += move;
            basePosition += zone.parent.InverseTransformVector(move);
        }

        private Vector3? PointOnPlane(Ray ray, Vector3 origin) =>
            new Plane(Vector3.up, origin).Raycast(ray, out float distance) && distance <= maximumDistance
                ? ray.GetPoint(distance) : null;

        private bool Blocked(Transform zone, Vector3 move)
        {
            Vector3 x = zone.TransformVector(Vector3.right * 0.5f);
            Vector3 z = zone.TransformVector(Vector3.forward * 0.5f);
            float Radius(Vector3 axis) => Mathf.Abs(Vector3.Dot(axis, x)) + Mathf.Abs(Vector3.Dot(axis, z));
            foreach (var wall in planes.trackables)
            {
                if (wall.alignment != PlaneAlignment.Vertical || wall.trackingState == TrackingState.None) continue;
                Vector3 normal = wall.normal;
                Vector3 side = Vector3.Cross(Vector3.up, normal).normalized;
                Vector3 offset = zone.position - wall.center;
                float WallRadius(Vector3 axis) =>
                    Mathf.Abs(Vector3.Dot(axis, wall.transform.right)) * wall.extents.x +
                    Mathf.Abs(Vector3.Dot(axis, wall.transform.forward)) * wall.extents.y;
                float height = WallRadius(Vector3.up);
                if (offset.y > height || offset.y + 0.22f < -height) continue;
                float distance = Vector3.Dot(offset, normal);
                float approach = -Mathf.Sign(distance) * Vector3.Dot(move, normal);
                float gap = Mathf.Abs(distance) - Radius(normal) - 0.02f;
                if (approach <= 0 || approach < gap) continue;
                Vector3 contact = offset + move * Mathf.Clamp01(gap / approach);
                if (Mathf.Abs(Vector3.Dot(side, contact)) <= WallRadius(side) + Radius(side)) return true;
            }

            // Проверяем передние края через каждые 10 см пути.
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

        private void PlaceZone(Vector2 position)
        {
            Hint = "Выберите горизонтальную поверхность";
            if (!raycasts.Raycast(position, hits, TrackableType.Depth | TrackableType.PlaneWithinPolygon)) return;
            foreach (var hit in hits)
            {
                if (hit.distance > maximumDistance || Vector3.Angle(hit.pose.rotation * Vector3.up, Vector3.up) > 20) continue;
                var zone = Instantiate(zonePrefab, hit.pose.position, Quaternion.identity, transform);
                zone.transform.localScale = new Vector3(zoneSize, 1, zoneSize);
                SaveZone(zone);
                return;
            }
        }

        private async void SaveZone(GameObject zone)
        {
            pending = zone;
            Hint = "Закрепляем зону…";
            bool anchored = await memory.Remember(zone);
            if (!anchored && pending == zone && Tracking)
            {
                await Awaitable.WaitForSecondsAsync(0.25f);
                if (pending == zone && Tracking) anchored = await memory.Remember(zone);
            }
            bool current = pending == zone;
            if (current) pending = null;
            if (!current || !anchored)
            {
                if (memory != null) memory.Forget(zone);
                if (current) Hint = "Не удалось создать AR-якорь. Коснитесь поверхности ещё раз";
                return;
            }
            Hunt.AddZone(zone);
            Select(zone);
        }

        private void CancelGesture()
        {
            dragPoint = null;
            pending = null;
        }

        public void ToggleDrawing()
        {
            if (Hunt.Started || pending != null) return;
            if (CanFinishDrawing) EndEdit();
            else Select(null, true);
        }

        private void Select(GameObject zone, bool startDrawing = false)
        {
            drawing = startDrawing;
            selected = zone;
            if (zone != null) basePosition = zone.transform.localPosition;
            Hint = drawing ? "Коснитесь поверхности для размещения зоны" : zone != null ? EditHint : null;
            spaceUI.ShowHeight(zone != null);
        }

        public void ChangeSelectedHeight(float offset)
        {
            if (!Tracking || !memory.IsTracked(selected)) return;
            Transform zone = selected.transform;
            Vector3 origin = zone.parent.TransformPoint(basePosition);
            float minimum = FloorHeight(zone, zone.position) - origin.y;
            float height = Mathf.Max(offset, minimum);
            zone.position = origin + Vector3.up * height;
            spaceUI.SetHeight(height);
            Hint = offset < minimum ? "Достигнута поверхность" : EditHint;
        }

        private float FloorHeight(Transform zone, Vector3 position)
        {
            float floor = zone.parent.position.y;
            foreach (var plane in planes.trackables)
            {
                if (plane.alignment != PlaneAlignment.HorizontalUp || plane.trackingState != TrackingState.Tracking) continue;
                float y = plane.center.y;
                if (y <= floor) continue;
                bool isFloor = (plane.classifications & PlaneClassifications.Floor) != 0;
                Vector3 delta = position - plane.center;
                if (isFloor || (y <= zone.position.y + 0.05f &&
                    Mathf.Abs(Vector3.Dot(delta, plane.transform.right)) <= plane.extents.x &&
                    Mathf.Abs(Vector3.Dot(delta, plane.transform.forward)) <= plane.extents.y))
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
            Select(null);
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

        private void OnDisable() => CancelGesture();
    }
}