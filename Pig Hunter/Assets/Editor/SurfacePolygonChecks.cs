using System;
using System.Collections.Generic;
using PigHunter.AR;
using UnityEditor;
using UnityEngine;

namespace PigHunter.Editor
{
    public static class SurfacePolygonChecks
    {
        [MenuItem("Pig Hunter/AR/Check drawn surface geometry")]
        public static void Run()
        {
            Check(new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) }, true, 1f);
            Check(new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) }, true, 1f);
            Check(new[] { new Vector2(0, 0), new Vector2(2, 0), new Vector2(2, 1), new Vector2(1, 1), new Vector2(1, 2), new Vector2(0, 2) }, true, 3f);
            Check(new[] { new Vector2(0, 0), new Vector2(1, 1), new Vector2(0, 1), new Vector2(1, 0) }, true, 0.5f);
            Check(new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(2, 0) }, false, 0f);
            Check(new[] { new Vector2(0, 0), new Vector2(0.01f, 0), new Vector2(0, 0.01f) }, false, 0f);
            Check(new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1), new Vector2(0, 0) }, true, 1f);
            Check(new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(1, 1), new Vector2(0, 1) }, true, 1f);
            Check(new[] { new Vector2(0, 0), new Vector2(4, 0), new Vector2(4, 4), new Vector2(0, 4), new Vector2(0, 0), new Vector2(1, 1), new Vector2(1, 3), new Vector2(3, 3), new Vector2(3, 1), new Vector2(1, 1), new Vector2(0, 0) }, true, 12f);
            Debug.Log("Pig Hunter: 9 drawn surface geometry checks passed (even-odd intersections, holes, concavity, winding, repeated points, minimum area).");
        }

        private static void Check(Vector2[] vertices, bool expected, float expectedArea)
        {
            bool valid = SurfacePolygon.Build(new List<Vector2>(vertices), 0.01f, out Vector3[] meshVertices, out int[] triangles);
            if (valid != expected) throw new InvalidOperationException("Unexpected polygon validity.");
            if (!valid) return;
            float area = 0f;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 va = meshVertices[triangles[i]], vb = meshVertices[triangles[i + 1]], vc = meshVertices[triangles[i + 2]];
                Vector2 a = new Vector2(va.x, va.z), b = new Vector2(vb.x, vb.z), c = new Vector2(vc.x, vc.z);
                float cross = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
                if (cross >= 0f) throw new InvalidOperationException("Triangle must face up in XZ.");
                area -= cross * 0.5f;
            }
            if (Mathf.Abs(area - expectedArea) > 0.0001f) throw new InvalidOperationException("Incorrect triangulated area.");
        }
    }
}
