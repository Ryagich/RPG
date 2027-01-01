using UnityEngine;

namespace CameraScripts
{
    /// <summary>Owns the gameplay camera's temporary sprint field-of-view offset.</summary>
    internal sealed class SprintCameraFieldOfView
    {
        private readonly Camera camera;
        private readonly SprintCameraConfig config;
        private float baseFieldOfView;
        private float currentOffset;
        private bool initialized;

        public SprintCameraFieldOfView(Camera camera, SprintCameraConfig config)
        {
            this.camera = camera;
            this.config = config;
        }

        public void Initialize()
        {
            if (camera == null) return;
            baseFieldOfView = camera.fieldOfView;
            initialized = true;
        }

        public void Tick(bool isSprinting, float deltaTime)
        {
            if (!initialized || camera == null || config == null || deltaTime <= 0f) return;

            float targetOffset = config.Enabled && isSprinting
                ? Mathf.Max(0f, config.FieldOfViewIncrease)
                : 0f;
            float smoothTime = targetOffset > currentOffset ? config.EnterSmoothTime : config.ExitSmoothTime;
            float blend = 1f - Mathf.Exp(-deltaTime / Mathf.Max(0.01f, smoothTime));
            currentOffset = Mathf.Lerp(currentOffset, targetOffset, blend);
            camera.fieldOfView = Mathf.Clamp(baseFieldOfView + currentOffset, 1f, 179f);
        }

        public void Dispose()
        {
            if (initialized && camera != null) camera.fieldOfView = baseFieldOfView;
            currentOffset = 0f;
            initialized = false;
        }
    }
}
