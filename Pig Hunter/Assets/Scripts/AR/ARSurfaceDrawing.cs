using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace PigHunter.AR
{
    [RequireComponent(typeof(ARRaycastManager), typeof(ARPlaneManager), typeof(ARSurfaceMemory))]
    [RequireComponent(typeof(ARTestObjectSpawner))]
    public sealed class ARSurfaceDrawing : MonoBehaviour
    {
        [SerializeField] private Material boundaryMaterial;
        [SerializeField] private Material surfaceMaterial;
        [SerializeField, Min(0.005f)] private float pointSpacing = 0.02f;
        [SerializeField, Min(0.001f)] private float minimumArea = 0.01f;
        [SerializeField, Range(16, 256)] private int maximumPoints = 192;
        [SerializeField, Min(1f)] private float maximumDrawingDistance = 8f;
        [SerializeField, Range(0.01f, 0.15f)] private float maximumHeightSpread = 0.04f;
        [SerializeField, Range(5f, 30f)] private float maximumDepthTilt = 20f;

        private readonly List<ARRaycastHit> hits = new List<ARRaycastHit>();
        private readonly List<Vector2> points = new List<Vector2>();
        private ARRaycastManager raycasts;
        private ARPlaneManager planes;
        private Plane drawingPlane;
        private GameObject draft;
        private GameObject zone;
        private Mesh zoneMesh;
        private readonly List<GameObject> savedZones = new List<GameObject>();
        private readonly List<Mesh> savedMeshes = new List<Mesh>();
        private ARSurfaceMemory memory;
        private readonly List<float> measuredHeights = new List<float>();
        private static readonly Vector2[] DepthOffsets = { Vector2.left, Vector2.right, Vector2.up, Vector2.down };
        private bool saving;
        private int saveVersion;
        private LineRenderer outline;
        private bool drawingMode = true;
        [SerializeField] private PigHunter.Gameplay.SlingshotController slingshot;
        public bool CanUseSlingshot => !drawingMode && !saving && selectedZone == null
            && !choosingAlignment && ARSession.state == ARSessionState.SessionTracking;
        private bool zonesVisible = true;
        private bool dragging;
        private GameObject selectedZone;
        private Vector3 selectedLocalPoint;
        private Vector3 selectedBasePosition;
        private float selectedHeightOffset;
        [SerializeField, Min(0.05f)] private float heightAdjustmentRange = 0.5f;
        [SerializeField, Min(0.05f)] private float maximumHeightAdjustment = 2f;
        private bool CanAdjustHeight => zonesVisible && selectedZone != null && !drawingMode && !saving
            && ARSession.state == ARSessionState.SessionTracking && memory.IsTracked(selectedZone);
        private Rect HeightPanel => new Rect(Panel.x, Panel.y - 155f * UiScale, Panel.width, 140f * UiScale);
        private bool waitForSelectionRelease;
        private GameObject alignmentSource;
        private GameObject alignmentTarget;
        private bool choosingAlignment;
        private float highlightUntil;
        [SerializeField, Min(0.2f)] private float alignmentHighlightSeconds = 1.5f;
        private string message = "Осмотрите поверхность, затем начните обводку внутри неё. Высота определяется автоматически.";

        private void Awake()
        {
            raycasts = GetComponent<ARRaycastManager>();
            planes = GetComponent<ARPlaneManager>();
            memory = GetComponent<ARSurfaceMemory>();
        }

        private float UiScale => Screen.width / 1080f;
        private Rect Panel => new Rect(Screen.safeArea.xMin + 20f * UiScale,
            Screen.height - Screen.safeArea.yMin - 320f * UiScale,
            Screen.safeArea.width - 40f * UiScale, 300f * UiScale);

        private void Update()
        {
            if (slingshot != null && slingshot.ConsumesTouch) return;
            if (choosingAlignment && alignmentSource == null)
            {
                ClearAlignment();
                message = "Исходная зона недоступна. Выберите зону заново.";
            }
            if (!choosingAlignment && highlightUntil > 0f && Time.time >= highlightUntil) ClearAlignment();
            if (saving) return;
            if (!drawingMode)
            {
                if (waitForSelectionRelease && Touchscreen.current != null)
                {
                    if (!Touchscreen.current.primaryTouch.press.isPressed) waitForSelectionRelease = false;
                    return;
                }
                if (ARSession.state == ARSessionState.SessionTracking && Touchscreen.current != null
                    && Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
                {
                    Vector2 position = Touchscreen.current.primaryTouch.position.ReadValue();
                    Vector2 guiPosition = new Vector2(position.x, Screen.height - position.y);
                    if (CanAdjustHeight && HeightPanel.Contains(guiPosition)) return;
                    if (TryGetZoneMenu(out Rect menu) && menu.Contains(guiPosition)) return;
                    if (!Panel.Contains(new Vector2(position.x, Screen.height - position.y)) && Camera.main != null
                        && TryHitZone(Camera.main.ScreenPointToRay(position), out RaycastHit hit, out GameObject touchedZone))
                    {
                        if (choosingAlignment)
                        {
                            if (!memory.IsTracked(alignmentSource)) return;
                            alignmentTarget = touchedZone;
                            SetAlignmentColor(alignmentTarget, true);
                            AlignHeight(alignmentSource.transform, alignmentTarget.transform);
                            choosingAlignment = false;
                            highlightUntil = Time.time + alignmentHighlightSeconds;
                            message = "Высота зон выровнена.";
                            return;
                        }
                        selectedZone = touchedZone;
                        selectedBasePosition = touchedZone.transform.localPosition;
                        selectedHeightOffset = 0f;
                        selectedLocalPoint = touchedZone.transform.InverseTransformPoint(hit.point);
                        waitForSelectionRelease = true;
                    }
                    else if (!Panel.Contains(guiPosition)) selectedZone = null;
                }
                return;
            }
            if (ARSession.state != ARSessionState.SessionTracking)
            {
                if (dragging) message = "Обводка сохранена. Осмотрите ориентиры вокруг, чтобы восстановить трекинг.";
                return;
            }
            if (Touchscreen.current == null) return;
            var touch = Touchscreen.current.primaryTouch;
            int fingers = 0;
            foreach (var item in Touchscreen.current.touches) if (item.press.isPressed) fingers++;
            if (fingers > 1) { if (dragging) Cancel("Обводите одним пальцем."); return; }
            Vector2 screen = touch.position.ReadValue();
            if (touch.press.wasPressedThisFrame)
            {
                if (Panel.Contains(new Vector2(screen.x, Screen.height - screen.y))
                    || screen.y > Screen.height - 400f * UiScale) return;
                Begin(screen);
            }
            if (!dragging) return;
            if (touch.phase.ReadValue() == UnityEngine.InputSystem.TouchPhase.Canceled)
            { Cancel("Обводка отменена."); return; }
            if (touch.press.isPressed && !Sample(screen)) return;
            if (touch.press.wasReleasedThisFrame || !touch.press.isPressed) Finish(screen);
        }

        private void Begin(Vector2 screen)
        {
            if (Camera.main == null) return;
            if (!TryMeasureHeight(screen, out float height))
            {
                message = "Высота ещё не определена. Медленно осмотрите поверхность и начните внутри неё, подальше от края.";
                return;
            }
            Debug.Log("Pig Hunter: automatic surface height measured; below camera " +
                (Camera.main.transform.position.y - height).ToString("F3") + " m");
            drawingPlane = new Plane(Vector3.up, new Vector3(0f, height, 0f));
            points.Clear();
            draft = new GameObject("Drawing Surface");
            draft.transform.SetParent(transform, false);
            draft.transform.SetPositionAndRotation(new Vector3(0f, height, 0f), Quaternion.identity);
            outline = draft.AddComponent<LineRenderer>();
            outline.useWorldSpace = false;
            outline.widthMultiplier = 0.008f;
            outline.sharedMaterial = boundaryMaterial;
            dragging = true;
            message = "Высота определена. Обводите — контур замкнётся сам.";
            Sample(screen);
        }

        private bool TryMeasureHeight(Vector2 screen, out float height)
        {
            height = 0f;
            if (!raycasts.Raycast(screen, hits, TrackableType.Depth | TrackableType.PlaneWithinPolygon)) return false;
            ARRaycastHit first = hits[0];
            if (first.distance < 0.15f || first.distance > maximumDrawingDistance) return false;
            if ((first.hitType & TrackableType.Depth) != 0)
            {
                if (Vector3.Angle(first.pose.rotation * Vector3.up, Vector3.up) > maximumDepthTilt) return false;
                measuredHeights.Clear();
                measuredHeights.Add(first.pose.position.y);
                foreach (Vector2 offset in DepthOffsets)
                {
                    if (!raycasts.Raycast(screen + offset * (12f * UiScale), hits, TrackableType.Depth)) continue;
                    ARRaycastHit hit = hits[0];
                    if (hit.distance >= 0.15f && hit.distance <= maximumDrawingDistance
                        && Vector3.Angle(hit.pose.rotation * Vector3.up, Vector3.up) <= maximumDepthTilt)
                        measuredHeights.Add(hit.pose.position.y);
                }
                return TryStableHeight(measuredHeights, maximumHeightSpread, out height);
            }
            var plane = planes.GetPlane(first.trackableId);
            if (plane == null || plane.alignment != PlaneAlignment.HorizontalUp
                || plane.trackingState != TrackingState.Tracking || Vector3.Angle(plane.transform.up, Vector3.up) > 5f) return false;
            height = first.pose.position.y;
            return true;
        }

        public static bool TryStableHeight(List<float> samples, float maximumSpread, out float height)
        {
            height = 0f;
            if (samples.Count < 3) return false;
            foreach (float sample in samples) if (!float.IsFinite(sample)) return false;
            samples.Sort();
            if (samples[samples.Count - 1] - samples[0] > maximumSpread) return false;
            height = samples[samples.Count / 2];
            return true;
        }

        private bool Sample(Vector2 screen)
        {
            Ray ray = Camera.main.ScreenPointToRay(screen);
            if (!drawingPlane.Raycast(ray, out float distance) || distance > maximumDrawingDistance)
            { message = "Наведите телефон ниже, на рисуемую поверхность."; return true; }
            Vector3 local = draft.transform.InverseTransformPoint(ray.GetPoint(distance));
            Vector2 point = new Vector2(local.x, local.z);
            if (points.Count > 0 && Vector2.Distance(points[points.Count - 1], point) < pointSpacing) return true;
            if (points.Count >= maximumPoints)
            { Cancel("Слишком длинная обводка. Нарисуйте более простой контур."); return false; }
            points.Add(point);
            outline.positionCount = points.Count;
            outline.SetPosition(points.Count - 1, new Vector3(point.x, 0.005f, point.y));
            return true;
        }

        private async void Finish(Vector2 screen)
        {
            if (Touchscreen.current.primaryTouch.press.wasReleasedThisFrame && !Sample(screen)) return;
            if (points.Count > 2 && Vector2.Distance(points[0], points[points.Count - 1]) < pointSpacing * 2f)
                points.RemoveAt(points.Count - 1);
            if (!SurfacePolygon.Build(points, minimumArea, out Vector3[] vertices, out int[] triangles))
            { Cancel("Не получилось выделить область. Обведите участок побольше или упростите линии."); return; }
            saving = true;
            dragging = false;
            int version = ++saveVersion;
            GameObject candidate = draft;
            draft = null;
            message = "Закрепляем зону в пространстве…";
            bool remembered = await memory.Remember(candidate);
            if (this == null || version != saveVersion || !isActiveAndEnabled)
            {
                if (memory != null) memory.Forget(candidate);
                return;
            }
            saving = false;
            if (!remembered)
            {
                memory.Forget(candidate);
                message = "Не удалось закрепить зону. Осмотрите комнату и повторите обводку.";
                return;
            }
            zone = candidate;
            zone.name = "Interactive Surface";
            outline.loop = true;
            outline.positionCount = points.Count;
            zoneMesh = new Mesh { name = "Drawn Surface", vertices = vertices, triangles = triangles };
            zoneMesh.RecalculateNormals();
            zoneMesh.RecalculateBounds();
            zone.AddComponent<MeshFilter>().sharedMesh = zoneMesh;
            zone.AddComponent<MeshRenderer>().sharedMaterial = surfaceMaterial;
            zone.AddComponent<MeshCollider>().sharedMesh = zoneMesh;
            SetZoneVisuals(zone, zonesVisible);
            savedZones.Add(zone);
            savedMeshes.Add(zoneMesh);
            dragging = false;
            drawingMode = false;
            int count = GetComponent<ARTestObjectSpawner>().Generate(zone);
            message = "Зона закреплена. Тестовых объектов: " + count + ". Коснитесь зоны для выбора действия.";
        }

        private void SetZonesVisible(bool visible)
        {
            zonesVisible = visible;
            selectedZone = null;
            waitForSelectionRelease = false;
            ClearAlignment();
            foreach (var surface in savedZones) SetZoneVisuals(surface, visible);
        }

        private static void SetZoneVisuals(GameObject surface, bool visible)
        {
            if (surface == null) return;
            // Only the zone itself: child spheres and crystals remain visible.
            foreach (Renderer renderer in surface.GetComponents<Renderer>()) renderer.enabled = visible;
        }

        private void DeleteZone(GameObject surface)
        {
            int index = savedZones.IndexOf(surface);
            if (index < 0) return;
            if (surface == alignmentSource || surface == alignmentTarget) ClearAlignment();
            Mesh mesh = savedMeshes[index];
            savedZones.RemoveAt(index);
            savedMeshes.RemoveAt(index);
            if (selectedZone == surface) selectedZone = null;
            memory.Forget(surface);
            if (mesh != null) Destroy(mesh);
            if (zone == surface) { zone = null; zoneMesh = null; }
            drawingMode = savedZones.Count == 0;
            message = drawingMode ? "Зона удалена. Обведите новую."
                : "Зона удалена. Коснитесь другой для удаления или добавьте новую.";
        }

        private void BeginAlignment()
        {
            if (selectedZone == null) return;
            ClearAlignment();
            alignmentSource = selectedZone;
            selectedZone = null;
            choosingAlignment = true;
            SetAlignmentColor(alignmentSource, true);
            waitForSelectionRelease = true;
            message = "Выберите нужную плоскость";
        }

        public static void AlignHeight(Transform source, Transform target)
        {
            Vector3 position = source.position;
            position.y = target.position.y;
            source.position = position;
            Physics.SyncTransforms();
        }

        private static void SetAlignmentColor(GameObject surface, bool highlighted)
        {
            if (surface == null) return;
            foreach (Renderer renderer in surface.GetComponents<Renderer>())
            {
                if (!highlighted) { renderer.SetPropertyBlock(null); continue; }
                var properties = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(properties);
                properties.SetColor("_BaseColor", new Color(1f, 0.05f, 0.05f, renderer is LineRenderer ? 1f : 0.3f));
                renderer.SetPropertyBlock(properties);
            }
        }

        private void ClearAlignment()
        {
            SetAlignmentColor(alignmentSource, false);
            SetAlignmentColor(alignmentTarget, false);
            alignmentSource = null;
            alignmentTarget = null;
            choosingAlignment = false;
            highlightUntil = 0f;
        }

        private bool TryGetZoneMenu(out Rect menu)
        {
            menu = default;
            if (!zonesVisible || selectedZone == null || drawingMode || saving || Camera.main == null
                || ARSession.state != ARSessionState.SessionTracking || !memory.IsTracked(selectedZone)) return false;
            Vector3 screen = Camera.main.WorldToScreenPoint(selectedZone.transform.TransformPoint(selectedLocalPoint));
            if (screen.z <= Camera.main.nearClipPlane || screen.x < 0f || screen.x > Screen.width
                || screen.y < 0f || screen.y > Screen.height) return false;
            float width = Mathf.Min(690f * UiScale, Screen.safeArea.width - 24f * UiScale);
            float height = 80f * UiScale;
            float left = Screen.safeArea.xMin + 12f * UiScale;
            float top = Mathf.Max(Screen.height - Screen.safeArea.yMax, 400f * UiScale);
            float bottom = HeightPanel.y - height - 12f * UiScale;
            if (bottom < top) return false;
            menu = new Rect(Mathf.Clamp(screen.x - width * 0.5f, left, Screen.safeArea.xMax - width - 12f * UiScale),
                Mathf.Clamp(Screen.height - screen.y - height - 20f * UiScale, top, bottom), width, height);
            return true;
        }

        private bool TryHitZone(Ray ray, out RaycastHit nearest, out GameObject surface)
        {
            nearest = default;
            surface = null;
            float distance = 20f;
            if (!zonesVisible) return false;
            foreach (var item in savedZones)
            {
                if (item == null || !memory.IsTracked(item)) continue;
                if (choosingAlignment && item == alignmentSource) continue;
                if (item.GetComponent<MeshCollider>().Raycast(ray, out RaycastHit hit, distance))
                {
                    distance = hit.distance;
                    nearest = hit;
                    surface = item;
                }
            }
            return surface != null;
        }

        private void Cancel(string reason)
        {
            ClearAlignment();
            selectedZone = null;
            waitForSelectionRelease = false;
            dragging = false;
            if (draft != null) Destroy(draft);
            draft = null;
            message = reason;
        }

        private void ClearZone()
        {
            ClearAlignment();
            foreach (var item in savedZones) if (item != null && memory != null) memory.Forget(item);
            foreach (var mesh in savedMeshes) if (mesh != null) Destroy(mesh);
            savedZones.Clear();
            savedMeshes.Clear();
            zone = null;
            zoneMesh = null;
        }

        private void OnDisable() { saveVersion++; saving = false; Cancel("Обводка отменена."); }

        private void OnDestroy() { ClearZone(); }

        public static void AdjustHeight(Transform surface, Vector3 baseLocalPosition, float offset)
        {
            Vector3 delta = Vector3.up * offset;
            if (surface.parent != null) delta = surface.parent.InverseTransformVector(delta);
            surface.localPosition = baseLocalPosition + delta;
            Physics.SyncTransforms();
        }

        private void OnGUI()
        {
            // A pull may end over the preparation buttons; keep that gesture owned by the slingshot.
            if (slingshot != null && slingshot.ConsumesTouch && Event.current.isMouse)
                Event.current.Use();
            var label = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(28f * UiScale), wordWrap = true };
            var button = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(28f * UiScale) };
            if (CanAdjustHeight)
            {
                Rect heightPanel = HeightPanel;
                GUI.Box(heightPanel, GUIContent.none);
                GUI.Label(new Rect(heightPanel.x + 12f, heightPanel.y + 8f, heightPanel.width - 24f, 45f * UiScale),
                    "Высота зоны: " + (selectedHeightOffset * 100f).ToString("+0;-0;0") + " см", label);
                GUI.enabled = !waitForSelectionRelease;
                var track = new GUIStyle(GUI.skin.horizontalSlider) { fixedHeight = 28f * UiScale };
                var thumb = new GUIStyle(GUI.skin.horizontalSliderThumb) { fixedWidth = 60f * UiScale, fixedHeight = 60f * UiScale };
                float offset = GUI.HorizontalSlider(new Rect(heightPanel.x + 35f * UiScale, heightPanel.y + 70f * UiScale,
                    heightPanel.width - 70f * UiScale, 60f * UiScale), selectedHeightOffset,
                    -heightAdjustmentRange, maximumHeightAdjustment, track, thumb);
                if (offset != selectedHeightOffset)
                {
                    selectedHeightOffset = offset;
                    AdjustHeight(selectedZone.transform, selectedBasePosition, offset);
                }
                GUI.enabled = true;
            }
            if (TryGetZoneMenu(out Rect menu))
            {
                GUI.Box(menu, GUIContent.none);
                GUI.enabled = !waitForSelectionRelease;
                float gap = 8f * UiScale;
                float third = (menu.width - gap * 4f) / 3f;
                if (GUI.Button(new Rect(menu.x + gap, menu.y + gap, third, menu.height - gap * 2f), "Удалить", button))
                    DeleteZone(selectedZone);
                if (GUI.Button(new Rect(menu.x + third + gap * 2f, menu.y + gap, third, menu.height - gap * 2f), "Оставить", button))
                    selectedZone = null;
                if (GUI.Button(new Rect(menu.x + third * 2f + gap * 3f, menu.y + gap, third, menu.height - gap * 2f), "Выровнять", button))
                    BeginAlignment();
                GUI.enabled = true;
            }
            Rect panel = Panel;
            GUI.Box(panel, GUIContent.none);
            GUI.Label(new Rect(panel.x + 12f, panel.y + 8f, panel.width - 24f, 110f * UiScale), message, label);
            GUI.enabled = !saving;
            if (GUI.Button(new Rect(panel.x + 12f, panel.y + 125f * UiScale, panel.width * 0.6f - 18f, 65f * UiScale),
                choosingAlignment ? "Отменить выравнивание" : drawingMode ? "Отменить рисование" : "Добавить зону", button))
            {
                if (choosingAlignment) Cancel("Выравнивание отменено. Выберите действие.");
                else { Cancel("Обведите зону на столе или полу."); drawingMode = !drawingMode; }
            }
            if (GUI.Button(new Rect(panel.x + panel.width * 0.6f, panel.y + 125f * UiScale, panel.width * 0.4f - 12f, 65f * UiScale), "Сбросить все", button))
            { Cancel("Обведите новую зону."); ClearZone(); drawingMode = true; }
            GUI.enabled = !saving && !drawingMode && !choosingAlignment && ARSession.state == ARSessionState.SessionTracking;
            if (GUI.Button(new Rect(panel.x + 12f, panel.y + 205f * UiScale, panel.width * 0.65f - 18f, 65f * UiScale), "Создать объекты заново", button))
            {
                int count = 0;
                foreach (var surface in savedZones)
                    if (surface != null && memory.IsTracked(surface)) count += GetComponent<ARTestObjectSpawner>().Generate(surface);
                message = "Создано тестовых объектов: " + count + ". Если их мало, увеличьте зону.";
            }
            GUI.enabled = !saving;
            if (GUI.Button(new Rect(panel.x + panel.width * 0.65f, panel.y + 205f * UiScale,
                panel.width * 0.35f - 12f, 65f * UiScale), zonesVisible ? "Скрыть зоны" : "Показать зоны", button))
                SetZonesVisible(!zonesVisible);
            GUI.enabled = true;
        }
    }
}
