using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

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
            return ARSession.state switch
            {
                ARSessionState.Unsupported => "AR недоступна\nПроверьте поддержку ARCore и сервисы Google Play для AR.",
                ARSessionState.CheckingAvailability => "Проверяем поддержку AR…",
                ARSessionState.NeedsInstall or ARSessionState.Installing =>
                    "Нужны сервисы Google Play для AR\nСледуйте инструкциям Android для установки или обновления.",
                ARSessionState.Ready => "Запускаем AR-камеру…",
                ARSessionState.SessionInitializing => GetTrackingHint(),
                ARSessionState.SessionTracking => "AR готова\nПоложение телефона отслеживается.",
                _ => "Подготовка AR…\nДержите камеру открытой и дождитесь запуска."
            };
        }

        private static string GetTrackingHint()
        {
            return ARSession.notTrackingReason switch
            {
                NotTrackingReason.InsufficientLight => "Слишком темно\nПерейдите в хорошо освещённое место.",
                NotTrackingReason.InsufficientFeatures => "Камере мало ориентиров\nНаведите её на предметы с заметной фактурой.",
                NotTrackingReason.ExcessiveMotion => "Двигайте телефон медленнее\nДождитесь восстановления трекинга.",
                _ => "Ищем ориентиры…\nМедленно осмотрите пространство камерой."
            };
        }
    }
}
