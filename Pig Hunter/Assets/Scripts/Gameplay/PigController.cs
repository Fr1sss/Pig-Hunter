using PigHunter.AR;
using UnityEngine;

namespace PigHunter.Gameplay
{
    public sealed class PigController : MonoBehaviour
    {
        [SerializeField] private GameObject pig;
        private Animation jump;
        private PigHunt hunt;
        private float checkTime;

        // настраивает анимацию и вид пига
        public void Setup(PigHunt owner)
        {
            hunt = owner;
            jump = pig.GetComponent<Animation>();
            jump.playAutomatically = false;
            jump.Stop();
            Cosmetics.Apply(gameObject, Cosmetics.Pig);
        }

        // запускает прыжок при наличии места
        private void Update()
        {
            if (hunt == null || !hunt.Hunting || jump.isPlaying || Time.time < checkTime) return;
            checkTime = Time.time + 1.5f;
            if (!hunt.HasClearance(transform.position, 0.71f)) return;
            var state = jump[jump.clip.name];
            state.wrapMode = WrapMode.Once;
            // В начале клипа уже записана пауза. Проверяем место прямо перед прыжком.
            jump.Play();
            state.time = 1.5f;
            checkTime += state.length - 1.5f;
        }

        // скрывает пига
        public void Hide() => pig.SetActive(false);
    }
}
