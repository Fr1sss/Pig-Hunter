using UnityEngine;
using UnityEngine.InputSystem;
using PigHunter.AR;

namespace PigHunter.Gameplay
{
    // Positions the view model using the actual AR projection, including changes in camera FOV.
    [ExecuteAlways]
    [DefaultExecutionOrder(-100)]
    public sealed class SlingshotController : MonoBehaviour
    {
        [SerializeField] private Camera arCamera;
        [SerializeField] private Transform visual;
        [SerializeField] private Vector2 viewportPosition = new Vector2(0.5f, 0.31f);
        [SerializeField, Range(0.05f, 0.5f)] private float viewportHeight = 0.22f;
        [SerializeField, Min(0.2f)] private float cameraDistance = 0.5f;
        [SerializeField, Min(0.001f)] private float modelHeight = 0.225014f;
        [SerializeField] private ARSurfaceDrawing surfaceDrawing;
        [SerializeField] private Transform pouch;
        [SerializeField] private Transform[] rubberBones;
        [SerializeField, Range(0.02f, 0.3f)] private float fullPullViewportY = 0.066f;
        [SerializeField] private Vector3 pouchCenterLocal = new Vector3(-0.000125738f, -0.003141337f, -0.08299524f);
        private Vector3 pouchRest;
        private Vector3[] rubberRest;
        private Vector2 pressPosition;
        private bool pulling;
        public bool ConsumesTouch { get; private set; }
        public float PullAmount { get; private set; }

        private void OnEnable()
        {
            if (pouch != null) pouchRest = pouch.localPosition;
            rubberRest = new Vector3[rubberBones == null ? 0 : rubberBones.Length];
            for (int i = 0; i < rubberRest.Length; i++)
                if (rubberBones[i] != null) rubberRest[i] = rubberBones[i].localPosition;
            Application.onBeforeRender += UpdatePlacement;
        }

        private void OnDisable()
        {
            Application.onBeforeRender -= UpdatePlacement;
            ResetPull();
            ConsumesTouch = false;
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) ResetPull();
        }

        private void Update()
        {
            if (!Application.isPlaying) return;
            ConsumesTouch = false;
            if (surfaceDrawing == null || !surfaceDrawing.CanUseSlingshot || arCamera == null)
            {
                ResetPull();
                return;
            }

            Vector2 position;
            bool pressed, held, released, canceled = false;
            if (Touchscreen.current != null)
            {
                var touch = Touchscreen.current.primaryTouch;
                position = touch.position.ReadValue();
                pressed = touch.press.wasPressedThisFrame;
                held = touch.press.isPressed;
                released = touch.press.wasReleasedThisFrame;
                int fingers = 0;
                foreach (var finger in Touchscreen.current.touches)
                    if (finger.press.isPressed) fingers++;
                canceled = fingers > 1 || touch.phase.ReadValue() == UnityEngine.InputSystem.TouchPhase.Canceled;
            }
            else if (Mouse.current != null)
            {
                position = Mouse.current.position.ReadValue();
                pressed = Mouse.current.leftButton.wasPressedThisFrame;
                held = Mouse.current.leftButton.isPressed;
                released = Mouse.current.leftButton.wasReleasedThisFrame;
            }
            else return;

            if (pulling)
            {
                ConsumesTouch = true;
                if (canceled || released || !held) ResetPull();
                else ApplyPull(Mathf.Clamp01((pressPosition.y - position.y) /
                    Mathf.Max(1f, arCamera.WorldToScreenPoint(RestPouchPosition()).y
                        - arCamera.ViewportToScreenPoint(new Vector3(0.5f, fullPullViewportY, 1f)).y)));
                return;
            }

            if (!pressed || canceled || pouch == null) return;
            Vector3 screen = arCamera.WorldToScreenPoint(RestPouchPosition());
            float grabRadius = Screen.height * viewportHeight * 0.3f;
            if (Vector2.Distance(position, new Vector2(screen.x, screen.y)) > grabRadius) return;
            pulling = true;
            ConsumesTouch = true;
            pressPosition = position;
        }

        private void ApplyPull(float amount)
        {
            PullAmount = amount;
            Vector3 offset = Vector3.zero;
            if (pouch != null && arCamera != null)
            {
                // Set the visible pouch endpoint in screen space, independent of AR camera FOV.
                Vector3 rest = RestPouchPosition();
                Vector3 viewport = arCamera.WorldToViewportPoint(rest);
                Vector3 target = arCamera.ViewportToWorldPoint(new Vector3(viewport.x, fullPullViewportY, viewport.z));
                offset = (target - rest) * amount;
            }
            if (pouch != null) pouch.localPosition = pouchRest + pouch.parent.InverseTransformVector(offset);
            if (rubberRest == null) return;
            for (int i = 0; i < rubberRest.Length; i++)
                if (rubberBones[i] != null)
                    rubberBones[i].localPosition = rubberRest[i] + rubberBones[i].parent.InverseTransformVector(offset * 0.5f);
        }

        private Vector3 RestPouchPosition()
        {
            return pouch.parent.TransformPoint(pouchRest
                + pouch.localRotation * Vector3.Scale(pouch.localScale, pouchCenterLocal));
        }

        private void ResetPull()
        {
            pulling = false;
            ApplyPull(0f);
        }

        private void LateUpdate()
        {
            UpdatePlacement();
        }

        private void UpdatePlacement()
        {
            if (arCamera == null || visual == null) return;

            float distance = Mathf.Max(cameraDistance, arCamera.nearClipPlane + 0.1f);
            transform.position = arCamera.ViewportToWorldPoint(new Vector3(viewportPosition.x, viewportPosition.y, distance));
            transform.rotation = arCamera.transform.rotation;
            Vector3 bottom = arCamera.ViewportToWorldPoint(new Vector3(0.5f, 0f, distance));
            Vector3 top = arCamera.ViewportToWorldPoint(new Vector3(0.5f, 1f, distance));
            visual.localScale = Vector3.one * (Vector3.Distance(bottom, top) * viewportHeight / Mathf.Max(0.001f, modelHeight));
            ApplyPull(PullAmount);
        }
    }
}
