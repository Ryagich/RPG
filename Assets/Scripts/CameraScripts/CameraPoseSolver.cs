using UnityEngine;

namespace CameraScripts
{
    /// <summary>
    /// Shared low-level camera pose math. Individual camera modes own target selection while this
    /// class owns look rotation, damping and obstacle resolution.
    /// </summary>
    internal sealed class CameraPoseSolver : System.IDisposable
    {
        private const int MaxCollisionHits = 16;

        private RaycastHit[] collisionHits = new RaycastHit[MaxCollisionHits];
        private Collider[] overlappingColliders = new Collider[MaxCollisionHits];
        private SphereCollider penetrationProbe;

        public void Dispose()
        {
            if (penetrationProbe != null)
            {
                CoreUtilsDestroy(penetrationProbe.gameObject);
                penetrationProbe = null;
            }
        }

        private static void CoreUtilsDestroy(Object value)
        {
            if (Application.isPlaying) Object.Destroy(value);
            else Object.DestroyImmediate(value);
        }

        private bool TryGetPenetration(Collider obstacle, Vector3 position, float radius,
            out Vector3 direction, out float distance)
        {
            if (penetrationProbe == null)
            {
                var probeObject = new GameObject("Camera Collision Probe") { hideFlags = HideFlags.HideAndDontSave };
                penetrationProbe = probeObject.AddComponent<SphereCollider>();
                penetrationProbe.isTrigger = true;
                penetrationProbe.enabled = false;
            }

            penetrationProbe.radius = Mathf.Max(radius, 0.0001f);
            penetrationProbe.enabled = true;
            try
            {
                return Physics.ComputePenetration(penetrationProbe, position, Quaternion.identity,
                    obstacle, obstacle.transform.position, obstacle.transform.rotation, out direction, out distance);
            }
            finally
            {
                penetrationProbe.enabled = false;
            }
        }

        public Quaternion GetLookRotation(Vector3 lookPoint, Vector3 cameraPosition, Quaternion fallbackRotation)
        {
            var direction = lookPoint - cameraPosition;
            return direction.sqrMagnitude <= Mathf.Epsilon
                ? fallbackRotation
                : Quaternion.LookRotation(direction.normalized, Vector3.up);
        }

        public Vector3 ResolveCollision(
            Vector3 pivotPosition,
            Vector3 desiredPosition,
            LayerMask collisionLayers,
            float collisionRadius,
            float collisionPadding,
            Transform firstIgnoredRoot,
            Transform secondIgnoredRoot = null)
        {
            var pivotToCamera = desiredPosition - pivotPosition;
            var desiredDistance = pivotToCamera.magnitude;
            if (desiredDistance <= Mathf.Epsilon)
            {
                return desiredPosition;
            }

            var direction = pivotToCamera / desiredDistance;
            int hitCount;
            bool bufferFull;
            do
            {
                hitCount = collisionRadius > 0f
                    ? Physics.SphereCastNonAlloc(
                        pivotPosition,
                        collisionRadius,
                        direction,
                        collisionHits,
                        desiredDistance,
                        collisionLayers,
                        QueryTriggerInteraction.Ignore)
                    : Physics.RaycastNonAlloc(
                        pivotPosition,
                        direction,
                        collisionHits,
                        desiredDistance,
                        collisionLayers,
                        QueryTriggerInteraction.Ignore);

                bufferFull = hitCount == collisionHits.Length;
                if (bufferFull)
                {
                    System.Array.Resize(ref collisionHits, collisionHits.Length * 2);
                }
            } while (bufferFull);

            var firstRoot = firstIgnoredRoot != null ? firstIgnoredRoot.root : null;
            var secondRoot = secondIgnoredRoot != null ? secondIgnoredRoot.root : null;
            var closestDistance = desiredDistance;
            for (var i = 0; i < hitCount; i++)
            {
                var hit = collisionHits[i];
                if (hit.collider == null || hit.distance >= closestDistance)
                {
                    continue;
                }

                var colliderRoot = hit.collider.transform.root;
                if (colliderRoot == firstRoot || colliderRoot == secondRoot)
                {
                    continue;
                }

                // SphereCast reports an initial overlap as a hit at distance zero, even when
                // the camera is moving away from that surface. Such a hit must not collapse
                // the arm against a wall on the opposite side of the player.
                if (collisionRadius > 0f && hit.distance <= Mathf.Epsilon)
                {
                    if (TryGetPenetration(hit.collider, pivotPosition, collisionRadius, out var awayFromSurface, out _) &&
                        Vector3.Dot(awayFromSurface, direction) >= 0f)
                    {
                        continue;
                    }
                }

                closestDistance = hit.distance;
            }

            return closestDistance >= desiredDistance
                ? desiredPosition
                : pivotPosition + direction * Mathf.Max(0f, closestDistance - collisionPadding);
        }

        /// <summary>
        /// Moves a camera volume towards its orbit position and slides its remaining movement
        /// along obstacles. The starting position must already have collision clearance.
        /// </summary>
        public Vector3 ResolveSlidingCollision(
            Vector3 start,
            Vector3 desiredPosition,
            LayerMask collisionLayers,
            float radius,
            float padding,
            Transform ignoredRoot)
        {
            var root = ignoredRoot != null ? ignoredRoot.root : null;
            var position = start;
            var remaining = desiredPosition - start;
            for (var iteration = 0; iteration < 4 && remaining.sqrMagnitude > 0.000001f; iteration++)
            {
                var distance = remaining.magnitude;
                var direction = remaining / distance;
                int count;
                bool bufferFull;
                do
                {
                    count = radius > 0f
                        ? Physics.SphereCastNonAlloc(position, radius, direction, collisionHits, distance,
                            collisionLayers, QueryTriggerInteraction.Ignore)
                        : Physics.RaycastNonAlloc(position, direction, collisionHits, distance,
                            collisionLayers, QueryTriggerInteraction.Ignore);
                    bufferFull = count == collisionHits.Length;
                    if (bufferFull)
                    {
                        System.Array.Resize(ref collisionHits, collisionHits.Length * 2);
                    }
                } while (bufferFull);

                var closest = distance;
                var normal = Vector3.zero;
                for (var i = 0; i < count; i++)
                {
                    var hit = collisionHits[i];
                    if (hit.collider == null || hit.collider.transform.root == root || hit.distance >= closest)
                    {
                        continue;
                    }

                    if (hit.distance <= Mathf.Epsilon)
                    {
                        if (TryGetPenetration(hit.collider, position, radius, out var separation, out _) &&
                            Vector3.Dot(separation, direction) >= 0f)
                        {
                            continue;
                        }
                    }

                    closest = hit.distance;
                    normal = hit.normal;
                }

                if (normal == Vector3.zero)
                {
                    return position + remaining;
                }

                var travel = Mathf.Max(0f, closest - padding);
                position += direction * travel;
                remaining = Vector3.ProjectOnPlane(remaining - direction * travel, normal);
            }

            return position;
        }

        /// <summary>
        /// Keeps the camera volume clear when the arm begins inside an obstacle's clearance
        /// radius, including when it runs parallel to a wall. The caller supplies its own volume.
        /// </summary>
        public Vector3 ResolveOverlaps(
            Vector3 position,
            LayerMask collisionLayers,
            float radius,
            float padding,
            Transform ignoredRoot)
        {
            if (radius <= 0f)
            {
                return position;
            }

            var root = ignoredRoot != null ? ignoredRoot.root : null;
            var clearance = radius + padding;
            for (var iteration = 0; iteration < 4; iteration++)
            {
                int count;
                bool bufferFull;
                do
                {
                    count = Physics.OverlapSphereNonAlloc(
                        position, clearance, overlappingColliders, collisionLayers, QueryTriggerInteraction.Ignore);
                    bufferFull = count == overlappingColliders.Length;
                    if (bufferFull)
                    {
                        System.Array.Resize(ref overlappingColliders, overlappingColliders.Length * 2);
                    }
                } while (bufferFull);

                var adjusted = false;
                for (var i = 0; i < count; i++)
                {
                    var obstacle = overlappingColliders[i];
                    if (obstacle == null || obstacle.transform.root == root)
                    {
                        continue;
                    }

                    if (!TryGetPenetration(obstacle, position, clearance, out var direction, out var distance))
                    {
                        continue;
                    }

                    position += direction * distance;
                    adjusted = true;
                }

                if (!adjusted)
                {
                    break;
                }
            }

            return position;
        }

        public static Vector3 SmoothPosition(
            Vector3 current,
            Vector3 target,
            ref Vector3 velocity,
            float smoothTime,
            float deltaTime)
        {
            return Vector3.SmoothDamp(
                current,
                target,
                ref velocity,
                Mathf.Max(0f, smoothTime),
                Mathf.Infinity,
                Mathf.Max(0f, deltaTime));
        }

        public static Quaternion SmoothRotation(
            Quaternion current,
            Quaternion target,
            ref Vector4 velocity,
            float smoothTime,
            float deltaTime)
        {
        var effectiveSmoothTime = Mathf.Max(0f, smoothTime);
        var effectiveDeltaTime = Mathf.Max(0f, deltaTime);

            if (Quaternion.Dot(current, target) < 0f)
            {
                target = new Quaternion(-target.x, -target.y, -target.z, -target.w);
            }

            var rotation = new Quaternion(
            Mathf.SmoothDamp(current.x, target.x, ref velocity.x, effectiveSmoothTime, Mathf.Infinity, effectiveDeltaTime),
            Mathf.SmoothDamp(current.y, target.y, ref velocity.y, effectiveSmoothTime, Mathf.Infinity, effectiveDeltaTime),
            Mathf.SmoothDamp(current.z, target.z, ref velocity.z, effectiveSmoothTime, Mathf.Infinity, effectiveDeltaTime),
            Mathf.SmoothDamp(current.w, target.w, ref velocity.w, effectiveSmoothTime, Mathf.Infinity, effectiveDeltaTime));
            var magnitude = Mathf.Sqrt(
                rotation.x * rotation.x
                + rotation.y * rotation.y
                + rotation.z * rotation.z
                + rotation.w * rotation.w);

            return magnitude <= Mathf.Epsilon
                ? target
                : new Quaternion(
                    rotation.x / magnitude,
                    rotation.y / magnitude,
                    rotation.z / magnitude,
                    rotation.w / magnitude);
        }
    }
}
