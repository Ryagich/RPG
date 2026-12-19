using Container;
using UnityEditor;
using UnityEngine;

namespace EditorTools
{
    [CustomEditor(typeof(NpcLifetimeScope))]
    public sealed class NpcLifetimeScopeEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.ObjectField(
                    "Script",
                    MonoScript.FromMonoBehaviour((NpcLifetimeScope)target),
                    typeof(NpcLifetimeScope),
                    false);
            }

            EditorGUILayout.Space(4f);
            var canTalk = serializedObject.FindProperty("canTalk");
            var property = serializedObject.GetIterator();
            var enterChildren = true;
            while (property.NextVisible(enterChildren))
            {
                enterChildren = false;
                if (property.name == "m_Script" || property.name == "idleAnimation" || property.name == "dialog" && canTalk != null && !canTalk.boolValue)
                {
                    continue;
                }

                if (property.name == "pickNoseDuration")
                {
                    EditorGUILayout.Space();
                    EditorGUILayout.LabelField("Animations", EditorStyles.boldLabel);
                    var controller = ((NpcLifetimeScope)target).IdleAnimationController;
                    var animationProperty = serializedObject.FindProperty("idleAnimation");
                    EditorGUILayout.PropertyField(animationProperty, new GUIContent("Animation"));
                    var animation = (Dialogue.DialogueAnimation)animationProperty.intValue;
                    using (new EditorGUI.DisabledScope(!Application.isPlaying || controller == null || !controller.Available || (!controller.Requested && !controller.CanPlay(animation))))
                    {
                        bool value = EditorGUILayout.Toggle("Play", controller != null && controller.Requested);
                        if (controller != null && value != controller.Requested) controller.SetRequested(value, animation);
                    }
                    if (Application.isPlaying) Repaint();
                    EditorGUILayout.PropertyField(property, new GUIContent("Duration (seconds)"));
                    continue;
                }
                EditorGUILayout.PropertyField(property, true);
            }

            serializedObject.ApplyModifiedProperties();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Apply Visual Configs", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button("Apply Appearance"))
                    NpcVisualConfigApplier.Apply((NpcLifetimeScope)target, appearance: true, equipment: false);
                if (GUILayout.Button("Apply Equipment Meshes"))
                    NpcVisualConfigApplier.Apply((NpcLifetimeScope)target, appearance: false, equipment: true);
                if (GUILayout.Button("Apply Appearance and Equipment"))
                    NpcVisualConfigApplier.Apply((NpcLifetimeScope)target, appearance: true, equipment: true);
            }
            EditorGUILayout.HelpBox("Equipment uses the NPC override or a randomly selected faction item set. Random loot and saved inventory are not previewed.", MessageType.Info);
        }
    }
}
