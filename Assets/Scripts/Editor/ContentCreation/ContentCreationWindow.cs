using System;
using System.Linq;
using EmpireAtWar.Editor.Validation;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Editor.ContentCreation
{
    /// <summary>Asks for the name of new content, and for the one or two choices that have no default.</summary>
    internal sealed class ContentCreationWindow : EditorWindow
    {
        private const string NAME_CONTROL = "ContentName";
        private static readonly Vector2 SIZE = new Vector2(380f, 150f);

        [SerializeField] private ContentKind kind;
        [SerializeField] private string contentName = "";
        [SerializeField] private string error = "";
        [SerializeField] private string[] factions = Array.Empty<string>();
        [SerializeField] private string[] families = Array.Empty<string>();
        [SerializeField] private int faction;
        [SerializeField] private int family;
        [SerializeField] private int shipClass;

        public static void Open(ContentKind kind)
        {
            ContentAssets content = ContentAssets.Load();
            ContentCreationWindow window = CreateInstance<ContentCreationWindow>();
            window.titleContent = new GUIContent("New " + ObjectNames.NicifyVariableName(kind.ToString()));
            window.minSize = SIZE;
            window.maxSize = SIZE;
            window.kind = kind;
            // A missing catalog leaves its list empty; the create command names it.
            if (content.Factions != null)
            {
                window.factions = content.GetFactions().Select(row => row.Key).ToArray();
            }

            if (content.Weapons != null)
            {
                window.families = content.Weapons.Families.Select(rule => rule.Key).ToArray();
            }

            window.ShowUtility();
        }

        private void OnGUI()
        {
            bool isSubmitted = Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Return;
            GUI.SetNextControlName(NAME_CONTROL);
            contentName = EditorGUILayout.TextField("Name", contentName);
            if (contentName.Length == 0)
            {
                EditorGUI.FocusTextInControl(NAME_CONTROL);
            }

            if (kind == ContentKind.Ship || kind == ContentKind.Squadron)
            {
                faction = EditorGUILayout.Popup("Faction", faction, factions);
            }

            if (kind == ContentKind.Ship)
            {
                shipClass = EditorGUILayout.Popup("Size Class", shipClass, ContentCreationCommand.SHIP_CLASSES);
            }

            if (kind == ContentKind.Weapon)
            {
                family = EditorGUILayout.Popup("Weapon Type", family, families);
            }

            if (error.Length > 0)
            {
                EditorGUILayout.HelpBox(error, MessageType.Error);
            }

            if (GUILayout.Button("Create") || isSubmitted)
            {
                Submit();
            }
        }

        private void Submit()
        {
            try
            {
                CreatedContent created = ContentCreationCommand.Create(kind, contentName, factions.ElementAtOrDefault(faction),
                    families.ElementAtOrDefault(family), ContentCreationCommand.SHIP_CLASSES[shipClass]);
                Selection.activeObject = created.Assets[0];
                EditorGUIUtility.PingObject(created.Assets[0]);
                Close();
            }
            // Nothing was created: the message tells the user what to change.
            catch (ContentCreationException exception)
            {
                error = exception.Message;
            }
        }
    }
}
