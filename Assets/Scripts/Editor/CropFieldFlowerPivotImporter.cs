using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Supplies a shared sampling point for the disconnected planes of each flower.
// The source FBX remains unchanged; this data is regenerated on model import.
internal sealed class CropFieldFlowerPivotImporter : AssetPostprocessor
{
    private const string ModelDirectory = "Assets/Content/PolygonNatureBiomes/PNB_Meadow_Forest/Models/";

    public override uint GetVersion() => 2;

    private void OnPostprocessModel(GameObject root)
    {
        if (assetPath != ModelDirectory + "SM_Env_CropField_Clump_01.fbx" &&
            assetPath != ModelDirectory + "SM_Env_CropField_Clump_02.fbx") return;
        foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
        {
            var mesh = filter.sharedMesh;
            if (mesh == null) continue;
            var vertices = mesh.vertices;
            var colors = mesh.colors;
            if (colors.Length != vertices.Length || vertices.Length == 0) continue;
            var parent = new int[vertices.Length];
            for (var i = 0; i < parent.Length; i++) parent[i] = i;
            for (var submesh = 0; submesh < mesh.subMeshCount; submesh++)
            {
                var indices = mesh.GetTriangles(submesh);
                for (var i = 0; i + 2 < indices.Length; i += 3)
                {
                    Union(parent, indices[i], indices[i + 1]);
                    Union(parent, indices[i], indices[i + 2]);
                }
            }

            var groups = new Dictionary<int, List<int>>();
            for (var i = 0; i < vertices.Length; i++)
            {
                var key = Find(parent, i);
                if (!groups.TryGetValue(key, out var group)) groups.Add(key, group = new List<int>());
                group.Add(i);
            }
            var roots = new List<Vector3>();
            foreach (var group in groups.Values)
            {
                var sum = Vector3.zero;
                var count = 0;
                foreach (var index in group)
                    if (colors[index].g < 0.01f) { sum += vertices[index]; count++; }
                if (count > 0) roots.Add(sum / count);
            }
            if (roots.Count == 0) { Debug.LogWarning("Crop field mesh has no flower roots: " + mesh.name); continue; }

            var pivots = new Vector3[vertices.Length];
            foreach (var group in groups.Values)
            {
                var center = Vector3.zero;
                foreach (var index in group) center += vertices[index];
                center /= group.Count;
                var nearest = roots[0];
                var best = float.PositiveInfinity;
                foreach (var candidate in roots)
                {
                    var dx = candidate.x - center.x;
                    var dz = candidate.z - center.z;
                    var distance = dx * dx + dz * dz;
                    if (distance < best) { best = distance; nearest = candidate; }
                }
                foreach (var index in group) pivots[index] = nearest;
            }
            mesh.SetUVs(3, new List<Vector3>(pivots));
        }
    }

    private static int Find(int[] parent, int index)
    {
        while (parent[index] != index) { parent[index] = parent[parent[index]]; index = parent[index]; }
        return index;
    }

    private static void Union(int[] parent, int first, int second)
    {
        parent[Find(parent, first)] = Find(parent, second);
    }
}
