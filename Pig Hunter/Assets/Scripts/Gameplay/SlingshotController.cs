using UnityEngine;
using UnityEngine.InputSystem;
using PigHunter.AR;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace PigHunter.Gameplay
{
    [DefaultExecutionOrder(-100)]
    public sealed class SlingshotController : MonoBehaviour
    {
        private const float MinimumPullToShoot = 0.01f;

        [SerializeField] private Camera arCamera;
        [SerializeField] private Transform visual;
        [SerializeField] private ARSurfaceDrawing surfaceDrawing;
        [SerializeField] private Transform restGrip;
        [SerializeField] private Transform fullGrip;
        [SerializeField] private AnimationClip drawPose;
        [SerializeField] private float fullPullViewportY = 0.066f;
        [SerializeField] private float grabRadius = 0.0792f;
        [SerializeField] private LineRenderer trajectory;
        [SerializeField] private Rigidbody projectilePrefab;
        [SerializeField, Min(1f)] private float projectileLifetime = 5f;
        [SerializeField, Min(0.1f)] private float maximumLaunchSpeed = 8f;
        [SerializeField, Min(0.1f)] private float trajectoryDuration = 0.42f;
        [SerializeField] private AudioSource shotSound;
        [SerializeField] private AudioSource pullSound;

        private bool pullSoundPlayed;
        private float? pressScreenY;
        private float pullFraction;

        // начальная скорость птицы
        private Vector3 LaunchVelocity => restGrip.forward * (maximumLaunchSpeed * pullFraction);
        // высота захвата на экране в пикселях
        private float GripScreenY => arCamera.WorldToScreenPoint(restGrip.position).y;
        // расстояние полного натяжения в пикселях
        private float FullPullDistancePixels => GripScreenY - Screen.height * fullPullViewportY;

        // обновляет оформление рогатки
        public void RefreshStyle()
        {
            Cosmetics.Apply(visual.gameObject, Cosmetics.Sling);
            Cosmetics.Apply(visual.gameObject, Cosmetics.Bird);
        }

        // сбрасывает натяжение при паузе
        private void OnApplicationPause(bool paused)
        {
            if (paused) CancelPull();
        }

        // возвращает рогатку в исходное положение
        private void OnDisable()
        {
            CancelPull();
            drawPose.SampleAnimation(visual.gameObject, 0);
            trajectory.enabled = false;
        }

        // сбрасывает натяжение при потере фокуса
        private void OnApplicationFocus(bool focused)
        {
            if (!focused) CancelPull();
        }

        // отменяет натяжение
        private void CancelPull()
        {
            pressScreenY = null;
            pullFraction = 0;
        }

        // обрабатывает натяжение и отпускание
        private void Update()
        {
            var pointer = Pointer.current;
            if (pointer == null || !surfaceDrawing.CanUseSlingshot
                || (pointer is Touchscreen touch && touch.primaryTouch.phase.ReadValue() == TouchPhase.Canceled))
            {
                CancelPull();
                return;
            }

            if (pressScreenY is not float startY)
            {
                if (!pointer.press.wasPressedThisFrame) return;
                Vector2 pressPosition = pointer.position.ReadValue();
                if (surfaceDrawing.OverUI(pressPosition)) return;
                Vector2 gripPosition = arCamera.WorldToScreenPoint(restGrip.position);
                if (Vector2.Distance(pressPosition, gripPosition) > Screen.height * grabRadius) return;
                pressScreenY = pressPosition.y;
                pullSoundPlayed = false;
                return;
            }

            if (!pointer.press.isPressed)
            {
                if (pointer.press.wasReleasedThisFrame && pullFraction > MinimumPullToShoot) Shoot();
                CancelPull();
                return;
            }

            float movement = startY - pointer.position.ReadValue().y;
            pullFraction = Mathf.Clamp01(movement / Mathf.Max(1, FullPullDistancePixels));
            if (!pullSoundPlayed && pullFraction > MinimumPullToShoot)
            {
                pullSoundPlayed = true;
                if (pullSound != null && pullSound.clip != null) pullSound.Play();
            }
        }

        // запускает птицу
        private void Shoot()
        {
            Rigidbody bird = Instantiate(projectilePrefab, restGrip.position, restGrip.rotation);
            bird.linearVelocity = LaunchVelocity;
            Cosmetics.Apply(bird.gameObject, Cosmetics.Bird);
            surfaceDrawing.Hunt.Launch(bird);
            if (shotSound != null && shotSound.clip != null) shotSound.Play();
            Destroy(bird.gameObject, projectileLifetime);
        }

        // обновляет рогатку и траекторию
        private void LateUpdate()
        {
            visual.gameObject.SetActive(surfaceDrawing.CanShowSlingshot);
            if (!surfaceDrawing.CanShowSlingshot)
            {
                trajectory.enabled = false;
                return;
            }

            // Корректируем позу по проекции, чтобы резинка доходила до заданной высоты на экране.
            float poseSpan = GripScreenY - arCamera.WorldToScreenPoint(fullGrip.position).y;
            drawPose.SampleAnimation(visual.gameObject, pullFraction * FullPullDistancePixels / Mathf.Max(0.001f, poseSpan));

            trajectory.enabled = pullFraction > MinimumPullToShoot && surfaceDrawing.CanUseSlingshot;
            if (!trajectory.enabled) return;

            Vector3 velocity = LaunchVelocity;
            for (int i = 0; i < trajectory.positionCount; i++)
            {
                float time = trajectoryDuration * pullFraction * i / (trajectory.positionCount - 1);
                trajectory.SetPosition(i, restGrip.position + velocity * time + Physics.gravity * (0.5f * time * time));
            }
        }
    }
}
