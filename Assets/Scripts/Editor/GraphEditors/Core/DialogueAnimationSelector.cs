using System;
using System.Collections.Generic;
using System.Linq;
using Container;
using Dialogue;
using Inventory;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace EditorTools
{
    [CustomPropertyDrawer(typeof(DialogueAnimation))]
    internal sealed class DialogueAnimationDrawer : PropertyDrawer
    {
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            EditorGUI.BeginProperty(position, label, property);
            Rect field = EditorGUI.PrefixLabel(position, label);
            string value = property.hasMultipleDifferentValues ? "—" : DialogueAnimationSelector.DisplayName(property.intValue);
            if (EditorGUI.DropdownButton(field, new GUIContent(value), FocusType.Keyboard))
                DialogueAnimationSelector.Show(field, property);
            EditorGUI.EndProperty();
        }
    }

    /// <summary>Search, browse and preview authored NPC animations without modifying game state.</summary>
    internal sealed class DialogueAnimationSelector : EditorWindow
    {
        internal enum GenderFilter { All, Male, Female }
        internal enum MotionFilter { All, OneShot, Continuous }
        private static DialogueAnimationSelector activeWindow;

        [SerializeField] private UnityEngine.Object[] targets;
        [SerializeField] private string propertyPath;
        [SerializeField] private int selectedValue;
        [SerializeField] private int highlightedValue;
        [SerializeField] private GameObject previewSource;
        [SerializeField] private CharacterGender previewGender;
        private EditorWindow owner;
        [NonSerialized] private SearchField searchField;
        private readonly HashSet<string> expandedCategories = new();
        private readonly HashSet<int> favorites = new();
        private List<Entry> entries;
        private DialogueAnimationPreviewCatalog catalog;
        private DialogueAnimationPreview preview;
        private string search = string.Empty;
        private string category;
        private string subcategory;
        private Vector2 treeScroll;
        private Vector2 listScroll;
        private bool focusSearch = true;
        private bool favoritesOnly;
        private GenderFilter genderFilter;
        private MotionFilter motionFilter;
        private double nextRepaint;

        private readonly struct Entry
        {
            public readonly int Value;
            public readonly string Name;
            public readonly string SearchText;
            public readonly string Category;
            public readonly string Subcategory;
            public readonly CharacterGender? OnlyGender;
            public readonly bool IsContinuous;

            public Entry(DialogueAnimation animation, DialogueAnimationPreviewCatalog catalog)
            {
                Value = (int)animation;
                string raw = animation.ToString();
                string clean = raw.StartsWith("Polygon_", StringComparison.Ordinal) ? raw.Substring("Polygon_".Length) : raw;
                string[] parts = clean.Split('_');
                Category = parts[0];
                Subcategory = parts.Length >= 3 ? parts[1] : string.Empty;
                string readable = string.Join(" ", parts.Select(ReadablePart));
                var field = typeof(DialogueAnimation).GetField(raw);
                var restriction = field?.GetCustomAttributes(typeof(CharacterGenderOnlyAttribute), false)
                    .OfType<CharacterGenderOnlyAttribute>().FirstOrDefault();
                OnlyGender = restriction?.Gender;
                string gender = restriction == null ? string.Empty :
                    restriction.Gender == CharacterGender.Female ? " (female only)" : " (male only)";
                Name = readable + gender;
                SearchText = raw + " " + raw.Replace('_', ' ') + " " + Name;
                IsContinuous = catalog != null && catalog.IsContinuous(animation);
            }
        }

        private static string ReadablePart(string value) => value switch
        {
            "B" => "Back",
            "F" => "Forward",
            "L" => "Left",
            "R" => "Right",
            _ => ObjectNames.NicifyVariableName(value)
        };

        public static string DisplayName(int value)
        {
            if (!Enum.IsDefined(typeof(DialogueAnimation), value)) return $"Unknown ({value})";
            return new Entry((DialogueAnimation)value, null).Name;
        }

        public static void Show(Rect activator, SerializedProperty property)
        {
            activeWindow?.Close();
            var window = CreateInstance<DialogueAnimationSelector>();
            window.targets = property.serializedObject.targetObjects;
            window.propertyPath = property.propertyPath;
            window.selectedValue = property.intValue;
            window.highlightedValue = property.intValue;
            window.owner = focusedWindow;
            var npc = window.targets.OfType<NpcLifetimeScope>().FirstOrDefault();
            window.previewSource = npc != null ? npc.gameObject : FindDefaultPreviewSource();
            var previewNpc = npc != null ? npc : window.previewSource != null
                ? window.previewSource.GetComponent<NpcLifetimeScope>()
                : null;
            window.previewGender = previewNpc != null ? previewNpc.Gender : CharacterGender.Male;
            window.titleContent = new GUIContent("Animations");
            window.minSize = new Vector2(800f, 480f);
            Rect mainWindow = EditorGUIUtility.GetMainWindowPosition();
            float width = Mathf.Min(1050f, Mathf.Max(800f, mainWindow.width));
            float height = Mathf.Min(650f, Mathf.Max(480f, mainWindow.height));
            window.Rebuild();
            int selectedIndex = window.entries.FindIndex(entry => entry.Value == window.selectedValue);
            if (selectedIndex > 0)
                window.listScroll.y = Mathf.Max(0f, selectedIndex * (EditorGUIUtility.singleLineHeight + 6f) - 120f);
            window.Show();
            window.position = new Rect(mainWindow.center.x - width * 0.5f, mainWindow.center.y - height * 0.5f, width, height);
            window.Focus();
            activeWindow = window;
        }

        private void OnEnable()
        {
            searchField ??= new SearchField();
            EditorApplication.update += UpdatePreview;
        }

        private void OnDisable()
        {
            EditorApplication.update -= UpdatePreview;
            preview?.Dispose();
            preview = null;
            if (activeWindow == this) activeWindow = null;
        }

        private void UpdatePreview()
        {
            if (preview == null || !preview.IsReady || !preview.HasAnimation || !preview.IsPlaying) return;
            if (EditorApplication.timeSinceStartup < nextRepaint) return;
            const double interval = 1d / 60d;
            double now = EditorApplication.timeSinceStartup;
            nextRepaint = now - nextRepaint > interval ? now + interval : nextRepaint + interval;
            Repaint();
        }

        private void Rebuild()
        {
            if (preview == null) preview = new DialogueAnimationPreview();
            var animator = previewSource != null ? previewSource.GetComponentInChildren<Animator>(true) : null;
            var fallback = animator != null && animator.runtimeAnimatorController != null ? animator :
                FindDefaultPreviewSource()?.GetComponentInChildren<Animator>(true);
            catalog = new DialogueAnimationPreviewCatalog(fallback != null ? fallback.runtimeAnimatorController : null);
            if (!catalog.HasEntries)
            {
                var defaultAnimator = FindDefaultPreviewSource()?.GetComponentInChildren<Animator>(true);
                catalog = new DialogueAnimationPreviewCatalog(defaultAnimator != null ? defaultAnimator.runtimeAnimatorController : null);
            }
            entries = Enum.GetValues(typeof(DialogueAnimation)).Cast<DialogueAnimation>()
                .Select(value => new Entry(value, catalog))
                .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase).ToList();
            LoadFavorites();
            preview.SetModel(previewSource);
            UpdateSequence();
        }

        private static GameObject FindDefaultPreviewSource()
        {
            const string folder = "Assets/Prefabs/Scopes";
            if (!AssetDatabase.IsValidFolder(folder)) return null;
            foreach (string id in AssetDatabase.FindAssets("t:Prefab", new[] { folder })
                         .OrderBy(id => AssetDatabase.GUIDToAssetPath(id).Count(character => character == '/'))
                         .ThenBy(id => AssetDatabase.GUIDToAssetPath(id), StringComparer.Ordinal))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(id));
                var npc = prefab != null ? prefab.GetComponent<NpcLifetimeScope>() : null;
                if (npc != null && npc.GetType() == typeof(NpcLifetimeScope) && prefab.GetComponentInChildren<Animator>(true) != null)
                    return prefab;
            }
            return null;
        }

        private string FavoritesKey => "RPG.DialogueAnimationFavorites." + Hash128.Compute(Application.dataPath);

        private void LoadFavorites()
        {
            favorites.Clear();
            foreach (string item in EditorPrefs.GetString(FavoritesKey, string.Empty).Split(','))
                if (int.TryParse(item, out int value) && Enum.IsDefined(typeof(DialogueAnimation), value)) favorites.Add(value);
        }

        private void ToggleFavorite(int value)
        {
            if (!favorites.Add(value)) favorites.Remove(value);
            EditorPrefs.SetString(FavoritesKey, string.Join(",", favorites.OrderBy(item => item)));
        }

        private void OnGUI()
        {
            if (targets == null || targets.Length == 0 || targets.All(target => target == null))
            {
                Close();
                return;
            }
            if (entries == null) Rebuild();
            if (focusSearch) { searchField.SetFocus(); focusSearch = false; }
            string updated = searchField.OnGUI(EditorGUILayout.GetControlRect(), search);
            if (!string.Equals(updated, search, StringComparison.Ordinal)) { search = updated; listScroll = Vector2.zero; }
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            GUILayout.Label("Gender", EditorStyles.miniLabel, GUILayout.Width(44f));
            genderFilter = (GenderFilter)EditorGUILayout.EnumPopup(genderFilter, EditorStyles.toolbarPopup, GUILayout.Width(100f));
            GUILayout.Label("Type", EditorStyles.miniLabel, GUILayout.Width(30f));
            motionFilter = (MotionFilter)EditorGUILayout.EnumPopup(motionFilter, EditorStyles.toolbarPopup, GUILayout.Width(110f));
            favoritesOnly = GUILayout.Toggle(favoritesOnly, "Favorites only", EditorStyles.toolbarButton, GUILayout.Width(100f));
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            DrawCategories();
            DrawList();
            DrawPreview();
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Cancel", GUILayout.Width(95f))) Close();
            using (new EditorGUI.DisabledScope(!Enum.IsDefined(typeof(DialogueAnimation), highlightedValue)))
                if (GUILayout.Button("Use animation", GUILayout.Width(140f))) Commit();
            EditorGUILayout.EndHorizontal();
        }

        private void DrawCategories()
        {
            EditorGUILayout.BeginVertical(GUILayout.Width(180f), GUILayout.ExpandHeight(true));
            EditorGUILayout.LabelField("Categories", EditorStyles.boldLabel);
            treeScroll = EditorGUILayout.BeginScrollView(treeScroll, GUILayout.ExpandHeight(true));
            if (GUILayout.Button("All animations", category == null ? EditorStyles.miniButtonMid : EditorStyles.label))
            { category = null; subcategory = null; listScroll = Vector2.zero; }
            foreach (var group in entries.GroupBy(entry => entry.Category).OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase))
            {
                var children = group.Where(item => !string.IsNullOrEmpty(item.Subcategory))
                    .GroupBy(item => item.Subcategory).Where(item => item.Count() > 1)
                    .OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase).ToList();
                EditorGUILayout.BeginHorizontal();
                bool expanded = expandedCategories.Contains(group.Key);
                if (children.Count > 0)
                {
                    Rect foldoutRect = GUILayoutUtility.GetRect(15f, EditorGUIUtility.singleLineHeight, GUILayout.Width(15f));
                    bool next = EditorGUI.Foldout(foldoutRect, expanded, GUIContent.none, false);
                    if (next) expandedCategories.Add(group.Key); else expandedCategories.Remove(group.Key);
                    expanded = next;
                }
                else GUILayout.Space(15f);
                string label = ReadablePart(group.Key) + " (" + group.Count() + ")";
                if (GUILayout.Button(label, category == group.Key && subcategory == null ? EditorStyles.miniButtonMid : EditorStyles.label))
                { category = group.Key; subcategory = null; listScroll = Vector2.zero; }
                EditorGUILayout.EndHorizontal();
                if (!expanded) continue;
                foreach (var child in children)
                {
                    EditorGUILayout.BeginHorizontal();
                    GUILayout.Space(22f);
                    string childLabel = ReadablePart(child.Key) + " (" + child.Count() + ")";
                    if (GUILayout.Button(childLabel, category == group.Key && subcategory == child.Key ? EditorStyles.miniButtonMid : EditorStyles.label))
                    { category = group.Key; subcategory = child.Key; listScroll = Vector2.zero; }
                    EditorGUILayout.EndHorizontal();
                }
            }
            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
        }

        private void DrawList()
        {
            EditorGUILayout.BeginVertical(GUILayout.Width(310f), GUILayout.ExpandHeight(true));
            string[] terms = (search ?? string.Empty).Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            var matches = entries.Where(entry =>
                (category == null || entry.Category == category) &&
                (subcategory == null || entry.Subcategory == subcategory) &&
                MatchesFilters(entry.OnlyGender, entry.IsContinuous, favorites.Contains(entry.Value),
                    genderFilter, motionFilter, favoritesOnly) &&
                MatchesSearch(entry.SearchText, terms)).ToList();
            EditorGUILayout.LabelField($"Animations ({matches.Count})", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Click to preview · Double-click to use", EditorStyles.miniLabel);
            Rect viewport = GUILayoutUtility.GetRect(100f, 10000f, 100f, 10000f,
                GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            const float rowHeight = 24f;
            float contentWidth = Mathf.Max(0f, viewport.width - 16f);
            listScroll = GUI.BeginScrollView(viewport, listScroll,
                new Rect(0f, 0f, contentWidth, matches.Count * rowHeight));
            int first = Mathf.Clamp(Mathf.FloorToInt(listScroll.y / rowHeight), 0, matches.Count);
            int last = Mathf.Clamp(Mathf.CeilToInt((listScroll.y + viewport.height) / rowHeight), first, matches.Count);
            for (int i = first; i < last; i++)
            {
                Entry entry = matches[i];
                var row = new Rect(0f, i * rowHeight, contentWidth, rowHeight - 2f);
                if (GUI.Button(new Rect(row.x, row.y, 24f, row.height),
                    favorites.Contains(entry.Value) ? "?" : "?", EditorStyles.miniButton)) ToggleFavorite(entry.Value);
                row.xMin += 28f;
                if (entry.Value == highlightedValue && Event.current.type == EventType.Repaint)
                    EditorGUI.DrawRect(row, new Color(0.25f, 0.43f, 0.64f, 0.55f));
                else if (row.Contains(Event.current.mousePosition) && Event.current.type == EventType.Repaint)
                    EditorGUI.DrawRect(row, new Color(0.5f, 0.5f, 0.5f, 0.18f));
                string rowName = (entry.Value == selectedValue ? "? " : "   ") + entry.Name;
                if (GUI.Button(row, new GUIContent(rowName, entry.SearchText), EditorStyles.label))
                {
                    highlightedValue = entry.Value;
                    UpdateSequence();
                    if (Event.current.clickCount >= 2) { GUI.EndScrollView(); EditorGUILayout.EndVertical(); Commit(); GUIUtility.ExitGUI(); }
                }
            }
            GUI.EndScrollView();
            if (matches.Count == 0) EditorGUI.HelpBox(viewport, "No animations found.", MessageType.Info);
            EditorGUILayout.EndVertical();
        }

        private void DrawPreview()
        {
            EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            EditorGUILayout.LabelField("Preview", EditorStyles.boldLabel);
            var source = (GameObject)EditorGUILayout.ObjectField("Model", previewSource, typeof(GameObject), true);
            if (source != previewSource)
            {
                previewSource = source;
                var npc = source != null ? source.GetComponentInParent<NpcLifetimeScope>() : null;
                if (npc != null) previewGender = npc.Gender;
                Rebuild();
            }
            var nextGender = (CharacterGender)EditorGUILayout.EnumPopup("Animation variant", previewGender);
            if (nextGender != previewGender) { previewGender = nextGender; UpdateSequence(); }
            var sequence = catalog.Get((DialogueAnimation)highlightedValue, previewGender);
            if (!catalog.HasEntries)
                EditorGUILayout.HelpBox("No compatible idle animation controller was found.", MessageType.Info);
            else if (!sequence.IsValid)
                EditorGUILayout.HelpBox("No animation is available for this character gender.", MessageType.Info);
            else if (!preview.IsReady)
                EditorGUILayout.HelpBox(preview.Error ?? "Choose a humanoid model to preview.", MessageType.Info);
            else
            {
                Rect rect = GUILayoutUtility.GetRect(100f, 10000f, 100f, 10000f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
                preview.Draw(rect);
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button(preview.IsPlaying ? "Pause" : "Play")) preview.SetPlaying(!preview.IsPlaying);
                if (GUILayout.Button("Restart")) preview.ResetTime();
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.LabelField("Drag to rotate · Scroll to zoom. Materials are simplified; props and walls are not shown.", EditorStyles.wordWrappedMiniLabel);
            }
            EditorGUILayout.EndVertical();
        }

        private void UpdateSequence() => preview?.SetSequence(catalog.Get((DialogueAnimation)highlightedValue, previewGender));

        private void Commit()
        {
            ApplySelection(targets, propertyPath, highlightedValue);
            owner?.Repaint();
            Close();
        }

        internal static bool MatchesSearch(string searchable, string[] terms) =>
            terms.All(term => searchable.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0);

        internal static bool MatchesFilters(CharacterGender? onlyGender, bool isContinuous, bool favorite,
            GenderFilter gender, MotionFilter motion, bool favoritesOnly) =>
            (!favoritesOnly || favorite) &&
            (gender == GenderFilter.All || onlyGender == null ||
             onlyGender == (gender == GenderFilter.Male ? CharacterGender.Male : CharacterGender.Female)) &&
            (motion == MotionFilter.All || isContinuous == (motion == MotionFilter.Continuous));

        internal static void ApplySelection(UnityEngine.Object[] targets, string path, int value)
        {
            if (!Enum.IsDefined(typeof(DialogueAnimation), value)) return;
            var validTargets = targets.Where(target => target != null).ToArray();
            if (validTargets.Length == 0) return;
            using var serialized = new SerializedObject(validTargets);
            serialized.Update();
            SerializedProperty property = serialized.FindProperty(path);
            if (property == null || property.propertyType != SerializedPropertyType.Enum) return;
            property.intValue = value;
            serialized.ApplyModifiedProperties();
        }
    }
}
