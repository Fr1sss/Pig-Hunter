using System.Collections.Generic;
using PigHunter.Gameplay;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace PigHunter.AR
{
    [RequireComponent(typeof(ARSurfaceMemory), typeof(ARRaycastManager))]
    public sealed class PigHunt : MonoBehaviour
    {
        [System.Serializable]
        public struct Level
        {
            [Min(1)] public int pigs, seconds, birds;
            [Min(0)] public int crystals;

            // задаёт параметры уровня
            public Level(int pigs, int seconds, int birds)
            {
                this.pigs = pigs;
                this.seconds = seconds;
                this.birds = birds;
                crystals = Mathf.CeilToInt(pigs / 3f);
            }
        }

        [SerializeField] private Level[] levels =
        {
            new(3,45,10), new(4,45,11), new(5,40,12), new(6,40,13), new(7,35,14),
            new(8,35,15), new(9,30,16), new(10,30,17), new(11,30,18), new(12,30,19)
        };
        [SerializeField] private GameObject pigPrefab;
        [SerializeField] private GameObject crystalPrefab;
        [SerializeField, Range(0, 1)] private float crystalChance = 0.5f;
        [SerializeField, Min(0.1f)] private float spawnCooldown = 1.5f;
        [SerializeField] private AudioSource pigHitSound;
        [SerializeField] private AudioSource crystalHitSound;
        [SerializeField] private AudioSource victorySound;
        [SerializeField] private AudioSource defeatSound;

        private readonly List<GameObject> zones = new();
        private readonly List<GameObject> unvisited = new();
        private readonly List<GameObject> previews = new();
        private readonly List<Rigidbody> shots = new();
        private readonly List<ARRaycastHit> hits = new();
        private ARSurfaceMemory memory;
        private ARRaycastManager raycasts;
        private GameObject group, lastZone, crystal;
        private int groupLeft, crystalsLeft;
        private float deadline, nextGroup;
        private int selected;

        // настройки выбранного уровня
        public Level Current => levels[selected];
        // сколько пигов нужно сбить
        public int Target => Mathf.Max(Current.pigs, zones.Count);
        // номер выбранного уровня
        public int Number => selected + 1;
        // количество уровней
        public int LevelCount => levels.Length;
        // идёт ли охота
        public bool Hunting { get; private set; }
        // завершена ли охота
        public bool Finished { get; private set; }
        // началась ли охота
        public bool Started => Hunting || Finished;
        // пройден ли уровень
        public bool Won => Finished && Kills == Target;
        // количество сбитых пигов
        public int Kills { get; private set; }
        // остаток птиц
        public int Birds { get; private set; }
        // сколько секунд осталось
        public int SecondsLeft => Mathf.Max(0, Mathf.CeilToInt(deadline - Time.time));
        // можно ли стрелять
        public bool CanShoot => Hunting && Time.time < deadline && Birds > 0;
        // список игровых зон
        public IReadOnlyList<GameObject> Zones => zones;

        // получает компоненты AR
        private void Awake()
        {
            memory = GetComponent<ARSurfaceMemory>();
            raycasts = GetComponent<ARRaycastManager>();
        }

        // добавляет зону
        public void AddZone(GameObject zone)
        {
            zones.Add(zone);
            previews.Add(CreateGroup(zone, 1, Current.crystals > 0 && crystalChance > 0));
        }

        // удаляет зону
        public void RemoveZone(GameObject zone)
        {
            int index = zones.IndexOf(zone);
            if (previews.Count > 0) previews.RemoveAt(index);
            zones.RemoveAt(index);
            memory.Forget(zone);
        }

        // очищает уровень, сохраняя зоны и якоря
        public void ExitLevel()
        {
            ClearRound();
            Hunting = Finished = false;
            foreach (var preview in previews) Destroy(preview);
            previews.Clear();
        }

        // готовит зоны к уровню
        public void Prepare(int index)
        {
            ExitLevel();
            selected = index;
            foreach (var zone in zones)
                previews.Add(CreateGroup(zone, 1, Current.crystals > 0 && crystalChance > 0));
        }

        // запускает охоту
        public void StartHunt()
        {
            if (Started || zones.Count == 0) return;
            foreach (var preview in previews) preview.SetActive(false);
            Hunting = true;
            Kills = 0;
            unvisited.Clear();
            Birds = Current.birds + (Target - Current.pigs);
            crystalsLeft = Current.crystals;
            deadline = Time.time + Current.seconds;
            nextGroup = Time.time + spawnCooldown;
        }

        // обновляет ход охоты
        private void Update()
        {
            bool tracking = ARSession.state == ARSessionState.SessionTracking;
            if (!Started)
            {
                for (int i = 0; i < previews.Count; i++)
                    previews[i].SetActive(tracking && memory.IsTracked(zones[i]));
                return;
            }
            if (!Hunting) return;
            shots.RemoveAll(bird => bird == null);
            // Последняя птица ещё может принести победу или вернуть выстрел.
            if (Time.time >= deadline || (Birds == 0 && shots.Count == 0))
            {
                Finish();
                return;
            }
            if (group != null)
            {
                group.SetActive(tracking && memory.IsTracked(lastZone));
                return;
            }
            if (!tracking || Time.time < nextGroup) return;

            if (unvisited.Count == 0) unvisited.AddRange(zones);
            var available = unvisited.FindAll(memory.IsTracked);
            if (available.Count == 0) return;
            if (available.Count > 1) available.Remove(lastZone);
            lastZone = available[Random.Range(0, available.Count)];
            unvisited.Remove(lastZone);
            // Оставляем хотя бы одного пига для каждой следующей зоны.
            int limit = Mathf.Clamp(Target - Kills - unvisited.Count, 1, 3);
            groupLeft = Random.Range(1, limit + 1);
            bool bonus = crystalsLeft > 0 && Random.value < crystalChance;
            if (bonus) crystalsLeft--;
            group = CreateGroup(lastZone, groupLeft, bonus);
        }

        // создаёт группу пигов
        private GameObject CreateGroup(GameObject zone, int count, bool bonus)
        {
            var root = new GameObject("Group");
            root.transform.SetParent(zone.transform, false);
            int corner = Random.Range(0, 4);
            for (int i = 0; i < count; i++)
            {
                float x = (corner & 1) == 0 ? -0.28f : 0.28f;
                float z = (corner & 2) == 0 ? -0.28f : 0.28f;
                var pig = Place(pigPrefab, root.transform, x, z, 0.22f);
                pig.GetComponentInChildren<PigController>().Setup(this);
                corner = (corner + 1) % 4;
            }
            if (bonus)
            {
                var gem = Place(crystalPrefab, root.transform, 0, 0, 0.176f);
                if (Hunting) crystal = gem;
            }
            return root;
        }

        // размещает объект в зоне
        private static GameObject Place(GameObject prefab, Transform parent, float x, float z, float size)
        {
            Vector3 scale = parent.lossyScale;
            size *= Mathf.Min(1f, Mathf.Min(scale.x, scale.z) / 0.65f);
            var item = Instantiate(prefab, parent, false);
            item.transform.localPosition = new Vector3(x, size / 2 + 0.055f, z);
            item.transform.localScale = new Vector3(size / scale.x, size, size / scale.z);
            return item;
        }

        // учитывает запущенную птицу
        public void Launch(Rigidbody bird)
        {
            Birds--;
            shots.Add(bird);
            bird.GetComponent<Projectile>().Hunt = this;
        }

        // обрабатывает попадание птицы
        public void Hit(GameObject target, Rigidbody bird)
        {
            if (!Hunting || Time.time >= deadline || !target.activeInHierarchy || !shots.Remove(bird)) return;
            bird.gameObject.SetActive(false);
            Destroy(bird.gameObject);
            var pig = target.GetComponent<PigController>();
            if (target != crystal && pig == null) return;
            if (target == crystal)
            {
                crystalHitSound.PlayOneShot(crystalHitSound.clip);
                crystal.SetActive(false);
                Birds++;
                Progress.Collect();
                return;
            }
            pigHitSound.PlayOneShot(pigHitSound.clip);
            pig.Hide();
            Kills++;
            groupLeft--;
            if (groupLeft > 0) return;
            group.SetActive(false);
            Destroy(group);
            group = null;
            crystal = null;
            nextGroup = Time.time + spawnCooldown;
            if (Kills == Target) Finish();
        }

        // завершает охоту
        private void Finish()
        {
            Hunting = false;
            Finished = true;
            ClearRound();
            if (Won) Progress.Unlock(Mathf.Min(Number + 1, LevelCount));
            (Won ? victorySound : defeatSound).Play();
        }

        // удаляет объекты раунда
        private void ClearRound()
        {
            if (group != null) group.SetActive(false);
            Destroy(group);
            group = lastZone = crystal = null;
            foreach (var bird in shots)
                if (bird != null) Destroy(bird.gameObject);
            shots.Clear();
        }

        // проверяет место для прыжка
        public bool HasClearance(Vector3 centre, float rise)
        {
            var camera = Camera.main;
            // Проверяем глубину за объёмом прыжка. Без данных прыжок пропускаем.
            for (int row = 1; row <= 5; row++)
            for (int column = -1; column <= 1; column++)
            {
                Vector3 point = centre + Vector3.up * ((rise + 0.11f) * row / 5)
                    + camera.transform.right * (column * 0.1f);
                Vector3 pixel = camera.WorldToScreenPoint(point);
                if (pixel.z <= 0 || !camera.pixelRect.Contains(pixel)
                    || !raycasts.Raycast(pixel, hits, TrackableType.Depth)
                    || hits[0].distance < Vector3.Distance(camera.transform.position, point) + 0.11f)
                    return false;
            }
            return true;
        }
    }
}
