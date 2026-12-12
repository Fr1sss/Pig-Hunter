using System.Collections;
using Unity.Collections;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
#if UNITY_ANDROID
using UnityEngine.XR.ARCore;
#endif

namespace PigHunter.AR
{
    /// <summary>Selects the widest physical lens exposed by ARCore, without distorting AR projection.</summary>
    [RequireComponent(typeof(ARCameraManager))]
    public sealed class ARCameraSelection : MonoBehaviour
    {
        [SerializeField] private bool preferWideAngle = true;

        private IEnumerator Start()
        {
            if (!preferWideAngle) yield break;
#if UNITY_ANDROID && !UNITY_EDITOR
            var cameraManager = GetComponent<ARCameraManager>();
            var session = FindFirstObjectByType<ARSession>(FindObjectsInactive.Include);
            while (ARSession.state != ARSessionState.SessionTracking)
                yield return null;
            if (!preferWideAngle || session == null || session.subsystem == null) yield break;
            using (var configs = cameraManager.GetConfigurations(Allocator.Temp))
            {
                if (configs.Length == 0) yield break;
                if (!(session.subsystem is ARCoreSessionSubsystem coreSession)) yield break;
                var nativeSession = coreSession.session;
                var selected = cameraManager.currentConfiguration;
                if (!selected.HasValue) selected = configs[0];
                float widest = -1f;
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var manager = activity.Call<AndroidJavaObject>("getSystemService", "camera"))
                using (var characteristicsType = new AndroidJavaClass("android.hardware.camera2.CameraCharacteristics"))
                {
                    foreach (var config in configs)
                    {
                        string id = config.AsArCameraConfig().GetCameraId(nativeSession);
                        float fov = GetDiagonalFov(manager, characteristicsType, id);
                        Debug.Log($"[ARCameraSelection] ARCore camera={id}, diagonalFov={fov:F1}, config={config}");
                        // Keep the current mode on equal FOV: resolution/FPS changes do not mean a wider lens.
                        if (fov > widest + 0.1f)
                        {
                            widest = fov;
                            selected = config;
                        }
                        if (cameraManager.currentConfiguration.HasValue && config.Equals(cameraManager.currentConfiguration.Value)
                            && Mathf.Abs(fov - widest) < 0.1f) selected = config;
                    }
                    if (selected.HasValue && !selected.Equals(cameraManager.currentConfiguration))
                        cameraManager.currentConfiguration = selected;
                    Debug.Log($"[ARCameraSelection] Selected widest supported lens: camera={selected.Value.AsArCameraConfig().GetCameraId(nativeSession)}, diagonalFov={widest:F1}");
                }
            }
#else
            yield break;
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private static float GetDiagonalFov(AndroidJavaObject manager, AndroidJavaClass keys, string id)
        {
            try
            {
                using (var info = manager.Call<AndroidJavaObject>("getCameraCharacteristics", id))
                using (var focalKey = keys.GetStatic<AndroidJavaObject>("LENS_INFO_AVAILABLE_FOCAL_LENGTHS"))
                using (var sizeKey = keys.GetStatic<AndroidJavaObject>("SENSOR_INFO_PHYSICAL_SIZE"))
                using (var size = info.Call<AndroidJavaObject>("get", sizeKey))
                {
                    using var focalObject = info.Call<AndroidJavaObject>("get", focalKey);
                    float[] focal = AndroidJNI.FromFloatArray(focalObject.GetRawObject());
                    if (focal == null || focal.Length == 0 || focal[0] <= 0f) return -1f;
                    float width = size.Call<float>("getWidth");
                    float height = size.Call<float>("getHeight");
                    return 2f * Mathf.Atan(Mathf.Sqrt(width * width + height * height) / (2f * focal[0])) * Mathf.Rad2Deg;
                }
            }
            catch (System.Exception exception)
            {
                Debug.LogWarning($"[ARCameraSelection] Cannot read lens {id}: {exception.Message}");
                return -1f;
            }
        }
#endif
    }
}
