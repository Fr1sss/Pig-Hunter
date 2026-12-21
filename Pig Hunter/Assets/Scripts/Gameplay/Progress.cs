using UnityEngine;

namespace PigHunter.Gameplay
{
    public static class Progress
    {
        public static int Balance => PlayerPrefs.GetInt("Crystals"); // получаем баланс игрока
        public static int Unlocked => PlayerPrefs.GetInt("Unlocked", 1); // получаем номер открытого уровня

        public static void Collect()
        {
            PlayerPrefs.SetInt("Crystals", Balance + 1); 
            PlayerPrefs.Save();
        }

        public static void Unlock(int level)
        {
            if (level <= Unlocked) return;
            PlayerPrefs.SetInt("Unlocked", level);
            PlayerPrefs.Save();
        }

        public static int Selected(int category) => PlayerPrefs.GetInt($"Skin.{category}"); // получаем номер выбранной категории

        public static bool Owned(int category, int style) =>
            style == 0 || PlayerPrefs.HasKey($"Owned.{category}.{style}"); // если дефолтный скин или есть не дефолтный, то игроку доступен

        public static void Select(int category, int style, int price) // метод покупки
        {
            if (!Owned(category, style))
            {
                if (Balance < price || price < 0) return;
                PlayerPrefs.SetInt("Crystals", Balance - price);
                PlayerPrefs.SetInt($"Owned.{category}.{style}", 1); // ставим значение "куплен" через "1" в конце
            }
            PlayerPrefs.SetInt($"Skin.{category}", style);
            PlayerPrefs.Save();
        }
    }
}
