using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Tests.EditMode
{
    public sealed class DialogueAnimationSelectorEditModeTests
    {
        [Test]
        public void FiltersCombineGenderPlaybackTypeAndFavorites()
        {
            Type selector = Type.GetType("EditorTools.DialogueAnimationSelector, Assembly-CSharp-Editor", true);
            Type genderFilter = selector.GetNestedType("GenderFilter", BindingFlags.NonPublic);
            Type motionFilter = selector.GetNestedType("MotionFilter", BindingFlags.NonPublic);
            Type gender = Type.GetType("Inventory.CharacterGender, Assembly-CSharp", true);
            MethodInfo matches = selector.GetMethod("MatchesFilters", BindingFlags.Static | BindingFlags.NonPublic);
            object male = Enum.Parse(genderFilter, "Male");
            object female = Enum.Parse(genderFilter, "Female");
            object continuous = Enum.Parse(motionFilter, "Continuous");
            object oneShot = Enum.Parse(motionFilter, "OneShot");
            object femaleOnly = Enum.Parse(gender, "Female");
            Assert.That(matches.Invoke(null, new[] { femaleOnly, (object)true, true, female, continuous, true }), Is.EqualTo(true));
            Assert.That(matches.Invoke(null, new[] { femaleOnly, (object)true, true, male, continuous, true }), Is.EqualTo(false));
            Assert.That(matches.Invoke(null, new[] { femaleOnly, (object)true, true, female, oneShot, true }), Is.EqualTo(false));
            Assert.That(matches.Invoke(null, new[] { femaleOnly, (object)true, false, female, continuous, true }), Is.EqualTo(false));
            Assert.That(matches.Invoke(null, new object[] { null, false, false, male, oneShot, false }), Is.EqualTo(true));
        }

        [UnityTest]
        public IEnumerator WindowOpensAndCreatesPreviewWithoutChangingTarget()
        {
            Type selectorType = Type.GetType("EditorTools.DialogueAnimationSelector, Assembly-CSharp-Editor", true);
            Type phraseType = Type.GetType("Dialogs.Graph.Model.DialogPhrase, Assembly-CSharp", true);
            var phrase = ScriptableObject.CreateInstance(phraseType);
            var window = (EditorWindow)ScriptableObject.CreateInstance(selectorType);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            try
            {
                selectorType.GetField("targets", flags).SetValue(window, new Object[] { phrase });
                selectorType.GetField("propertyPath", flags).SetValue(window, "animation");
                selectorType.GetField("previewSource", flags).SetValue(window,
                    AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Scopes/NPC.prefab"));
                window.minSize = new Vector2(800f, 480f);
                window.Show();
                window.position = new Rect(100f, 100f, 900f, 550f);
                window.Repaint();
                yield return null;
                yield return null;
                object preview = selectorType.GetField("preview", flags).GetValue(window);
                Assert.That(preview, Is.Not.Null);
                Assert.That(preview.GetType().GetProperty("IsReady").GetValue(preview), Is.EqualTo(true));
                Assert.That(new SerializedObject(phrase).FindProperty("animation").intValue, Is.Zero);
            }
            finally
            {
                window.Close();
                Object.DestroyImmediate(phrase);
            }
        }

        [UnityTest]
        public IEnumerator PreviewKeepsAnimatingAfterEnteringLoop()
        {
            Type selectorType = Type.GetType("EditorTools.DialogueAnimationSelector, Assembly-CSharp-Editor", true);
            Type phraseType = Type.GetType("Dialogs.Graph.Model.DialogPhrase, Assembly-CSharp", true);
            var phrase = ScriptableObject.CreateInstance(phraseType);
            var window = (EditorWindow)ScriptableObject.CreateInstance(selectorType);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            try
            {
                selectorType.GetField("targets", flags).SetValue(window, new Object[] { phrase });
                selectorType.GetField("propertyPath", flags).SetValue(window, "animation");
                selectorType.GetField("previewSource", flags).SetValue(window,
                    AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Scopes/NPC.prefab"));
                window.position = new Rect(100f, 100f, 900f, 550f);
                window.Show();
                yield return null;
                yield return null;
                object preview = selectorType.GetField("preview", flags).GetValue(window);
                var model = (GameObject)preview.GetType().GetField("model", flags).GetValue(preview);
                Transform head = model.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Head);
                double start = EditorApplication.timeSinceStartup;
                Quaternion previous = head.localRotation;
                float[] motionBySecond = new float[5];
                while (EditorApplication.timeSinceStartup - start < motionBySecond.Length)
                {
                    yield return null;
                    int second = Mathf.Min((int)(EditorApplication.timeSinceStartup - start), motionBySecond.Length - 1);
                    motionBySecond[second] += Quaternion.Angle(previous, head.localRotation);
                    previous = head.localRotation;
                }
                for (int second = 2; second < motionBySecond.Length; second++)
                    Assert.That(motionBySecond[second], Is.GreaterThan(0.5f), $"No visible head motion in second {second} of the preview.");
            }
            finally
            {
                window.Close();
                Object.DestroyImmediate(phrase);
            }
        }

        [UnityTest]
        public IEnumerator PreviewImageChangesDuringEditModePlayback()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("A graphics device is required to verify rendered preview frames.");
            Type selectorType = Type.GetType("EditorTools.DialogueAnimationSelector, Assembly-CSharp-Editor", true);
            Type phraseType = Type.GetType("Dialogs.Graph.Model.DialogPhrase, Assembly-CSharp", true);
            var phrase = ScriptableObject.CreateInstance(phraseType);
            var window = (EditorWindow)ScriptableObject.CreateInstance(selectorType);
            var reduced = new RenderTexture(64, 64, 0);
            var pixels = new Texture2D(64, 64);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            try
            {
                selectorType.GetField("targets", flags).SetValue(window, new Object[] { phrase });
                selectorType.GetField("propertyPath", flags).SetValue(window, "animation");
                selectorType.GetField("previewSource", flags).SetValue(window,
                    AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Scopes/NPC.prefab"));
                window.position = new Rect(100f, 100f, 900f, 550f);
                window.Show();
                double start = EditorApplication.timeSinceStartup;
                double nextSample = start;
                long previousHash = 0;
                int samples = 0;
                int changed = 0;
                while (EditorApplication.timeSinceStartup - start < 5d && changed < 2)
                {
                    yield return null;
                    double now = EditorApplication.timeSinceStartup;
                    if (now < nextSample) continue;
                    object preview = selectorType.GetField("preview", flags).GetValue(window);
                    var utility = preview?.GetType().GetField("preview", flags).GetValue(preview) as PreviewRenderUtility;
                    var source = utility == null ? null : (RenderTexture)typeof(PreviewRenderUtility)
                        .GetField("m_RenderTexture", flags).GetValue(utility);
                    if (source == null) continue;
                    nextSample = now + 0.3d;
                    Graphics.Blit(source, reduced);
                    RenderTexture previous = RenderTexture.active;
                    try
                    {
                        RenderTexture.active = reduced;
                        pixels.ReadPixels(new Rect(0f, 0f, 64f, 64f), 0, 0);
                        pixels.Apply();
                    }
                    finally { RenderTexture.active = previous; }
                    long hash = 0;
                    foreach (Color32 color in pixels.GetPixels32())
                        hash = unchecked(hash * 31 + color.r * 3 + color.g * 5 + color.b * 7);
                    if (samples++ > 0 && hash != previousHash) changed++;
                    previousHash = hash;
                }
                Assert.That(samples, Is.GreaterThan(2), "The preview did not render enough frames.");
                Assert.That(changed, Is.GreaterThanOrEqualTo(2), "The preview image remained frozen in Edit Mode.");
            }
            finally
            {
                window.Close();
                Object.DestroyImmediate(phrase);
                Object.DestroyImmediate(reduced);
                Object.DestroyImmediate(pixels);
            }
        }

        [Test]
        public void PreviewCatalogResolvesActualGenderBranchesAndClipSequences()
        {
            Type catalogType = Type.GetType("EditorTools.DialogueAnimationPreviewCatalog, Assembly-CSharp-Editor", true);
            Type animationType = Type.GetType("Dialogue.DialogueAnimation, Assembly-CSharp", true);
            Type genderType = Type.GetType("Inventory.CharacterGender, Assembly-CSharp", true);
            var animator = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(
                "Assets/Content/Animators/New Animator Controller.controller");
            var catalog = Activator.CreateInstance(catalogType, new object[] { animator });
            var get = catalogType.GetMethod("Get");
            foreach (string gender in new[] { "Male", "Female" })
            {
                object lean = get.Invoke(catalog, new[] { Enum.Parse(animationType, "Polygon_Lean_B_Base"), Enum.Parse(genderType, gender) });
                object yawn = get.Invoke(catalog, new[] { Enum.Parse(animationType, "Polygon_Yawn"), Enum.Parse(genderType, gender) });
                Assert.That(lean.GetType().GetProperty("IsValid").GetValue(lean), Is.EqualTo(true));
                Assert.That(lean.GetType().GetProperty("IsContinuous").GetValue(lean), Is.EqualTo(true));
                Assert.That(yawn.GetType().GetProperty("IsValid").GetValue(yawn), Is.EqualTo(true));
                Assert.That(yawn.GetType().GetProperty("IsContinuous").GetValue(yawn), Is.EqualTo(false));
            }

            object unavailable = get.Invoke(catalog, new[]
            {
                Enum.Parse(animationType, "Polygon_PlayWithHair_CombBack"), Enum.Parse(genderType, "Female")
            });
            Assert.That(unavailable.GetType().GetProperty("IsValid").GetValue(unavailable), Is.EqualTo(false));
        }

        [TestCase("Male", "Polygon_Masc_PickNose_Start", "Polygon_Masc_PickNose_Loop", "Polygon_Masc_PickNose_End")]
        [TestCase("Female", "Polygon_Femn_PickNose_Start", "Polygon_Femn_PickNose_Loop", "Polygon_Femn_PickNose_End")]
        public void PreviewPlaysControllerEntryLoopExitAndRestarts(string gender, string enter, string loop, string exit)
        {
            Type previewType = Type.GetType("EditorTools.DialogueAnimationPreview, Assembly-CSharp-Editor", true);
            Type catalogType = Type.GetType("EditorTools.DialogueAnimationPreviewCatalog, Assembly-CSharp-Editor", true);
            Type animationType = Type.GetType("Dialogue.DialogueAnimation, Assembly-CSharp", true);
            Type genderType = Type.GetType("Inventory.CharacterGender, Assembly-CSharp", true);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Scopes/NPC.prefab");
            var preview = (IDisposable)Activator.CreateInstance(previewType, true);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            try
            {
                previewType.GetMethod("SetModel").Invoke(preview, new object[] { prefab });
                var catalog = Activator.CreateInstance(catalogType, new object[]
                    { prefab.GetComponentInChildren<Animator>(true).runtimeAnimatorController });
                object sequence = catalogType.GetMethod("Get").Invoke(catalog, new[]
                    { Enum.Parse(animationType, "PickNose"), Enum.Parse(genderType, gender) });
                previewType.GetMethod("SetSequence").Invoke(preview, new[] { sequence });
                var graph = (UnityEngine.Playables.PlayableGraph)previewType.GetField("animationGraph", flags).GetValue(preview);
                var playable = (UnityEngine.Animations.AnimatorControllerPlayable)previewType.GetField("controllerPlayable", flags).GetValue(preview);
                var advance = previewType.GetMethod("Advance", flags);
                var observed = new System.Collections.Generic.List<int>();
                for (int i = 0; i < 330; i++)
                {
                    advance.Invoke(preview, new object[] { 1f / 30f });
                    int current = playable.GetCurrentAnimatorStateInfo(1).shortNameHash;
                    if (observed.Count == 0 || observed[observed.Count - 1] != current) observed.Add(current);
                }
                int first = observed.IndexOf(Animator.StringToHash(enter));
                int second = observed.IndexOf(Animator.StringToHash(loop));
                int third = observed.IndexOf(Animator.StringToHash(exit));
                int repeat = observed.LastIndexOf(Animator.StringToHash(enter));
                Assert.That(first, Is.GreaterThanOrEqualTo(0));
                Assert.That(second, Is.GreaterThan(first));
                Assert.That(third, Is.GreaterThan(second));
                Assert.That(repeat, Is.GreaterThan(third));
                preview.Dispose();
                Assert.That(graph.IsValid(), Is.False);
            }
            finally
            {
                preview.Dispose();
            }
        }

        [Test]
        public void PreviewBakesAnimatedPoseIntoVisibleMeshInEditMode()
        {
            Type previewType = Type.GetType("EditorTools.DialogueAnimationPreview, Assembly-CSharp-Editor", true);
            Type catalogType = Type.GetType("EditorTools.DialogueAnimationPreviewCatalog, Assembly-CSharp-Editor", true);
            Type animationType = Type.GetType("Dialogue.DialogueAnimation, Assembly-CSharp", true);
            Type genderType = Type.GetType("Inventory.CharacterGender, Assembly-CSharp", true);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Scopes/NPC.prefab");
            var preview = (IDisposable)Activator.CreateInstance(previewType, true);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            Mesh bakedMesh = null;
            try
            {
                previewType.GetMethod("SetModel").Invoke(preview, new object[] { prefab });
                var catalog = Activator.CreateInstance(catalogType, new object[]
                    { prefab.GetComponentInChildren<Animator>(true).runtimeAnimatorController });
                object sequence = catalogType.GetMethod("Get").Invoke(catalog, new[]
                    { Enum.Parse(animationType, "PickNose"), Enum.Parse(genderType, "Male") });
                previewType.GetMethod("SetSequence").Invoke(preview, new[] { sequence });
                var model = (GameObject)previewType.GetField("model", flags).GetValue(preview);
                MeshFilter head = System.Linq.Enumerable.First(model.GetComponentsInChildren<MeshFilter>(true),
                    item => item.transform.parent != null && item.transform.parent.name == "Chr_Head_Male_00");
                Assert.That(head.GetComponent<MeshRenderer>().enabled, Is.True);
                Assert.That(head.transform.parent.GetComponent<SkinnedMeshRenderer>().enabled, Is.False);
                bakedMesh = head.sharedMesh;
                MethodInfo advance = previewType.GetMethod("Advance", flags);
                MethodInfo bake = previewType.GetMethod("UpdateBakedMeshes", flags);
                advance.Invoke(preview, new object[] { 0.5f });
                bake.Invoke(preview, null);
                Vector3[] before = bakedMesh.vertices;
                Assert.That(before, Is.Not.Empty);
                var bakedWorldBounds = new Bounds(head.transform.TransformPoint(before[0]), Vector3.zero);
                foreach (Vector3 vertex in before)
                    bakedWorldBounds.Encapsulate(head.transform.TransformPoint(vertex));
                Bounds skinBounds = head.transform.parent.GetComponent<SkinnedMeshRenderer>().bounds;
                Assert.That(Vector3.Distance(bakedWorldBounds.center, skinBounds.center), Is.LessThan(0.2f),
                    "The preview mesh must preserve the skinned renderer's position and scale.");
                Assert.That(Vector3.Distance(bakedWorldBounds.size, skinBounds.size), Is.LessThan(0.6f),
                    "The preview mesh must preserve the skinned renderer's dimensions.");
                var framedBounds = (Bounds)previewType.GetField("bounds", flags).GetValue(preview);
                Assert.That(framedBounds.Contains(skinBounds.center), Is.True, "The camera must frame the character.");
                advance.Invoke(preview, new object[] { 0.8f });
                bake.Invoke(preview, null);
                Vector3[] after = bakedMesh.vertices;
                float maxDisplacement = 0f;
                for (int i = 0; i < before.Length; i++)
                    maxDisplacement = Mathf.Max(maxDisplacement,
                        Vector3.Distance(head.transform.TransformPoint(before[i]), head.transform.TransformPoint(after[i])));
                Assert.That(maxDisplacement, Is.GreaterThan(0.001f));
            }
            finally
            {
                preview.Dispose();
            }
            Assert.That(bakedMesh == null, Is.True, "Preview mesh should be destroyed on close.");
        }

        [Test]
        public void PreviewCopiesOnlyVisualsAndDisposesThem()
        {
            Type previewType = Type.GetType("EditorTools.DialogueAnimationPreview, Assembly-CSharp-Editor", true);
            var preview = (IDisposable)Activator.CreateInstance(previewType, true);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Scopes/NPC.prefab");
            Assert.That(prefab, Is.Not.Null);
            GameObject copy = null;
            Material generatedMaterial = null;
            try
            {
                previewType.GetMethod("SetModel").Invoke(preview, new object[] { prefab });
                Assert.That(previewType.GetProperty("IsReady").GetValue(preview), Is.EqualTo(true),
                    previewType.GetProperty("Error").GetValue(preview)?.ToString());
                copy = (GameObject)previewType.GetField("model", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(preview);
                Assert.That(copy.GetComponentsInChildren<Renderer>(true), Is.Not.Empty);
                Assert.That(copy.GetComponentsInChildren<MonoBehaviour>(true), Is.Empty);
                var materials = (System.Collections.IDictionary)previewType.GetField("previewMaterials", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(preview);
                foreach (Material material in materials.Values) { generatedMaterial = material; break; }
                Assert.That(generatedMaterial, Is.Not.Null);
            }
            finally
            {
                preview.Dispose();
            }
            Assert.That(copy == null, Is.True, "Preview model should be destroyed on close.");
            Assert.That(generatedMaterial == null, Is.True, "Temporary preview materials should be destroyed on close.");
        }

        [Test]
        public void SearchMatchesMultipleTermsWithoutCaseSensitivity()
        {
            Type selector = Type.GetType("EditorTools.DialogueAnimationSelector, Assembly-CSharp-Editor", true);
            MethodInfo matches = selector.GetMethod("MatchesSearch", BindingFlags.Static | BindingFlags.NonPublic);
            const string candidate = "Polygon_Lean_B_Base Polygon Lean B Base Lean B Base";
            Assert.That(matches.Invoke(null, new object[] { candidate, new[] { "LEAN", "base" } }), Is.EqualTo(true));
            Assert.That(matches.Invoke(null, new object[] { candidate, new[] { "Polygon_Lean" } }), Is.EqualTo(true));
            Assert.That(matches.Invoke(null, new object[] { candidate, new[] { "lean", "phone" } }), Is.EqualTo(false));
        }

        [Test]
        public void SelectionWritesSparseEnumValuesToPhraseAndAnswerAndSupportsUndo()
        {
            Type phraseType = Type.GetType("Dialogs.Graph.Model.DialogPhrase, Assembly-CSharp", true);
            Type animationType = Type.GetType("Dialogue.DialogueAnimation, Assembly-CSharp", true);
            Type selectorType = Type.GetType("EditorTools.DialogueAnimationSelector, Assembly-CSharp-Editor", true);
            MethodInfo select = selectorType.GetMethod("ApplySelection", BindingFlags.Static | BindingFlags.NonPublic);
            var phrase = ScriptableObject.CreateInstance(phraseType);
            try
            {
                var serialized = new SerializedObject(phrase);
                serialized.FindProperty("answers").arraySize = 1;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                int value = Convert.ToInt32(Enum.Parse(animationType, "Polygon_Lean_B_Base"));

                select.Invoke(null, new object[] { new Object[] { phrase }, "animation", value });
                serialized.Update();
                Assert.That(serialized.FindProperty("animation").intValue, Is.EqualTo(value));

                Undo.IncrementCurrentGroup();
                select.Invoke(null, new object[] { new Object[] { phrase }, "answers.Array.data[0].animation", value });
                serialized.Update();
                Assert.That(serialized.FindProperty("answers.Array.data[0].animation").intValue, Is.EqualTo(value));
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                serialized.Update();
                Assert.That(serialized.FindProperty("answers.Array.data[0].animation").intValue, Is.Zero);
                Assert.That(serialized.FindProperty("animation").intValue, Is.EqualTo(value));
            }
            finally
            {
                Object.DestroyImmediate(phrase);
            }
        }
    }
}
