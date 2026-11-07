using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;

namespace PigHunter.AR
{
    /// <summary>Shows real AR session state and keeps the overlay inside the phone's safe area.</summary>
    public sealed class ARSessionStatus : MonoBehaviour
    {
        [SerializeField] private Text statusLabel;
        [SerializeField] private RectTransform safeArea;

        private Rect lastSafeArea;
        private Vector2Int lastScreenSize;

        private void Awake()
        {
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
        }

        private void Update()
        {
            UpdateSafeArea();
            if (statusLabel == null) return;

            string message = GetStatusMessage();
            if (statusLabel.text != message) statusLabel.text = message;
            statusLabel.color = ARSession.state == ARSessionState.SessionTracking
                ? new Color(0.55f, 1f, 0.65f) : Color.white;
        }

        private void UpdateSafeArea()
        {
            if (safeArea == null || Screen.width == 0 || Screen.height == 0) return;
            Rect area = Screen.safeArea;
            var size = new Vector2Int(Screen.width, Screen.height);
            if (area == lastSafeArea && size == lastScreenSize) return;
            lastSafeArea = area;
            lastScreenSize = size;
            safeArea.anchorMin = new Vector2(area.xMin / Screen.width, area.yMin / Screen.height);
            safeArea.anchorMax = new Vector2(area.xMax / Screen.width, area.yMax / Screen.height);
            safeArea.offsetMin = Vector2.zero;
            safeArea.offsetMax = Vector2.zero;
        }

        private static string GetStatusMessage()
        {
#if UNITY_EDITOR
            if (Application.isEditor)
                return "Предпросмотр в редакторе\nПроверяйте камеру и трекинг на Android-смартфоне.";
#elif UNITY_ANDROID
            if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Camera))
                return "Нужен доступ к камере\nРазрешите его в запросе Android или в настройках приложения.";
#endif
            switch (ARSession.state)
            {
                case ARSessionState.Unsupported:
                    return "AR недоступна\nПроверьте поддержку ARCore и сервисы Google Play для AR.";
                case ARSessionState.CheckingAvailability:
                    return "Проверяем поддержку AR…";
                case ARSessionState.NeedsInstall:
                case ARSessionState.Installing:
                    return "Нужны сервисы Google Play для AR\nСледуйте инструкциям Android для установки или обновления.";
                case ARSessionState.Ready:
                    return "Запускаем AR-камеру…";
                case ARSessionState.SessionInitializing:
                    return GetTrackingHint();
                case ARSessionState.SessionTracking:
                    return "AR готова\nПоложение телефона отслеживается.";
                default:
                    return "Подготовка AR…\nДержите камеру открытой и дождитесь запуска.";
            }
        }

        private static string GetTrackingHint()
        {
            switch (ARSession.notTrackingReason)
            {
                case UnityEngine.XR.ARSubsystems.NotTrackingReason.InsufficientLight:
                    return "Слишком темно\nПерейдите в хорошо освещённое место.";
                case UnityEngine.XR.ARSubsystems.NotTrackingReason.InsufficientFeatures:
                    return "Камере мало ориентиров\nНаведите её на предметы с заметной фактурой.";
                case UnityEngine.XR.ARSubsystems.NotTrackingReason.ExcessiveMotion:
                    return "Двигайте телефон медленнее\nДождитесь восстановления трекинга.";
                default:
                    return "Ищем ориентиры…\nМедленно осмотрите пространство камерой.";
            }
        }
    }
}
