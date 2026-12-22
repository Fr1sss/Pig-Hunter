using PigHunter.Gameplay;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;

namespace PigHunter.AR
{
    public sealed class ARSpaceUI : MonoBehaviour
    {
        [SerializeField] private AudioSource clickSound; // звук нажатия
        [SerializeField] private RectTransform safeArea; // безопасная область экрана
        [SerializeField] private RectTransform preparationPanel; // панель подготовки
        [SerializeField] private GameObject heightPanel; // панель настройки высоты
        [SerializeField] private Text statusText; // подсказки и счёт
        [SerializeField] private RectTransform menuButton; // кнопка меню
        [SerializeField] private Slider heightSlider; // высота зоны
        [SerializeField] private ARSurfaceDrawing drawing; // рисование зон
        [SerializeField] private Button drawingButton; // кнопка рисования
        [SerializeField] private Sprite finishDrawingSprite; // значок завершения рисования
        [SerializeField] private Button startHuntButton; // кнопка начала охоты
        [SerializeField] private PigHunt spawner; // управление охотой
        [SerializeField] private Text resultText; // итог уровня

        [SerializeField] private GameObject mainMenu; // главное меню
        [SerializeField] private GameObject session; // объект AR сессии
        [SerializeField] private SlingshotController slingshot; // управление рогаткой
        [SerializeField] private GameObject levelsPanel; // панель выбора уровня
        [SerializeField] private Button levelTemplate; // шаблон кнопки уровня
        [SerializeField] private GameObject shopPanel; // панель магазина
        [SerializeField] private Text balance; // количество кристаллов
        [SerializeField] private Button[] items; // кнопки товаров
        [SerializeField, Min(1)] private int standardPrice = 3; // цена обычного скина
        [SerializeField, Min(1)] private int premiumPrice = 6; // цена премиум скина
        [SerializeField] private Button next; // кнопка следующего уровня
        [SerializeField] private Slider musicVolume; // громкость музыки
        [SerializeField] private Slider effectsVolume; // громкость эффектов
        [SerializeField] private AudioSource music; // фоновая музыка
        [SerializeField] private AudioSource[] effects; // звуковые эффекты
        [SerializeField] private Sprite[] levelLabels; // картинки с номерами уровней
        private Button[] levels; // кнопки уровней

        public bool InMenu => mainMenu.activeSelf;

        private void Awake()
        {
            musicVolume.value = PlayerPrefs.GetFloat("MusicVolume", music.volume);
            effectsVolume.value = PlayerPrefs.GetFloat("EffectsVolume", 1f);
            musicVolume.onValueChanged.AddListener(SetMusic);
            effectsVolume.onValueChanged.AddListener(SetEffects);
            SetMusic(musicVolume.value);
            SetEffects(effectsVolume.value);
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            levels = new Button[spawner.LevelCount];
            for (int i = 0; i < levels.Length; i++)
            {
                int index = i;
                var button = i == 0 ? levelTemplate : Instantiate(levelTemplate, levelTemplate.transform.parent);
                button.onClick.AddListener(() => Play(index));
                levels[i] = button;
            }
            for (int i = 0; i < items.Length; i++)
            {
                int index = i;
                items[i].onClick.AddListener(() => SelectStyle(index));
            }
        }

        public void SaveVolume() => PlayerPrefs.Save();

        private void SetMusic(float value)
        {
            music.volume = value;
            PlayerPrefs.SetFloat("MusicVolume", value);
        }

        private void SetEffects(float value)
        {
            foreach (var source in effects) source.volume = value;
            PlayerPrefs.SetFloat("EffectsVolume", value);
        }

        public void Levels()
        {
            levelsPanel.SetActive(true);
            for (int i = 0; i < levels.Length; i++)
            {
                bool open = i < Progress.Unlocked;
                levels[i].interactable = open;
                var label = levels[i].transform.Find("Caption").GetComponent<Image>();
                label.sprite = levelLabels[i];
                label.color = open ? Color.white : Color.gray;
            }
        }

        private int Price(int index) => index % 3 == 1 ? standardPrice : premiumPrice;

        private void SelectStyle(int index)
        {
            clickSound.Play();
            Progress.Select(index / 3, index % 3, Price(index));
            Shop();
        }

        public void Shop()
        {
            shopPanel.SetActive(true);
            balance.text = $"Кристаллы   {Progress.Balance}";
            for (int i = 0; i < items.Length; i++)
            {
                bool owned = Progress.Owned(i / 3, i % 3);
                bool selected = Progress.Selected(i / 3) == i % 3;
                string action = selected ? "Выбрано" : owned ? "Выбрать" : $"Купить · {Price(i)}";
                items[i].GetComponentInChildren<Text>().text = Cosmetics.Names[i] + "\n" + action;
                items[i].image.color = selected ? new Color(0.13f, 0.53f, 0.32f) : new Color(0.05f, 0.23f, 0.35f);
                items[i].interactable = owned || Progress.Balance >= Price(i);
            }
        }

        public void Play(int index)
        {
            clickSound.Play();
            levelsPanel.SetActive(false);
            mainMenu.SetActive(false);
            session.SetActive(true);
            GetComponent<Canvas>().enabled = true;
            GetComponent<GraphicRaycaster>().enabled = true;
            slingshot.RefreshStyle();
            drawing.EndEdit();
            spawner.Prepare(index);
            drawing.ShowZones(true);
        }

        public void Menu()
        {
            drawing.EndEdit();
            spawner.Prepare(spawner.Number - 1);
            drawing.ShowZones(false);
            mainMenu.SetActive(true);
            GetComponent<GraphicRaycaster>().enabled = false;
            GetComponent<Canvas>().enabled = false;
        }

        public void Retry() => Play(spawner.Number - 1);
        public void Next() => Play(spawner.Number);
        private void Update()
        {
            if (InMenu) return;
            Rect area = Screen.safeArea;
            Vector2 screenSize = new Vector2(Screen.width, Screen.height);
            safeArea.anchorMin = area.min / screenSize;
            safeArea.anchorMax = area.max / screenSize;
            preparationPanel.gameObject.SetActive(!spawner.Started);
            statusText.transform.parent.gameObject.SetActive(!spawner.Finished);
            resultText.transform.parent.gameObject.SetActive(spawner.Finished);
            if (spawner.Finished)
            {
                next.gameObject.SetActive(spawner.Won && spawner.Number < spawner.LevelCount);
                resultText.text = (spawner.Won ? "Вы выиграли!" : "Вы проиграли") +
                    $"\nУровень {spawner.Number}   ·   Пиги {spawner.Kills}/{spawner.Target}";
            }
            else if (spawner.Hunting)
            {
                statusText.text = $"Уровень {spawner.Number}   ·   {spawner.SecondsLeft} с   ·   Пиги {spawner.Kills}/{spawner.Target}\n" +
                    $"Птицы {spawner.Birds}   ·   Кристаллы {Progress.Balance}";
            }
            else
            {
                drawingButton.image.overrideSprite = drawing.CanFinishDrawing ? finishDrawingSprite : null;
                startHuntButton.interactable = drawing.CanStartHunt;
                string message = ARSession.state == ARSessionState.SessionTracking && drawing.Hint != null
                    ? drawing.Hint : ArStatusMessage();
                statusText.text = $"Уровень {spawner.Number}   ·   Зоны {spawner.Zones.Count}\n{message}";
            }
        }

        private static string ArStatusMessage() => ARSession.state switch
        {
            ARSessionState.Unsupported => "Устройство не поддерживает AR.",
            ARSessionState.NeedsInstall or ARSessionState.Installing => "Установите сервисы Google Play для AR.",
            ARSessionState.SessionTracking => "AR готова",
            _ => "Подготовка AR…"
        };

        public bool Contains(Vector2 screenPosition) =>
            (preparationPanel.gameObject.activeSelf && RectTransformUtility.RectangleContainsScreenPoint(preparationPanel, screenPosition))
            || RectTransformUtility.RectangleContainsScreenPoint(menuButton, screenPosition)
            || (heightPanel.activeSelf && (RectTransformUtility.RectangleContainsScreenPoint((RectTransform)heightPanel.transform, screenPosition)
                || RectTransformUtility.RectangleContainsScreenPoint((RectTransform)heightPanel.transform.GetComponentInChildren<Button>().transform, screenPosition)));

        public void Exit()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            // Скрываем окно до завершения AR-сессии.
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            activity.Call<bool>("moveTaskToBack", true);
#endif
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public void SetHeight(float value) => heightSlider.SetValueWithoutNotify(value);

        public void ShowHeight(bool visible)
        {
            heightPanel.SetActive(visible);
            heightSlider.SetValueWithoutNotify(0);
        }
    }
}
