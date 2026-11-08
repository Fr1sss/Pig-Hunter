using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

namespace PigHunter.AR
{
    [RequireComponent(typeof(ARSurfaceMemory))]
    public sealed class ARTestObjectSpawner : MonoBehaviour
    {
        [SerializeField, Range(1, 4)] private int objectsPerZone = 4;
        [SerializeField, Min(0.02f)] private float diameter = 0.22f;
        [SerializeField, Min(0f)] private float edgeMargin = 0.02f;
        [SerializeField, Min(0f)] private float spacing = 0.05f;
        [SerializeField, Range(10, 2000)] private int maximumAttempts = 300;
        [SerializeField] private GameObject testPrefab;
        [SerializeField] private GameObject crystalPrefab;
        [SerializeField, Range(0.1f, 1f)] private float crystalSizeRatio = 0.8f;
        private readonly Dictionary<GameObject, GameObject> groups = new Dictionary<GameObject, GameObject>();
        private ARSurfaceMemory memory;
        private readonly List<GameObject> removed = new List<GameObject>();

        private void Awake()
        {
            memory = GetComponent<ARSurfaceMemory>();
        }

        public int Generate(GameObject surface)
        {
            if (surface == null || testPrefab == null) return 0;
            if (groups.TryGetValue(surface, out GameObject previous) && previous != null)
            {
                previous.SetActive(false);
                Destroy(previous);
            }
            var group = new GameObject("Test Objects");
            group.transform.SetParent(surface.transform, false);
            groups[surface] = group;
            Mesh mesh = surface.GetComponent<MeshFilter>().sharedMesh;
            var line = surface.GetComponent<LineRenderer>();
            Vector3[] vertices = mesh.vertices;
            int[] triangles = mesh.triangles;
            var positions = new List<Vector3>();
            float[] areas = new float[triangles.Length / 3];
            float totalArea = 0f;
            for (int i = 0; i < areas.Length; i++)
            {
                totalArea += Vector3.Cross(vertices[triangles[i * 3 + 1]] - vertices[triangles[i * 3]],
                    vertices[triangles[i * 3 + 2]] - vertices[triangles[i * 3]]).magnitude * 0.5f;
                areas[i] = totalArea;
            }
            var radii = new List<float>();
            int sphereCount = Random.Range(1, Mathf.Clamp(objectsPerZone, 1, 4) + 1);
            int crystalCount = Random.Range(0, 2);
            for (int type = 0; type < 2; type++)
            {
                int targetCount = type == 0 ? sphereCount : crystalCount;
                GameObject prefab = type == 0 ? testPrefab : crystalPrefab;
                if (prefab == null) continue;
                float size = type == 0 ? diameter : diameter * crystalSizeRatio;
                float radius = size * 0.5f;
                int created = 0;
                for (int attempt = 0; attempt < maximumAttempts && created < targetCount; attempt++)
                {
                    float choice = Random.value * totalArea;
                    int index = 0;
                    while (index < areas.Length - 1 && choice > areas[index]) index++;
                    if (areas.Length == 0) break;
                    Vector3 a = vertices[triangles[index * 3]];
                    Vector3 b = vertices[triangles[index * 3 + 1]];
                    Vector3 c = vertices[triangles[index * 3 + 2]];
                    float u = Mathf.Sqrt(Random.value), v = Random.value;
                    Vector3 point = (1f - u) * a + u * (1f - v) * b + u * v * c;
                    if (!HasClearance(point, line, radius + edgeMargin)) continue;
                    bool occupied = false;
                    for (int i = 0; i < positions.Count; i++)
                        if (Vector3.Distance(positions[i], point) < radii[i] + radius + spacing) occupied = true;
                    if (occupied) continue;
                    positions.Add(point);
                    radii.Add(radius);
                    created++;
                    GameObject item = Instantiate(prefab, group.transform, false);
                    item.name = (type == 0 ? "Test Sphere " : "Test Crystal ") + created;
                    item.transform.localPosition = point + Vector3.up * (radius + 0.005f);
                    item.transform.localScale = Vector3.one * size;
                }
            }
            return positions.Count;
        }

        // All contour edges are checked, including hole and self-intersection edges.
        private static bool HasClearance(Vector3 point, LineRenderer line, float radius)
        {
            point.y = 0f;
            for (int i = 0; i < line.positionCount; i++)
            {
                Vector3 a = line.GetPosition(i), b = line.GetPosition((i + 1) % line.positionCount);
                a.y = b.y = 0f;
                Vector3 edge = b - a;
                float t = edge.sqrMagnitude > 0f ? Mathf.Clamp01(Vector3.Dot(point - a, edge) / edge.sqrMagnitude) : 0f;
                if (Vector3.Distance(point, a + edge * t) < radius) return false;
            }
            return true;
        }

        private void Update()
        {
            // The group follows its surface and is hidden while tracking is unavailable.
            removed.Clear();
            foreach (var pair in groups)
            {
                if (pair.Key == null || pair.Value == null) { removed.Add(pair.Key); continue; }
                pair.Value.SetActive(ARSession.state == ARSessionState.SessionTracking && memory.IsTracked(pair.Key));
            }
            foreach (var surface in removed) groups.Remove(surface);
        }
    }
}





