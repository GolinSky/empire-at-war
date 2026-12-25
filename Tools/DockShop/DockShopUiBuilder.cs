using System;
using System.IO;
using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Game.Content;
using EmpireAtWar.Platform.Assets;
using EmpireAtWar.Ui.Base.Tooltip;
using EmpireAtWar.Ui.Hud.Economy;
using TMPro;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// Merchant Space Dock shop. Run with `unity command script run --file Tools/DockShop/DockShopUiBuilder.cs --entry DockShopUiBuilder.X`:
/// SetDockShips (faction assets; the pirate ships need PirateShipRosters.Apply first), Build (prefab + Addressables entry), Verify (reload, references), Preview (PNG).
/// </summary>
public static class DockShopUiBuilder
{
    private const string PREFAB = "Assets/Prefabs/Ui/Economy/DockShopUi.prefab";
    private const string HUD = "Assets/Prefabs/Ui/SkirmishGame/CoreGameUi.prefab";
    private const string CARD = "Assets/Prefabs/Ui/Factions/FactionStationUnit.prefab";
    private const string FACTIONS = "Assets/Settings/Data/Factions/";
    private const string OUTPUT = "Logs/DockShop";
    private const float MARGIN = 14f;
    private const float HEADER = 44f;
    private const float CARD_SIZE = 102f;
    private const float SPACING = 6f;
    private const float MIN_WIDTH = MARGIN * 2f + CARD_SIZE * 4f + SPACING * 3f;
    private const int WIDTH = 1920;
    private const int HEIGHT = 1080;

    private static readonly (string Faction, ShipType[] Ships)[] DOCK_SHIPS =
    {
        ("Empire", new[] { KnownShips.ALLEGIANCE, KnownShips.TITAN, KnownShips.INTERCEPTOR_FRIGATE, KnownShips.IPV1, KnownShips.MANDALORIAN_KELDABE }),
        ("Republic", new[] { KnownShips.ROTHANA, KnownShips.INTERCEPTOR_FRIGATE, KnownShips.IPV1, KnownShips.MANDALORIAN_KELDABE }),
        ("Rebellion", new[] { KnownShips.BOTHAN_ASSAULT_CRUISER, KnownShips.MC50, KnownShips.ENDURANCE, KnownShips.CD273,
            KnownShips.INTERCEPTOR_FRIGATE, KnownShips.IPV1, KnownShips.MANDALORIAN_KELDABE }),
        ("Separatist", new[] { KnownShips.LUPUS, KnownShips.DIAMOND, KnownShips.PATROL_FRIGATE, KnownShips.BULWARK,
            KnownShips.INTERCEPTOR_FRIGATE, KnownShips.IPV1, KnownShips.MANDALORIAN_KELDABE }),
        ("Underworld", new[] { KnownShips.INTERCEPTOR_FRIGATE, KnownShips.IPV1, KnownShips.MANDALORIAN_KELDABE })
    };

    public static string SetDockShips()
    {
        var units = AssetDatabase.LoadAssetAtPath<UnitCatalog>("Assets/Settings/Data/Units/UnitCatalog.asset");
        string report = "";
        foreach ((string faction, ShipType[] ships) in DOCK_SHIPS)
        {
            FactionDefinition definition = LoadFaction(faction);
            foreach (ShipType ship in ships)
                if (!definition.Ships.ContainsKey(ship)) throw new InvalidOperationException($"{faction} has no {units.GetShip(ship).Key}.");
            var data = new SerializedObject(definition);
            SerializedProperty list = data.FindProperty("merchantShips");
            list.arraySize = ships.Length;
            for (int i = 0; i < ships.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = units.GetShip(ships[i]);
            data.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(definition);
            AssetDatabase.SaveAssetIfDirty(definition);
            report += $"{faction}: {string.Join(", ", definition.DockShips)}\n";
        }
        return report;
    }

    public static string Build()
    {
        var root = new GameObject("DockShopUi", typeof(RectTransform), typeof(CanvasGroup), typeof(TooltipHoverView));
        try
        {
            root.layer = LayerMask.NameToLayer("UI");
            Stretch((RectTransform)root.transform);

            // Frame, title, divider and close button are the ones of the station's Research/Structures popup.
            var menus = new SerializedObject(AssetDatabase.LoadAssetAtPath<FactionProductionMenus>(HUD));
            var source = (RectTransform)menus.FindProperty("popup").objectReferenceValue;
            var panel = Object.Instantiate(source.gameObject, root.transform).GetComponent<RectTransform>();
            panel.name = "Panel";
            foreach (string cards in new[] { "ResearchCards", "StructureCards", "ResearchBuffs" })
                Object.DestroyImmediate(panel.Find(cards).gameObject);
            foreach (string part in new[] { "HudFrame", "InputBlocker", "Title", "HeaderDivider", "CloseButton" })
                IgnoreLayout(panel.Find(part).gameObject);
            panel.Find("Title").GetComponent<TMP_Text>().text = "Merchant Space Dock";
            var divider = (RectTransform)panel.Find("HeaderDivider");
            divider.anchorMax = Vector2.one;
            divider.sizeDelta = new Vector2(-MARGIN * 2f, divider.sizeDelta.y);
            panel.sizeDelta = new Vector2(MIN_WIDTH, HEADER + CARD_SIZE + MARGIN);
            HorizontalLayoutGroup frame = AddRow(panel.gameObject, true);
            frame.padding = new RectOffset((int)MARGIN, (int)MARGIN, (int)HEADER, (int)MARGIN);
            panel.gameObject.AddComponent<LayoutElement>().minWidth = MIN_WIDTH;
            panel.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

            RectTransform row = Child("Cards", panel);
            AddRow(row.gameObject, false).spacing = SPACING;

            RectTransform emptyRect = Child("EmptyText", panel);
            IgnoreLayout(emptyRect.gameObject);
            Stretch(emptyRect);
            emptyRect.offsetMin = new Vector2(MARGIN, MARGIN);
            emptyRect.offsetMax = new Vector2(-MARGIN, -HEADER);
            var empty = emptyRect.gameObject.AddComponent<TextMeshProUGUI>();
            var name = (TMP_Text)new SerializedObject(AssetDatabase.LoadAssetAtPath<FactionUnitView>(CARD))
                .FindProperty("unitNameText").objectReferenceValue;
            empty.font = name.font;
            empty.fontSharedMaterial = name.fontSharedMaterial;
            empty.text = "This dock has no ships for your faction.";
            empty.color = new Color32(242, 240, 230, 255);
            empty.alignment = TextAlignmentOptions.Center;
            empty.fontSize = 16f;
            empty.raycastTarget = false;

            var view = root.AddComponent<DockShopUi>();
            var fields = new SerializedObject(view);
            Set(fields, "canvasGroup", root.GetComponent<CanvasGroup>());
            Set(fields, "panel", panel);
            Set(fields, "cardsRow", row);
            Set(fields, "cardPrefab", AssetDatabase.LoadAssetAtPath<FactionUnitView>(CARD));
            Set(fields, "emptyText", empty);
            Set(fields, "closeButton", panel.Find("CloseButton").GetComponent<Button>());
            Set(fields, "tooltipHover", root.GetComponent<TooltipHoverView>());
            fields.ApplyModifiedPropertiesWithoutUndo();
            foreach (Transform part in root.GetComponentsInChildren<Transform>(true)) part.gameObject.layer = root.layer;
            panel.gameObject.SetActive(true);
            PrefabUtility.SaveAsPrefabAsset(root, PREFAB);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }

        AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
        AddressableAssetGroup group = settings.FindGroup("Ui");
        AddressableAssetEntry entry = settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(PREFAB), group);
        entry.address = nameof(DockShopUi);
        EditorUtility.SetDirty(group);
        AssetDatabase.SaveAssetIfDirty(group);
        return Verify();
    }

    public static string Verify()
    {
        AssetDatabase.ImportAsset(PREFAB, ImportAssetOptions.ForceUpdate);
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PREFAB);
        int missing = prefab.GetComponentsInChildren<Transform>(true)
            .Sum(part => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(part.gameObject));
        string report = $"missing scripts: {missing}\n";
        SerializedProperty field = new SerializedObject(prefab.GetComponent<DockShopUi>()).GetIterator();
        while (field.NextVisible(true))
            if (field.propertyType == SerializedPropertyType.ObjectReference)
                report += $"{field.propertyPath} = {(field.objectReferenceValue == null ? "NULL" : field.objectReferenceValue.name)}\n";
        foreach (Selectable control in prefab.GetComponentsInChildren<Selectable>(true))
            report += $"{control.name}: navigation {control.navigation.mode}, transition {control.transition}, " +
                $"target {(control.targetGraphic == null ? "NULL" : control.targetGraphic.name)}\n";
        AddressableAssetEntry entry = AddressableAssetSettingsDefaultObject.Settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(PREFAB));
        report += $"addressable: {entry.address} in {entry.parentGroup.Name}\n";
        foreach ((string faction, ShipType[] ships) in DOCK_SHIPS)
        {
            AssetDatabase.ImportAsset(FactionPath(faction), ImportAssetOptions.ForceUpdate);
            report += $"{faction}: {string.Join(", ", LoadFaction(faction).DockShips)} ok={LoadFaction(faction).DockShips.SequenceEqual(ships)}\n";
        }
        return report;
    }

    public static string Preview()
    {
        Directory.CreateDirectory(OUTPUT);
        Scene scene = EditorSceneManager.NewPreviewScene();
        RenderTexture previous = RenderTexture.active;
        RenderTexture target = RenderTexture.GetTemporary(WIDTH, HEIGHT, 24);
        var pixels = new Texture2D(WIDTH, HEIGHT, TextureFormat.RGB24, false);
        try
        {
            var cameraRoot = new GameObject("DockShopPreviewCamera");
            SceneManager.MoveGameObjectToScene(cameraRoot, scene);
            Camera camera = cameraRoot.AddComponent<Camera>();
            camera.scene = scene;
            camera.enabled = false;
            camera.orthographic = true;
            camera.orthographicSize = HEIGHT * 0.5f;
            camera.transform.position = new Vector3(0f, 0f, -10f);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(60, 70, 85, 255);
            camera.targetTexture = target;
            var canvasRoot = new GameObject("DockShopPreviewCanvas", typeof(RectTransform));
            SceneManager.MoveGameObjectToScene(canvasRoot, scene);
            Canvas canvas = canvasRoot.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 1f;
            canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.TexCoord2;
            canvasRoot.AddComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;

            // The shop occupies one spot; the preview stacks one panel per faction plus an empty one above each other.
            float y = 0f;
            foreach (string faction in new[] { "Rebellion", "Empire", "Separatist", "Republic", "Underworld", null })
            {
                DockShopUi view = Object.Instantiate(AssetDatabase.LoadAssetAtPath<DockShopUi>(PREFAB), canvasRoot.transform);
                view.AssignPresenter(new PreviewPresenter());
                view.Initialize();
                if (faction != null) AddShips(view, LoadFaction(faction));
                view.RefreshAvailability(PreviewPresenter.CREDITS, false);
                view.Show();
                using var fields = new SerializedObject(view);
                var panel = (RectTransform)fields.FindProperty("panel").objectReferenceValue;
                panel.anchoredPosition += new Vector2(0f, y);
                y += 180f;
                LayoutRebuilder.ForceRebuildLayoutImmediate(panel);
            }
            Canvas.ForceUpdateCanvases();
            camera.Render();
            RenderTexture.active = target;
            pixels.ReadPixels(new Rect(0f, 0f, WIDTH, HEIGHT), 0, 0);
            pixels.Apply();
            string path = Path.Combine(OUTPUT, "dock-shop.png");
            File.WriteAllBytes(path, pixels.EncodeToPNG());
            return Path.GetFullPath(path);
        }
        finally
        {
            RenderTexture.active = previous;
            EditorSceneManager.ClosePreviewScene(scene);
            RenderTexture.ReleaseTemporary(target);
            Object.DestroyImmediate(pixels);
        }
    }

    private static void AddShips(DockShopUi view, FactionDefinition definition)
    {
        using var assets = new CachedAssetService(new AddressableHandleLoader());
        var units = AssetDatabase.LoadAssetAtPath<UnitCatalog>("Assets/Settings/Data/Units/UnitCatalog.asset");
        foreach (ShipType ship in definition.DockShips)
            view.AddShip(new ShipUnitRequest(definition.Ships[ship], ship),
                assets.Load<ShipData>(units.GetShip(ship).Data.AssetGUID).ShipClass);
    }

    private static string FactionPath(string faction) => $"{FACTIONS}{faction}/{faction}Faction.asset";

    private static FactionDefinition LoadFaction(string faction) =>
        AssetDatabase.LoadAssetAtPath<FactionDefinition>(FactionPath(faction));

    private static HorizontalLayoutGroup AddRow(GameObject target, bool controlsChildren)
    {
        var row = target.AddComponent<HorizontalLayoutGroup>();
        row.childControlWidth = controlsChildren;
        row.childControlHeight = controlsChildren;
        row.childForceExpandWidth = false;
        row.childForceExpandHeight = false;
        return row;
    }

    private static void IgnoreLayout(GameObject target)
    {
        LayoutElement element = target.TryGetComponent(out LayoutElement existing) ? existing : target.AddComponent<LayoutElement>();
        element.ignoreLayout = true;
    }

    private static RectTransform Child(string name, Transform parent)
    {
        var child = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        child.SetParent(parent, false);
        return child;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static void Set(SerializedObject target, string field, Object value) =>
        target.FindProperty(field).objectReferenceValue = value;

    private sealed class PreviewPresenter : IDockShopPresenter
    {
        public const float CREDITS = 6500f;
        public bool TryPurchaseShip(UnitRequest request) => false;
        public bool IsUnlocked(UnitRequest request) => request.FactionData.AvailableLevel <= 3;
        public bool IsQueued(UnitRequest request) => request is ShipUnitRequest { Key: KnownShips.CD273 };
        public bool IsLimitReached(UnitRequest request) => false;
        public void Close() { }
    }
}
