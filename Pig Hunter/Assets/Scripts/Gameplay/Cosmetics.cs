using UnityEngine;

namespace PigHunter.Gameplay
{
    public static class Cosmetics
    {
        public const int Sling = 0, Bird = 1, Pig = 2;
        private static readonly string[] Materials = { "Slingshot", "RedBird", "GreenPig" };
        public static readonly string[] Names =
        {
            "Классика", "Янтарь", "Ледник",
            "Красная", "Вишня", "Закат",
            "Зелёный", "Мята", "Король"
        };
        public static readonly Color[] Colors =
        {
            Color.white, new(1.7f, 1.05f, 0.22f), new(0.35f, 1.5f, 3f), // рогатка
            Color.white, new(0.56f, 0.3f, 1.2f), new(1.6f, 1.4f, 0.35f), // птица
            Color.white, new(0.4f, 1f, 2.8f), new(1.5f, 0.95f, 0.45f) // пиг
        };

        // применяет выбранное оформление
        public static void Apply(GameObject model, int category)
        {
            int style = Progress.Selected(category);
            var properties = new MaterialPropertyBlock(); // контейнер для параметров материала
            properties.SetColor("_BaseColor", Colors[category * 3 + style]); // устанавливаем скин на нужную категорию
            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true)) // находим компоненты Renderer на модели и ее дочерних объектах
            {
                if (renderer.sharedMaterial != null && renderer.sharedMaterial.name == Materials[category]) // есть материла И имя материала совпадает с именем в массиве Materials
                    renderer.SetPropertyBlock(properties); // передаем компоненту подготовленные параметры цвета
            }
            if (category == Pig) model.transform.Find("Crown").gameObject.SetActive(style == 2);
        }
    }
}
