using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// This model consists of wide, disconnected cards. Add samples across each card
// so the existing vertex shader can pick up local contacts between its corners.
internal sealed class TallGrassCardSubdivisionImporter : AssetPostprocessor
{
    private const string ModelPath =
        "Assets/Content/PolygonNatureBiomes/PNB_Meadow_Forest/Models/SM_Env_Grass_Tall_Clump_04.fbx";
    private const float MaxSegmentWidth = 0.2f;

    public override uint GetVersion() => 2;

    private void OnPreprocessModel()
    {
        if (assetPath == ModelPath)
            ((ModelImporter)assetImporter).isReadable = true;
    }

    private void OnPostprocessModel(GameObject root)
    {
        if (assetPath != ModelPath) return;

        foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
        {
            var mesh = filter.sharedMesh;
            if (mesh != null && !SubdivideCards(mesh))
                Debug.LogWarning("Tall grass card subdivision skipped: unsupported mesh layout in " + mesh.name);
        }
    }

    private static bool SubdivideCards(Mesh mesh)
    {
        if (!mesh.isReadable) return false;
        var positions = mesh.vertices;
        var normals = mesh.normals;
        var tangents = mesh.tangents;
        var colors = mesh.colors32;
        var uvs = mesh.uv;
        int count = positions.Length;
        if (count == 0 || mesh.subMeshCount != 1 || mesh.GetTopology(0) != MeshTopology.Triangles ||
            normals.Length != count || tangents.Length != count || colors.Length != count || uvs.Length != count ||
            mesh.blendShapeCount != 0 || mesh.HasVertexAttribute(VertexAttribute.BlendWeight) ||
            mesh.HasVertexAttribute(VertexAttribute.TexCoord1) || mesh.HasVertexAttribute(VertexAttribute.TexCoord2) ||
            mesh.HasVertexAttribute(VertexAttribute.TexCoord3) || mesh.HasVertexAttribute(VertexAttribute.TexCoord4) ||
            mesh.HasVertexAttribute(VertexAttribute.TexCoord5) || mesh.HasVertexAttribute(VertexAttribute.TexCoord6) ||
            mesh.HasVertexAttribute(VertexAttribute.TexCoord7)) return false;

        var indices = mesh.GetTriangles(0);
        if (indices.Length % 3 != 0) return false;
        var parents = new int[count];
        for (int i = 0; i < count; i++) parents[i] = i;
        for (int i = 0; i < indices.Length; i += 3)
        {
            Union(parents, indices[i], indices[i + 1]);
            Union(parents, indices[i], indices[i + 2]);
        }

        var groups = new Dictionary<int, Card>();
        for (int i = 0; i < count; i++)
        {
            int root = Find(parents, i);
            if (!groups.TryGetValue(root, out var card)) groups.Add(root, card = new Card());
            card.Vertices.Add(i);
        }
        for (int i = 0; i < indices.Length; i += 3)
        {
            var card = groups[Find(parents, indices[i])];
            card.Indices.Add(indices[i]);
            card.Indices.Add(indices[i + 1]);
            card.Indices.Add(indices[i + 2]);
        }

        var outputPositions = new List<Vector3>();
        var outputNormals = new List<Vector3>();
        var outputTangents = new List<Vector4>();
        var outputColors = new List<Color32>();
        var outputUvs = new List<Vector2>();
        var outputIndices = new List<int>();
        var polygon = new List<Vertex>(5);
        var clipped = new List<Vertex>(5);

        foreach (var card in groups.Values)
        {
            if (card.Vertices.Count != 4 || card.Indices.Count != 6) return false;

            // Find the card's horizontal span independently of vertex order and winding.
            Vector2 axis = Vector2.zero;
            float maxLengthSquared = 0f;
            for (int i = 0; i < card.Vertices.Count; i++)
            for (int j = i + 1; j < card.Vertices.Count; j++)
            {
                var a = positions[card.Vertices[i]];
                var b = positions[card.Vertices[j]];
                var delta = new Vector2(b.x - a.x, b.z - a.z);
                if (delta.sqrMagnitude <= maxLengthSquared) continue;
                maxLengthSquared = delta.sqrMagnitude;
                axis = delta;
            }
            if (maxLengthSquared <= 0.000001f) return false;
            axis.Normalize();

            float min = float.PositiveInfinity;
            float max = float.NegativeInfinity;
            foreach (int index in card.Vertices)
            {
                float distance = Vector2.Dot(new Vector2(positions[index].x, positions[index].z), axis);
                min = Mathf.Min(min, distance);
                max = Mathf.Max(max, distance);
            }
            int segments = Mathf.Max(1, Mathf.CeilToInt((max - min) / MaxSegmentWidth));
            for (int triangle = 0; triangle < card.Indices.Count; triangle += 3)
            for (int segment = 0; segment < segments; segment++)
            {
                polygon.Clear();
                for (int corner = 0; corner < 3; corner++)
                {
                    int index = card.Indices[triangle + corner];
                    polygon.Add(new Vertex(positions[index], normals[index], tangents[index],
                        colors[index], uvs[index], axis));
                }
                float left = Mathf.Lerp(min, max, (float)segment / segments);
                float right = Mathf.Lerp(min, max, (float)(segment + 1) / segments);
                Clip(polygon, clipped, left, true);
                Clip(clipped, polygon, right, false);
                if (polygon.Count < 3) continue;

                for (int corner = 1; corner + 1 < polygon.Count; corner++)
                {
                    var a = polygon[0];
                    var b = polygon[corner];
                    var c = polygon[corner + 1];
                    if (Vector3.Cross(b.Position - a.Position, c.Position - a.Position).sqrMagnitude <= 0.0000000001f)
                        continue;
                    Add(a); Add(b); Add(c);
                }
            }
        }

        if (outputIndices.Count == 0) return false;
        mesh.Clear();
        mesh.indexFormat = outputPositions.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        mesh.SetVertices(outputPositions);
        mesh.SetNormals(outputNormals);
        mesh.SetTangents(outputTangents);
        mesh.SetColors(outputColors);
        mesh.SetUVs(0, outputUvs);
        mesh.SetTriangles(outputIndices, 0);
        mesh.RecalculateBounds();
        return true;

        void Add(Vertex vertex)
        {
            outputIndices.Add(outputPositions.Count);
            outputPositions.Add(vertex.Position);
            outputNormals.Add(vertex.Normal);
            outputTangents.Add(vertex.Tangent);
            outputColors.Add(vertex.Color);
            outputUvs.Add(vertex.Uv);
        }
    }

    private static void Clip(List<Vertex> input, List<Vertex> output, float boundary, bool keepAbove)
    {
        output.Clear();
        if (input.Count == 0) return;
        var previous = input[input.Count - 1];
        bool previousInside = keepAbove ? previous.Distance >= boundary : previous.Distance <= boundary;
        foreach (var current in input)
        {
            bool currentInside = keepAbove ? current.Distance >= boundary : current.Distance <= boundary;
            if (currentInside != previousInside)
            {
                float t = (boundary - previous.Distance) / (current.Distance - previous.Distance);
                output.Add(Vertex.Lerp(previous, current, t));
            }
            if (currentInside) output.Add(current);
            previous = current;
            previousInside = currentInside;
        }
    }

    private static int Find(int[] parents, int index)
    {
        while (parents[index] != index)
        {
            parents[index] = parents[parents[index]];
            index = parents[index];
        }
        return index;
    }

    private static void Union(int[] parents, int first, int second)
    {
        first = Find(parents, first);
        second = Find(parents, second);
        if (first != second) parents[second] = first;
    }

    private sealed class Card
    {
        public readonly List<int> Vertices = new(4);
        public readonly List<int> Indices = new(6);
    }

    private readonly struct Vertex
    {
        public readonly Vector3 Position;
        public readonly Vector3 Normal;
        public readonly Vector4 Tangent;
        public readonly Color32 Color;
        public readonly Vector2 Uv;
        public readonly float Distance;

        public Vertex(Vector3 position, Vector3 normal, Vector4 tangent, Color32 color, Vector2 uv, Vector2 axis)
            : this(position, normal, tangent, color, uv, Vector2.Dot(new Vector2(position.x, position.z), axis)) { }

        private Vertex(Vector3 position, Vector3 normal, Vector4 tangent, Color32 color, Vector2 uv, float distance)
        {
            Position = position;
            Normal = normal;
            Tangent = tangent;
            Color = color;
            Uv = uv;
            Distance = distance;
        }

        public static Vertex Lerp(Vertex a, Vertex b, float t) => new(
            Vector3.LerpUnclamped(a.Position, b.Position, t),
            Vector3.LerpUnclamped(a.Normal, b.Normal, t),
            Vector4.LerpUnclamped(a.Tangent, b.Tangent, t),
            Color32.LerpUnclamped(a.Color, b.Color, t),
            Vector2.LerpUnclamped(a.Uv, b.Uv, t),
            Mathf.LerpUnclamped(a.Distance, b.Distance, t));
    }
}
