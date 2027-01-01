using System;
using System.Collections.Generic;
using Inventory.Item;
using UnityEngine;

namespace World.Grass
{
    /// <summary>Projects physical world-item colliders onto the grass field without owning them.</summary>
    internal sealed class GrassWorldItemSources
    {
        private const int MaxItems = 32;
        private Collider[] overlaps = new Collider[128];
        private readonly Dictionary<Rigidbody, ItemState> states = new();
        private readonly List<Rigidbody> missing = new();
        private readonly List<ItemCoverage> coverage = new();
        private readonly ItemState[] selected = new ItemState[MaxItems];
        private readonly float[] scores = new float[MaxItems];
        private int generation;

        public void Rasterize(GrassDeformationConfig config, Vector3 anchor, float worldSize, float texelSize,
            int resolution, Vector2 origin, Color[] pixels)
        {
            Array.Clear(pixels, 0, pixels.Length);
            coverage.Clear();
            int capacity = Mathf.Clamp(config.ItemSlots, 0, MaxItems);
            if (capacity == 0 || config.ItemStrength <= 0f)
            {
                Reset();
                return;
            }

            // The field follows the player in XZ; include neighbouring height levels as well.
            var halfExtents = new Vector3(worldSize * 0.5f + texelSize,
                worldSize * 0.5f + Mathf.Max(0.1f, config.MaxBladeHeight), worldSize * 0.5f + texelSize);
            int count;
            while ((count = Physics.OverlapBoxNonAlloc(anchor, halfExtents, overlaps, Quaternion.identity,
                       Physics.AllLayers, QueryTriggerInteraction.Ignore)) == overlaps.Length)
                Array.Resize(ref overlaps, overlaps.Length * 2);

            generation++;
            int selectedCount = 0;
            for (int i = 0; i < count; i++)
            {
                var collider = overlaps[i];
                if (collider == null || !collider.enabled) continue;
                var body = collider.attachedRigidbody;
                if (body == null) continue;
                if (!states.TryGetValue(body, out var state))
                {
                    if (!body.TryGetComponent<ItemHolder>(out var holder)) continue;
                    state = new ItemState(holder, body);
                    states.Add(body, state);
                }
                if (state.Holder == null || !state.Holder.isActiveAndEnabled) continue;
                if (state.Generation != generation)
                {
                    state.Generation = generation;
                    state.Colliders.Clear();
                    state.Bounds = collider.bounds;
                }
                else
                    state.Bounds.Encapsulate(collider.bounds);
                state.Colliders.Add(collider);
            }
            Array.Clear(overlaps, 0, count);

            missing.Clear();
            foreach (var pair in states)
            {
                var state = pair.Value;
                if (state.Generation != generation)
                {
                    missing.Add(pair.Key);
                    continue;
                }
                var position = state.Bounds.center;
                var prior = state.HasPosition ? state.Position : position;
                if ((position - prior).sqrMagnitude > config.MaxSweepDistance * config.MaxSweepDistance)
                {
                    prior = position;
                    state.Direction = Vector3.zero;
                }
                var movement = position - prior;
                movement.y = 0f;
                if (movement.sqrMagnitude > 0.000001f) state.Direction = movement.normalized;
                if (state.Direction == Vector3.zero)
                {
                    var forward = state.Body.transform.forward;
                    forward.y = 0f;
                    state.Direction = forward.sqrMagnitude > 0.000001f ? forward.normalized : Vector3.forward;
                }

                state.Position = position;
                state.HasPosition = true;

                var delta = position - anchor;
                float score = new Vector2(delta.x, delta.z).magnitude
                    - (state.WasSelected ? config.SelectionHysteresis : 0f);
                int insert = 0;
                while (insert < selectedCount && scores[insert] <= score) insert++;
                if (insert >= capacity) continue;
                int end = Mathf.Min(selectedCount, capacity - 1);
                for (int j = end; j > insert; j--)
                {
                    selected[j] = selected[j - 1];
                    scores[j] = scores[j - 1];
                }
                selected[insert] = state;
                scores[insert] = score;
                selectedCount = Mathf.Min(selectedCount + 1, capacity);
            }
            foreach (var body in missing) states.Remove(body);
            missing.Clear();
            foreach (var state in states.Values) state.WasSelected = false;

            float strength = Mathf.Clamp01(config.ItemStrength);
            float multiplier = Mathf.Max(0.1f, config.ItemRadiusMultiplier);
            float heightTolerance = Mathf.Max(0.05f, config.HeightTolerance);
            for (int i = 0; i < selectedCount; i++)
            {
                var state = selected[i];
                state.WasSelected = true;
                foreach (var collider in state.Colliders)
                    ProjectCollider(state, collider, strength, multiplier, texelSize, resolution, origin, pixels, coverage);
                selected[i] = null;
            }
            foreach (var contact in coverage)
            {
                var lowest = pixels[contact.Index];
                if (contact.Height > lowest.b + heightTolerance) continue;
                lowest.a = Mathf.Max(lowest.a, contact.Pressure);
                pixels[contact.Index] = lowest;
            }
            coverage.Clear();
        }

        private static void ProjectCollider(ItemState state, Collider collider, float strength, float multiplier,
            float texelSize, int resolution, Vector2 origin, Color[] pixels, List<ItemCoverage> coverageSamples)
        {
            var bounds = collider.bounds;
            var pivot = state.Bounds.center;
            float boundsMinX = pivot.x + (bounds.min.x - pivot.x) * multiplier;
            float boundsMaxX = pivot.x + (bounds.max.x - pivot.x) * multiplier;
            float boundsMinZ = pivot.z + (bounds.min.z - pivot.z) * multiplier;
            float boundsMaxZ = pivot.z + (bounds.max.z - pivot.z) * multiplier;
            int minX = Mathf.Max(0, Mathf.FloorToInt((boundsMinX - origin.x) / texelSize));
            int maxX = Mathf.Min(resolution - 1, Mathf.FloorToInt((boundsMaxX - origin.x) / texelSize));
            int minZ = Mathf.Max(0, Mathf.FloorToInt((boundsMinZ - origin.y) / texelSize));
            int maxZ = Mathf.Min(resolution - 1, Mathf.FloorToInt((boundsMaxZ - origin.y) / texelSize));
            float margin = Mathf.Max(0.01f, bounds.size.y * 0.001f);
            float rayY = bounds.min.y - margin;
            float rayDistance = bounds.size.y + 2f * margin;

            for (int z = minZ; z <= maxZ; z++)
            for (int x = minX; x <= maxX; x++)
            {
                float cellX = origin.x + x * texelSize;
                float cellZ = origin.y + z * texelSize;
                int hits = 0;
                float heightSum = 0f;
                for (int sampleZ = 0; sampleZ < 2; sampleZ++)
                for (int sampleX = 0; sampleX < 2; sampleX++)
                {
                    float projectedX = cellX + (0.25f + 0.5f * sampleX) * texelSize;
                    float projectedZ = cellZ + (0.25f + 0.5f * sampleZ) * texelSize;
                    var ray = new Ray(new Vector3(pivot.x + (projectedX - pivot.x) / multiplier,
                        rayY, pivot.z + (projectedZ - pivot.z) / multiplier), Vector3.up);
                    if (!collider.Raycast(ray, out var hit, rayDistance)) continue;
                    hits++;
                    heightSum += hit.point.y;
                }

                float coverage = hits * 0.25f;
                if (hits == 0)
                {
                    // A collider smaller than a texel can fall between the regular samples.
                    float sampleX = (Mathf.Max(cellX, boundsMinX) + Mathf.Min(cellX + texelSize, boundsMaxX)) * 0.5f;
                    float sampleZ = (Mathf.Max(cellZ, boundsMinZ) + Mathf.Min(cellZ + texelSize, boundsMaxZ)) * 0.5f;
                    var ray = new Ray(new Vector3(pivot.x + (sampleX - pivot.x) / multiplier,
                        rayY, pivot.z + (sampleZ - pivot.z) / multiplier), Vector3.up);
                    if (!collider.Raycast(ray, out var hit, rayDistance)) continue;
                    heightSum = hit.point.y;
                    hits = 1;
                    float width = Mathf.Max(0f, Mathf.Min(cellX + texelSize, boundsMaxX) - Mathf.Max(cellX, boundsMinX));
                    float depth = Mathf.Max(0f, Mathf.Min(cellZ + texelSize, boundsMaxZ) - Mathf.Max(cellZ, boundsMinZ));
                    coverage = Mathf.Min(0.25f, width * depth / (texelSize * texelSize));
                }

                int index = z * resolution + x;
                float pressure = strength * coverage;
                if (pressure <= 0f) continue;
                float height = heightSum / hits;
                var previous = pixels[index];
                coverageSamples.Add(new ItemCoverage(index, height, pressure));
                // Keep the lowest contact, independently of item enumeration order.
                if (previous.a <= 0f || height < previous.b)
                    pixels[index] = new Color(state.Direction.x, state.Direction.z, height, pressure);
            }
        }

        public void Reset()
        {
            states.Clear();
            missing.Clear();
            coverage.Clear();
            Array.Clear(overlaps, 0, overlaps.Length);
            Array.Clear(selected, 0, selected.Length);
            generation = 0;
        }

        private readonly struct ItemCoverage
        {
            public readonly int Index;
            public readonly float Height;
            public readonly float Pressure;

            public ItemCoverage(int index, float height, float pressure)
            {
                Index = index;
                Height = height;
                Pressure = pressure;
            }
        }

        private sealed class ItemState
        {
            public readonly List<Collider> Colliders = new();
            public readonly ItemHolder Holder;
            public readonly Rigidbody Body;
            public Bounds Bounds;
            public Vector3 Position;
            public Vector3 Direction;
            public int Generation;
            public bool HasPosition;
            public bool WasSelected;

            public ItemState(ItemHolder holder, Rigidbody body)
            {
                Holder = holder;
                Body = body;
            }
        }
    }
}
