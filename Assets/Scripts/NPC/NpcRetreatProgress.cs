using UnityEngine;

namespace NPC
{
    /// <summary>Measures retreat effort that does not increase distance from the same opponent.</summary>
    internal sealed class NpcRetreatProgress
    {
        private Vector3 previousPosition;
        private float referenceDistance;
        private float unsuccessfulTime;
        private bool initialized;

        public void Reset(Vector3 position, Vector3 target)
        {
            previousPosition = position;
            referenceDistance = PlanarDistance(position, target);
            unsuccessfulTime = 0f;
            initialized = true;
        }

        public bool Update(Vector3 position, Vector3 target, float deltaTime,
            float requiredGain, float minRetreatSpeed, float timeout, bool retreatIntent)
        {
            if (!initialized)
                Reset(position, target);

            var distance = PlanarDistance(position, target);
            if (distance >= referenceDistance + requiredGain)
            {
                referenceDistance = distance;
                unsuccessfulTime = 0f;
            }

            var away = previousPosition - target;
            away.y = 0f;
            var movement = position - previousPosition;
            movement.y = 0f;
            previousPosition = position;
            float dt = Mathf.Max(0f, deltaTime);
            if (retreatIntent || (away.sqrMagnitude > 0.0001f && Vector3.Dot(movement, away.normalized) > minRetreatSpeed * dt))
                unsuccessfulTime += dt;
            else
                unsuccessfulTime = Mathf.Max(0f, unsuccessfulTime - dt);

            return unsuccessfulTime >= timeout;
        }

        private static float PlanarDistance(Vector3 a, Vector3 b)
        {
            a.y = b.y = 0f;
            return Vector3.Distance(a, b);
        }
    }
}
