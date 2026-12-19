using System;
using System.Collections.Generic;
using System.Linq;
using Dialogue;
using Inventory;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using Object = UnityEngine.Object;

namespace EditorTools
{
    /// <summary>Resolves the same Animator branches used at runtime, without changing game state.</summary>
    internal sealed class DialogueAnimationPreviewCatalog
    {
        internal readonly struct Sequence
        {
            public readonly AnimationClip Enter;
            public readonly AnimationClip Loop;
            public readonly AnimationClip Exit;
            public readonly RuntimeAnimatorController Controller;
            public readonly DialogueAnimation Animation;
            public readonly CharacterGender Gender;
            public readonly int Layer;
            public readonly int StartHash;
            public readonly int LoopHash;
            public bool IsContinuous => Loop != null;
            public bool IsValid => Enter != null;

            public Sequence(AnimationClip enter, AnimationClip loop, AnimationClip exit,
                RuntimeAnimatorController controller, DialogueAnimation animation, CharacterGender gender,
                int layer, int startHash, int loopHash)
            {
                Enter = enter;
                Loop = loop;
                Exit = exit;
                Controller = controller;
                Animation = animation;
                Gender = gender;
                Layer = layer;
                StartHash = startHash;
                LoopHash = loopHash;
            }
        }

        private readonly Dictionary<(DialogueAnimation, CharacterGender), Sequence> sequences = new();
        public bool HasEntries => sequences.Count != 0;

        public DialogueAnimationPreviewCatalog(RuntimeAnimatorController runtimeController)
        {
            var playbackController = runtimeController;
            while (runtimeController is AnimatorOverrideController overrides)
                runtimeController = overrides.runtimeAnimatorController;
            if (runtimeController is not AnimatorController controller) return;
            var layers = controller.layers;
            int layerIndex = Array.FindIndex(layers, item => item.name == "Idle Animations");
            var layer = layerIndex >= 0 ? layers[layerIndex] : null;
            var machine = layer?.stateMachine;
            var empty = machine?.states.FirstOrDefault(item => item.state != null && item.state.name == "Empty Idle").state;
            if (empty == null) return;

            foreach (AnimatorStateTransition transition in empty.transitions)
            {
                if (transition.destinationState == null) continue;
                var conditions = transition.conditions;
                if (!conditions.Any(item => item.parameter == "Idle Action Start")) continue;
                var actionCondition = conditions.FirstOrDefault(item => item.parameter == "Idle Action");
                var genderCondition = conditions.FirstOrDefault(item => item.parameter == "Idle Is Female");
                if (actionCondition.parameter != "Idle Action" || genderCondition.parameter != "Idle Is Female") continue;
                var animation = (DialogueAnimation)(int)actionCondition.threshold;
                var gender = genderCondition.mode == AnimatorConditionMode.If ? CharacterGender.Female : CharacterGender.Male;
                AnimatorState first = transition.destinationState;
                AnimatorState loop = first.transitions.FirstOrDefault(item => item.hasExitTime &&
                    item.destinationState != null && item.destinationState != empty)?.destinationState;
                AnimatorState exit = loop?.transitions.FirstOrDefault(item =>
                    item.conditions.Any(condition => condition.parameter == "Idle Action End"))?.destinationState;
                sequences[(animation, gender)] = new Sequence(first.motion as AnimationClip,
                    loop?.motion as AnimationClip, exit?.motion as AnimationClip, playbackController,
                    animation, gender, layerIndex, Animator.StringToHash(first.name),
                    loop != null ? Animator.StringToHash(loop.name) : 0);
            }
        }

        public Sequence Get(DialogueAnimation animation, CharacterGender gender) =>
            sequences.TryGetValue((animation, gender), out var sequence) ? sequence : default;

        public bool IsContinuous(DialogueAnimation animation) =>
            Get(animation, CharacterGender.Male).IsContinuous || Get(animation, CharacterGender.Female).IsContinuous;
    }

    /// <summary>Builds a renderer-and-bones-only copy in a preview scene; no NPC scripts run.</summary>
    internal sealed class DialogueAnimationPreview : IDisposable
    {
        private PreviewRenderUtility preview;
        private GameObject model;
        private Animator animator;
        private PlayableGraph animationGraph;
        private AnimationPlayableOutput animationOutput;
        private AnimatorControllerPlayable controllerPlayable;
        private bool actionStarted;
        private bool endRequested;
        private Bounds bounds;
        private float yaw = 155f;
        private float pitch = 10f;
        private float zoom = 1f;
        private double lastUpdateTime;
        private bool playing = true;
        private DialogueAnimationPreviewCatalog.Sequence sequence;
        private readonly Dictionary<Material, Material> previewMaterials = new();
        private readonly List<(SkinnedMeshRenderer Renderer, Mesh Mesh)> bakedMeshes = new();

        public bool IsReady => preview != null && model != null && animator != null;
        public bool HasAnimation => sequence.IsValid;
        public bool IsPlaying => playing;
        public string Error { get; private set; }

        public void SetModel(GameObject source)
        {
            DisposePreview();
            Error = null;
            var sourceAnimator = source != null ? source.GetComponentInChildren<Animator>(true) : null;
            if (sourceAnimator == null || sourceAnimator.avatar == null || !sourceAnimator.avatar.isHuman)
            {
                Error = "Choose a model with a humanoid Animator and Avatar.";
                return;
            }

            var requiredTransforms = CollectPreviewTransforms(sourceAnimator);
            var map = new Dictionary<Transform, Transform>();
            model = CopyHierarchy(sourceAnimator.transform, null, map, requiredTransforms);
            model.transform.position = Vector3.zero;
            model.transform.rotation = Quaternion.identity;
            model.SetActive(true);
            animator = model.AddComponent<Animator>();
            animator.avatar = sourceAnimator.avatar;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.fireEvents = false;
            var boundsRenderers = new List<Renderer>();
            foreach (var sourceRenderer in sourceAnimator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!sourceRenderer.enabled || !IsActiveWithin(sourceRenderer.transform, sourceAnimator.transform) || sourceRenderer.sharedMesh == null) continue;
                var target = map[sourceRenderer.transform].gameObject.AddComponent<SkinnedMeshRenderer>();
                target.sharedMesh = sourceRenderer.sharedMesh;
                target.sharedMaterials = GetPreviewMaterials(sourceRenderer.sharedMaterials);
                target.bones = sourceRenderer.bones.Select(bone => bone != null && map.TryGetValue(bone, out var mapped) ? mapped : null).ToArray();
                if (sourceRenderer.rootBone != null && map.TryGetValue(sourceRenderer.rootBone, out var root)) target.rootBone = root;
                target.localBounds = sourceRenderer.localBounds;
                target.updateWhenOffscreen = true;
                for (int i = 0; i < target.sharedMesh.blendShapeCount; i++)
                    target.SetBlendShapeWeight(i, sourceRenderer.GetBlendShapeWeight(i));

                // The preview scene does not receive the normal Edit Mode skinning update.
                // Bake the pose into a preview-only mesh before each camera render.
                var baked = new Mesh { hideFlags = HideFlags.HideAndDontSave };
                var bakedObject = new GameObject("Preview baked mesh") { hideFlags = HideFlags.HideAndDontSave };
                bakedObject.transform.SetParent(target.transform, false);
                bakedObject.AddComponent<MeshFilter>().sharedMesh = baked;
                bakedObject.AddComponent<MeshRenderer>().sharedMaterials = target.sharedMaterials;
                target.enabled = false;
                bakedMeshes.Add((target, baked));
                boundsRenderers.Add(target);
            }
            foreach (var sourceRenderer in sourceAnimator.GetComponentsInChildren<MeshRenderer>(true))
            {
                var sourceFilter = sourceRenderer.GetComponent<MeshFilter>();
                if (!sourceRenderer.enabled || sourceFilter == null || sourceFilter.sharedMesh == null ||
                    !IsActiveWithin(sourceRenderer.transform, sourceAnimator.transform)) continue;
                var targetObject = map[sourceRenderer.transform].gameObject;
                targetObject.AddComponent<MeshFilter>().sharedMesh = sourceFilter.sharedMesh;
                var targetRenderer = targetObject.AddComponent<MeshRenderer>();
                targetRenderer.sharedMaterials = GetPreviewMaterials(sourceRenderer.sharedMaterials);
                boundsRenderers.Add(targetRenderer);
            }

            preview = new PreviewRenderUtility();
#pragma warning disable CS0618
            preview.AddSingleGO(model);
#pragma warning restore CS0618
            preview.cameraFieldOfView = 30f;
            preview.camera.nearClipPlane = 0.01f;
            preview.camera.farClipPlane = 100f;
            preview.camera.clearFlags = CameraClearFlags.SolidColor;
            preview.camera.backgroundColor = new Color(0.16f, 0.16f, 0.16f);
            preview.ambientColor = new Color(0.65f, 0.65f, 0.65f);
            preview.lights[0].intensity = 1.8f;
            preview.lights[0].transform.rotation = Quaternion.Euler(25f, 155f, 0f);
            preview.lights[1].intensity = 1f;
            UpdateBakedMeshes();
            var renderers = boundsRenderers.Where(item => item != null && item.gameObject.activeInHierarchy).ToArray();
            if (renderers.Length == 0)
            {
                Error = "The selected model has no visible renderers.";
                DisposePreview();
                return;
            }
            bounds = renderers[0].bounds;
            foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
            if (bounds.size.sqrMagnitude < 0.0001f) bounds = new Bounds(Vector3.up, new Vector3(1f, 2f, 1f));
            ResetTime();
        }

        public void SetSequence(DialogueAnimationPreviewCatalog.Sequence value)
        {
            sequence = value;
            ResetTime();
        }

        public void SetPlaying(bool value)
        {
            if (playing == value) return;
            playing = value;
            lastUpdateTime = EditorApplication.timeSinceStartup;
        }

        public void ResetTime()
        {
            if (animationGraph.IsValid()) animationGraph.Destroy();
            animationGraph = default;
            controllerPlayable = default;
            actionStarted = false;
            endRequested = false;
            lastUpdateTime = EditorApplication.timeSinceStartup;
            if (animator == null || !sequence.IsValid || sequence.Controller == null) return;

            animator.Rebind();
            animationGraph = PlayableGraph.Create("Dialogue animation preview");
            animationGraph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            animationOutput = AnimationPlayableOutput.Create(animationGraph, "Preview", animator);
            controllerPlayable = AnimatorControllerPlayable.Create(animationGraph, sequence.Controller);
            animationOutput.SetSourcePlayable(controllerPlayable);
            animationGraph.Play();
            animationGraph.Evaluate(0f);
            StartAction();
        }

        private void StartAction()
        {
            controllerPlayable.ResetTrigger("Idle Action End");
            controllerPlayable.SetInteger("Idle Action", (int)sequence.Animation);
            controllerPlayable.SetBool("Idle Is Female", sequence.Gender == CharacterGender.Female);
            controllerPlayable.SetTrigger("Idle Action Start");
            actionStarted = false;
            endRequested = false;
        }

        private void Advance(float elapsed)
        {
            if (!animationGraph.IsValid() || elapsed <= 0f) return;
            // Small steps preserve the controller's transitions even if an editor frame is delayed.
            while (elapsed > 0f)
            {
                float step = Mathf.Min(elapsed, 1f / 30f);
                animationGraph.Evaluate(step);
                elapsed -= step;
                var state = controllerPlayable.GetCurrentAnimatorStateInfo(sequence.Layer);
                bool transitioning = controllerPlayable.IsInTransition(sequence.Layer);
                if (state.shortNameHash == sequence.StartHash || state.shortNameHash == sequence.LoopHash)
                    actionStarted = true;
                if (sequence.IsContinuous && !endRequested && !transitioning &&
                    state.shortNameHash == sequence.LoopHash && state.normalizedTime >= 1f)
                {
                    controllerPlayable.SetTrigger("Idle Action End");
                    endRequested = true;
                }
                if (actionStarted && !transitioning && state.shortNameHash == Animator.StringToHash("Empty Idle"))
                    StartAction();
            }
        }

        public void Draw(Rect rect)
        {
            if (!IsReady || !sequence.IsValid || rect.width < 2f || rect.height < 2f) return;
            var evt = Event.current;
            if (rect.Contains(evt.mousePosition) && evt.type == EventType.MouseDrag && evt.button == 0)
            {
                yaw += evt.delta.x * 0.5f;
                pitch = Mathf.Clamp(pitch - evt.delta.y * 0.5f, -60f, 60f);
                evt.Use();
            }
            else if (rect.Contains(evt.mousePosition) && evt.type == EventType.ScrollWheel)
            {
                zoom = Mathf.Clamp(zoom * (1f + evt.delta.y * 0.04f), 0.5f, 2.5f);
                evt.Use();
            }
            if (evt.type != EventType.Repaint) return;

            double now = EditorApplication.timeSinceStartup;
            float elapsed = (float)Math.Min(Math.Max(0d, now - lastUpdateTime), 0.25d);
            lastUpdateTime = now;
            if (playing) Advance(elapsed);
            UpdateBakedMeshes();

            float radius = Mathf.Max(bounds.extents.magnitude, 0.5f);
            float distance = radius / Mathf.Tan(15f * Mathf.Deg2Rad) * zoom;
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            preview.camera.transform.position = bounds.center + rotation * new Vector3(0f, 0f, -distance);
            preview.camera.transform.LookAt(bounds.center);
            preview.BeginPreview(rect, GUIStyle.none);
            preview.Render();
            preview.EndAndDrawPreview(rect);
        }

        private void UpdateBakedMeshes()
        {
            foreach (var item in bakedMeshes)
                if (item.Renderer != null && item.Mesh != null) item.Renderer.BakeMesh(item.Mesh, useScale: true);
        }

        public void Dispose() => DisposePreview();

        private void DisposePreview()
        {
            if (animationGraph.IsValid()) animationGraph.Destroy();
            animationGraph = default;
            controllerPlayable = default;
            if (preview != null) preview.Cleanup();
            else if (model != null) Object.DestroyImmediate(model);
            foreach (var item in bakedMeshes)
                if (item.Mesh != null) Object.DestroyImmediate(item.Mesh);
            bakedMeshes.Clear();
            foreach (var material in previewMaterials.Values)
                if (material != null) Object.DestroyImmediate(material);
            previewMaterials.Clear();
            preview = null;
            model = null;
            animator = null;
        }

        private Material[] GetPreviewMaterials(Material[] sourceMaterials)
        {
            var result = new Material[sourceMaterials.Length];
            for (int i = 0; i < sourceMaterials.Length; i++)
            {
                Material source = sourceMaterials[i];
                if (source == null) continue;
                if (!previewMaterials.TryGetValue(source, out Material material))
                {
                    // PreviewRenderUtility uses Unity's preview renderer; SRP-only shaders can be invisible there.
                    material = new Material(Shader.Find("Standard")) { hideFlags = HideFlags.HideAndDontSave };
                    Texture texture = source.HasProperty("_BaseMap") ? source.GetTexture("_BaseMap") : null;
                    if (texture == null && source.HasProperty("_MainTex")) texture = source.GetTexture("_MainTex");
                    if (texture == null && source.HasProperty("_Texture")) texture = source.GetTexture("_Texture");
                    material.mainTexture = texture;
                    if (source.HasProperty("_BaseColor")) material.color = source.GetColor("_BaseColor");
                    else if (source.HasProperty("_Color")) material.color = source.GetColor("_Color");
                    previewMaterials.Add(source, material);
                }
                result[i] = material;
            }
            return result;
        }

        private static HashSet<Transform> CollectPreviewTransforms(Animator sourceAnimator)
        {
            var root = sourceAnimator.transform;
            var required = new HashSet<Transform>();
            foreach (var transform in sourceAnimator.GetComponentsInChildren<Transform>(true))
            {
                if (IsActiveWithin(transform, root)) AddWithAncestors(transform, root, required);
            }

            foreach (var renderer in sourceAnimator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!renderer.enabled || !IsActiveWithin(renderer.transform, root) || renderer.sharedMesh == null)
                    continue;
                foreach (var bone in renderer.bones) AddWithAncestors(bone, root, required);
                AddWithAncestors(renderer.rootBone, root, required);
            }
            return required;
        }

        private static void AddWithAncestors(Transform transform, Transform root, HashSet<Transform> required)
        {
            for (var current = transform; current != null; current = current.parent)
            {
                required.Add(current);
                if (current == root) break;
            }
        }

        private static GameObject CopyHierarchy(Transform source, Transform parent,
            Dictionary<Transform, Transform> map, HashSet<Transform> required)
        {
            var copy = new GameObject(source.name) { hideFlags = HideFlags.HideAndDontSave };
            copy.transform.SetParent(parent, false);
            copy.transform.localPosition = source.localPosition;
            copy.transform.localRotation = source.localRotation;
            copy.transform.localScale = source.localScale;
            map[source] = copy.transform;
            foreach (Transform child in source)
                if (required.Contains(child)) CopyHierarchy(child, copy.transform, map, required);
            copy.SetActive(source.gameObject.activeSelf);
            return copy;
        }

        private static bool IsActiveWithin(Transform item, Transform root)
        {
            for (Transform current = item; current != null && current != root; current = current.parent)
                if (!current.gameObject.activeSelf) return false;
            return true;
        }
    }
}
