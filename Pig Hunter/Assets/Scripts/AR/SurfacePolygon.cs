using System.Collections.Generic;
using UnityEngine;

namespace PigHunter.AR
{
    public static class SurfacePolygon
    {
        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        // At vertex/intersection heights split into strips. Pair sorted edge crossings
        // to fill the even-odd interior, preserving concavity and crossing contours.
        public static bool Build(List<Vector2> points, float minimumArea, out Vector3[] vertices, out int[] triangles)
        {
            vertices = null;
            triangles = null;
            if (points.Count < 3 || points.Count > 256) return false;
            var levels = new List<float>();
            for (int i = 0; i < points.Count; i++)
            {
                Vector2 a = points[i], b = points[(i + 1) % points.Count];
                if (!float.IsFinite(a.x) || !float.IsFinite(a.y)) return false;
                levels.Add(a.y);
                for (int j = i + 1; j < points.Count; j++)
                {
                    Vector2 c = points[j], d = points[(j + 1) % points.Count];
                    float denominator = Cross(b - a, d - c);
                    if (Mathf.Abs(denominator) < 0.0000001f) continue;
                    float t = Cross(c - a, d - c) / denominator;
                    float u = Cross(c - a, b - a) / denominator;
                    if (t > 0f && t < 1f && u > 0f && u < 1f) levels.Add(Mathf.Lerp(a.y, b.y, t));
                }
            }
            levels.Sort();
            for (int i = levels.Count - 1; i > 0; i--)
                if (levels[i] - levels[i - 1] < 0.00001f) levels.RemoveAt(i);
            if (levels.Count > 2048) return false;
            var meshPoints = new List<Vector3>();
            var indices = new List<int>();
            var edges = new List<int>();
            float area = 0f;
            for (int row = 0; row + 1 < levels.Count; row++)
            {
                float bottom = levels[row], top = levels[row + 1], middle = (bottom + top) * 0.5f;
                edges.Clear();
                for (int i = 0; i < points.Count; i++)
                {
                    Vector2 a = points[i], b = points[(i + 1) % points.Count];
                    if (Mathf.Min(a.y, b.y) < middle && Mathf.Max(a.y, b.y) > middle) edges.Add(i);
                }
                edges.Sort((a, b) => EdgeX(points, a, middle).CompareTo(EdgeX(points, b, middle)));
                if (edges.Count % 2 != 0) return false;
                for (int i = 0; i + 1 < edges.Count; i += 2)
                {
                    float lb = EdgeX(points, edges[i], bottom), rb = EdgeX(points, edges[i + 1], bottom);
                    float lt = EdgeX(points, edges[i], top), rt = EdgeX(points, edges[i + 1], top);
                    float stripArea = (Mathf.Max(0f, rb - lb) + Mathf.Max(0f, rt - lt)) * (top - bottom) * 0.5f;
                    if (stripArea < 0.0000001f) continue;
                    area += stripArea;
                    int start = meshPoints.Count;
                    meshPoints.Add(new Vector3(lb, 0.005f, bottom));
                    meshPoints.Add(new Vector3(rb, 0.005f, bottom));
                    meshPoints.Add(new Vector3(rt, 0.005f, top));
                    meshPoints.Add(new Vector3(lt, 0.005f, top));
                    if (rb - lb > 0.000001f)
                    { indices.Add(start); indices.Add(start + 2); indices.Add(start + 1); }
                    if (rt - lt > 0.000001f)
                    { indices.Add(start); indices.Add(start + 3); indices.Add(start + 2); }
                    if (meshPoints.Count > 60000) return false;
                }
            }
            if (area < minimumArea || indices.Count == 0) return false;
            vertices = meshPoints.ToArray();
            triangles = indices.ToArray();
            return true;
        }

        private static float EdgeX(List<Vector2> points, int edge, float y)
        {
            Vector2 a = points[edge], b = points[(edge + 1) % points.Count];
            return a.x + (y - a.y) * (b.x - a.x) / (b.y - a.y);
        }
    }
}
