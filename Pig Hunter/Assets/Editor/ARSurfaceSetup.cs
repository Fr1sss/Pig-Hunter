using System;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace PigHunter.Editor
{
    public static class ARSurfaceSetup
    {
        [MenuItem("Pig Hunter/AR/Configure surface detection")]
        public static void Configure()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Stop Play Mode first.");
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (scene.path != ARProjectSetup.ScenePath || scene.isDirty)
                throw new InvalidOperationException("Open and save ARGame before configuring surfaces.");
            var origin = UnityEngine.Object.FindFirstObjectByType<XROrigin>();
            if (origin == null) throw new InvalidOperationException("XR Origin is missing.");
            if (origin.GetComponent<PigHunter.AR.ARSurfaceMemory>() == null)
                Undo.AddComponent<PigHunter.AR.ARSurfaceMemory>(origin.gameObject);
            var cameraObject = origin.Camera.gameObject;
            var depth = cameraObject.GetComponent<AROcclusionManager>();
            if (depth == null) depth = Undo.AddComponent<AROcclusionManager>(cameraObject);
            Undo.RecordObject(depth, "Enable automatic surface depth");
            depth.requestedEnvironmentDepthMode = EnvironmentDepthMode.Fastest;
            // Request measurements without hiding the user-drawn surface behind real objects.
            depth.requestedOcclusionPreferenceMode = OcclusionPreferenceMode.NoOcclusion;
            EditorUtility.SetDirty(depth);
            const string folder = "Assets/AR";
            if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets", "AR");
            const string boundaryPath = folder + "/PlaneBoundary.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(boundaryPath) == null)
            {
                var material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                material.SetColor("_BaseColor", new Color(0.2f, 1f, 0.5f));
                AssetDatabase.CreateAsset(material, boundaryPath);
            }
            var manager = origin.GetComponent<ARPlaneManager>();
            if (manager == null) manager = Undo.AddComponent<ARPlaneManager>(origin.gameObject);
            Undo.RecordObject(manager, "Configure AR surfaces");
            manager.requestedDetectionMode = PlaneDetectionMode.Horizontal;
            manager.planePrefab = null;
            EditorUtility.SetDirty(manager);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("Pig Hunter: horizontal surface detection configured.");
        }

        [MenuItem("Pig Hunter/AR/Configure drawn surfaces")]
        public static void ConfigureDrawing()
        {
            Configure();
            var origin = UnityEngine.Object.FindFirstObjectByType<XROrigin>();
            var drawing = origin.GetComponent<PigHunter.AR.ARSurfaceDrawing>();
            if (drawing == null) drawing = Undo.AddComponent<PigHunter.AR.ARSurfaceDrawing>(origin.gameObject);
            const string materialPath = "Assets/AR/DrawnSurface.mat";
            var fill = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (fill == null)
            {
                fill = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Drawn Surface" };
                fill.SetColor("_BaseColor", new Color(0.1f, 0.8f, 0.6f, 0.22f));
                fill.SetFloat("_Surface", 1f);
                fill.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                fill.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                fill.SetFloat("_ZWrite", 0f);
                fill.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                fill.SetOverrideTag("RenderType", "Transparent");
                fill.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                AssetDatabase.CreateAsset(fill, materialPath);
            }
            var serialized = new SerializedObject(drawing);
            serialized.FindProperty("boundaryMaterial").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<Material>("Assets/AR/PlaneBoundary.mat");
            serialized.FindProperty("surfaceMaterial").objectReferenceValue = fill;
            serialized.ApplyModifiedProperties();
            EditorSceneManager.MarkSceneDirty(origin.gameObject.scene);
            EditorSceneManager.SaveScene(origin.gameObject.scene);
            AssetDatabase.SaveAssets();
        }
    }
}
