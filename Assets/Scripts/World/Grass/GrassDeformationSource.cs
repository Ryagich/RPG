using System;
using UnityEngine;
using VContainer.Unity;

namespace World.Grass
{
    public sealed class GrassDeformationSource : IStartable, IDisposable
    {
        private readonly CharacterController controller;
        private readonly GrassDeformationRegistry registry;
        private Vector3 previousPosition;
        private Vector3 lastDirection;
        private bool hasPreviousPosition;
        private bool started;
        private bool disposed;

        public bool IsAnchor { get; }
        public bool IsActive => !disposed && controller != null && controller.gameObject.activeInHierarchy;
        public Vector3 AnchorPosition => controller.transform.position;

        public GrassDeformationSource(CharacterController controller, GrassDeformationRegistry registry, bool isAnchor)
        {
            this.controller = controller ?? throw new ArgumentNullException(nameof(controller));
            this.registry = registry ?? throw new ArgumentNullException(nameof(registry));
            IsAnchor = isAnchor;
        }

        public void Start()
        {
            if (started || disposed) return;
            started = true;
            registry.Register(this);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ResetHistory();
            if (started) registry.Unregister(this);
        }

        public void ResetHistory()
        {
            hasPreviousPosition = false;
            lastDirection = Vector3.zero;
        }

        // Called for every registered source, including sources that did not win a GPU slot.
        // History therefore belongs to the entity, never to a reusable slot.
        public bool TrySample(GrassDeformationConfig config, out GrassDeformationSample sample)
        {
            sample = default;
            if (!IsActive || !controller.enabled || !controller.isGrounded || config.SourceStrength <= 0f)
            {
                ResetHistory();
                return false;
            }

            var bounds = controller.bounds;
            var position = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            var previous = hasPreviousPosition ? previousPosition : position;
            if ((position - previous).sqrMagnitude > config.MaxSweepDistance * config.MaxSweepDistance)
            {
                previous = position;
                lastDirection = Vector3.zero;
            }

            var movement = position - previous;
            movement.y = 0f;
            float speed = Time.deltaTime > 0f ? movement.magnitude / Time.deltaTime : 0f;
            float speedFactor = Mathf.Clamp01(speed / Mathf.Max(0.1f, config.SpeedForMaxStrength));
            float strength = config.SourceStrength * Mathf.Lerp(Mathf.Clamp01(config.StationaryStrength), 1f, speedFactor);
            if (movement.sqrMagnitude > 0.000001f)
                lastDirection = movement.normalized;
            if (lastDirection == Vector3.zero)
            {
                lastDirection = controller.transform.forward;
                lastDirection.y = 0f;
                lastDirection = lastDirection.sqrMagnitude > 0.000001f ? lastDirection.normalized : Vector3.forward;
            }

            float bodyRadius = Mathf.Max(bounds.extents.x, bounds.extents.z);
            sample = new GrassDeformationSample(this, previous, position, lastDirection,
                bodyRadius * config.SourceRadiusMultiplier, bodyRadius, strength);
            previousPosition = position;
            hasPreviousPosition = true;
            return true;
        }
    }

    public readonly struct GrassDeformationSample
    {
        public readonly GrassDeformationSource Source;
        public readonly Vector3 Previous;
        public readonly Vector3 Current;
        public readonly Vector3 Direction;
        public readonly float Radius;
        public readonly float BodyRadius;
        public readonly float Strength;

        public GrassDeformationSample(GrassDeformationSource source, Vector3 previous,
            Vector3 current, Vector3 direction, float radius, float bodyRadius, float strength)
        {
            Source = source;
            Previous = previous;
            Current = current;
            Direction = direction;
            Radius = radius;
            BodyRadius = bodyRadius;
            Strength = strength;
        }
    }
}
