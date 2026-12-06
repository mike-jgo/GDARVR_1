using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// Ruled's dark palette, resolved for the workshop's existing #1acccc accent.
// Editor-only: the resulting sprites, font and UI properties are saved with the bench.
public static partial class PCBenchSetup
{
    const string UIFolder = "Assets/UI/PCBuilder";
    static readonly Color UISurface = UIHex("19201f");
    static readonly Color UIControl = UIHex("0f1414");
    static readonly Color UIInk = UIHex("e2eae9");
    static readonly Color UIMuted = UIHex("9ca7a7");
    static readonly Color UIRule = UIHex("394242");
    static readonly Color UILine = UIHex("606c6b");
    static readonly Color UIAccent = UIHex("1acccc");
    static readonly Color UIWash = UIHex("003939");

    static Color UIHex(string hex)
    {
        ColorUtility.TryParseHtmlString("#" + hex, out var color);
        return color;
    }

    [MenuItem("VR PC Builder/Refresh UI Style")]
    public static void RefreshUIStyle()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogError("Stop Play Mode before refreshing the UI.");
            return;
        }
        var root = GameObject.Find(RootName);
        if (root == null) return;
        Undo.RegisterFullObjectHierarchyUndo(root, "Refresh UI style");
        foreach (var info in root.GetComponentsInChildren<InfoPanel>(true))
        {
            if (info.content.transform.Find("Panel/Heading") != null) continue;
            var visible = (RectTransform)info.content.transform.Find("Panel");
            Vector3 center = visible.TransformPoint(visible.rect.center);
            float scale = visible.rect.width * visible.lossyScale.x / (460 * info.transform.lossyScale.x);
            Undo.DestroyObjectImmediate(info.content);
            BuildInfoContents(info, scale);
            info.content.transform.position = center;
            GrabBar(info.transform, info.content.transform, (RectTransform)info.content.transform.Find("Panel"), null, true);
        }
        ApplyUIStyle(root.transform);
        foreach (var component in root.GetComponentsInChildren<Component>(true))
            if (component != null) PrefabUtility.RecordPrefabInstancePropertyModifications(component);
        EditorSceneManager.MarkSceneDirty(root.scene);
        AssetDatabase.SaveAssetIfDirty(UIFont());
        Debug.Log("PC_UI_STYLE_OK: updated workshop panels; scene ready to save.");
    }

    static void ApplyUIStyle(Transform root)
    {
        var font = UIFont();
        var shape = UIRoundedSprite();
        foreach (var canvas in root.GetComponentsInChildren<Canvas>(true))
        {
            // The simulated monitor and invisible hardware hit targets keep their own styling.
            if (canvas.name == "Boot Screen" || canvas.GetComponentInParent<PCPart>() != null) continue;
            foreach (var text in canvas.GetComponentsInChildren<TMP_Text>(true))
            {
                text.font = font;
                text.fontSharedMaterial = font.material;
                text.color = UIInk;
                text.fontStyle = FontStyles.Normal;
                text.characterSpacing = 0;
                text.wordSpacing = 0;
                text.lineSpacing = 8;
                text.textWrappingMode = TextWrappingModes.Normal;
            }
            foreach (var image in canvas.GetComponentsInChildren<Image>(true))
            {
                // Preserve masks and the slider/scrollbar geometry.
                var mask = image.GetComponent<Mask>();
                if (mask != null)
                {
                    image.color = Color.white;
                    mask.showMaskGraphic = false;
                    continue;
                }
                if (image.GetComponentInParent<Slider>() != null
                    || image.GetComponentInParent<Scrollbar>() != null) continue;
                image.sprite = shape;
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = image.GetComponent<Button>() != null ? 10f / 6f : 1f;
                image.color = image.GetComponent<Button>() != null ? Color.white : UISurface;
            }
            foreach (var button in canvas.GetComponentsInChildren<Button>(true)) StyleUIButton(button);
            var background = canvas.transform.Find("Background");
            if (background != null) UIOutline(background.GetComponent<Image>(), UIRule);
        }
        foreach (var menu in root.GetComponentsInChildren<StartMenu>(true))
        {
            StyleUIButton(menu.storyButton, true);
            UIHeading(menu.content.transform.Find("Title"), "PC builder", 28);
            menu.message.color = UIMuted;
            menu.message.alignment = TextAlignmentOptions.TopLeft;
            UIHeading(menu.content.transform.Find("Challenge Label"), "Challenge", 18);
        }
        foreach (var settings in root.GetComponentsInChildren<SettingsPanel>(true))
        {
            UIHeading(settings.content.transform.Find("Title"), "Settings", 28);
            foreach (var button in new[] { settings.hintsButton, settings.turnButton, settings.angleButton, settings.comfortButton, settings.graphicsButton })
                button.GetComponentInChildren<TMP_Text>().alignment = TextAlignmentOptions.Left;
            foreach (var slider in settings.content.GetComponentsInChildren<Slider>(true))
            {
                slider.transform.Find("Background").GetComponent<Image>().color = UILine;
                slider.fillRect.GetComponent<Image>().color = UIAccent;
                slider.targetGraphic.color = UIInk;
            }
        }
        foreach (var guide in root.GetComponentsInChildren<GuidePanel>(true))
        {
            foreach (var tab in new[] { guide.guideTab, guide.catalogueTab })
            {
                var colors = tab.colors;
                colors.disabledColor = UIWash; // The current tab is intentionally not pressable.
                tab.colors = colors;
            }
            guide.guidePage.transform.Find("Bubble").GetComponent<Image>().color = UIControl;
            foreach (var button in new[] { guide.settingsButton, guide.menuButton, guide.closeButton })
                button.GetComponentInChildren<TMP_Text>().fontSize = 18;
        }
        foreach (var inventory in root.GetComponentsInChildren<InventoryPanel>(true))
        {
            UIHeading(inventory.transform.Find("Title"), "Checklist", 22);
            inventory.timer.color = UIAccent;
            inventory.footer.color = UIMuted;
            foreach (var row in inventory.rows)
            {
                var colors = row.colors;
                colors.normalColor = Color.clear;
                row.colors = colors;
                row.GetComponent<Image>().color = Color.clear;
                var outline = row.GetComponent<Outline>();
                if (outline != null) Object.DestroyImmediate(outline);
            }
        }
        foreach (var info in root.GetComponentsInChildren<InfoPanel>(true))
        {
            var surface = info.content.transform.Find("Panel");
            UIOutline(surface.GetComponent<Image>(), UIRule);
            foreach (var name in new[] { "Specifications", "Uses", "Connections" })
                surface.Find(name).GetComponent<TMP_Text>().color = UIMuted;
        }
    }

    static void BuildInfoContents(InfoPanel info, float scale)
    {
        var canvas = WorldCanvas(info.transform, "Canvas", new Vector2(460, 580), scale);
        info.content = canvas.gameObject;
        var surface = Panel(canvas.transform, "Panel", UISurface).transform;
        info.title = Text(surface, "Heading", "Part information", 28, TextAlignmentOptions.TopLeft, 0);
        AnchorTop(info.title.transform, 24, 64, 24);
        AnchorTop(Text(surface, "Specifications", "Specifications", 18, TextAlignmentOptions.TopLeft, 0).transform, 104, 28, 24);
        info.specs = Text(surface, "Specs", "", 18, TextAlignmentOptions.TopLeft, 0);
        AnchorTop(info.specs.transform, 136, 120, 24);
        info.specs.rectTransform.offsetMax = new Vector2(-160, info.specs.rectTransform.offsetMax.y);
        info.specs.enableAutoSizing = true;
        info.specs.fontSizeMin = 15;
        info.specs.fontSizeMax = 18;
        var preview = new GameObject("Preview", typeof(RectTransform), typeof(RawImage));
        preview.transform.SetParent(surface, false);
        AnchorTopCentre(preview.transform, 150, 104);
        ((RectTransform)preview.transform).sizeDelta = new Vector2(112, 112);
        ((RectTransform)preview.transform).pivot = new Vector2(0.5f, 1);
        info.image = preview.GetComponent<RawImage>();
        info.image.raycastTarget = false;
        AnchorTop(Text(surface, "Uses", "Uses", 18, TextAlignmentOptions.TopLeft, 0).transform, 272, 28, 24);
        info.functions = UIInfoScroll(surface, "Uses body", 304, 84);
        AnchorTop(Text(surface, "Connections", "Connections", 18, TextAlignmentOptions.TopLeft, 0).transform, 412, 28, 24);
        info.connections = UIInfoScroll(surface, "Connections body", 444, 64);
        info.backButton = UIButton(surface, "Close", new Vector2(112, 44), Vector2.zero, "Close", 18, TextAlignmentOptions.Center);
        AnchorBottom(info.backButton.transform, 150, 36);
        AddCanvasInteraction(canvas.gameObject);
    }

    static TMP_Text UIInfoScroll(Transform parent, string name, float top, float height)
    {
        var go = DefaultControls.CreateScrollView(new DefaultControls.Resources
        {
            background = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd"),
            standard = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd"),
            knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd")
        });
        go.name = name;
        go.transform.SetParent(parent, false);
        AnchorTop(go.transform, top, height, 24);
        go.GetComponent<Image>().enabled = false;
        var scroll = go.GetComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.horizontalScrollbar.gameObject.SetActive(false);
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHideAndExpandViewport;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 20;
        Object.DestroyImmediate(scroll.content.gameObject);
        var text = Text(scroll.viewport, "Text", "", 18, TextAlignmentOptions.TopLeft, 0);
        var rect = text.rectTransform;
        rect.anchorMin = new Vector2(0, 1);
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 1);
        rect.sizeDelta = Vector2.zero;
        rect.anchoredPosition = Vector2.zero;
        text.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.content = rect;
        return text;
    }

    static void UIHeading(Transform transform, string label, float size)
    {
        if (transform == null) return;
        var text = transform.GetComponent<TMP_Text>();
        text.text = label;
        text.fontSize = size;
        text.fontStyle = FontStyles.Bold;
        text.alignment = TextAlignmentOptions.TopLeft;
        var rect = text.rectTransform;
        rect.offsetMin = new Vector2(24, rect.offsetMin.y);
        rect.offsetMax = new Vector2(-24, rect.offsetMax.y);
    }

    static void StyleUIButton(Button button, bool primary = false)
    {
        if (button == null) return;
        var border = button.GetComponent<Image>();
        var outline = button.GetComponent<Outline>();
        if (outline != null) Object.DestroyImmediate(outline);
        border.color = primary ? UIAccent : UILine;
        border.canvasRenderer.SetColor(Color.white);
        var surface = button.transform.Find("Surface");
        if (surface == null)
        {
            surface = Panel(button.transform, "Surface", Color.white).transform;
            Stretch((RectTransform)surface, 1);
            surface.SetAsFirstSibling();
        }
        var image = surface.GetComponent<Image>();
        image.sprite = border.sprite;
        image.type = Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = border.pixelsPerUnitMultiplier = 10f / 6f;
        image.color = Color.white;
        image.raycastTarget = false;
        button.targetGraphic = image;
        var colors = button.colors;
        colors.normalColor = primary ? UIAccent : UIControl;
        colors.highlightedColor = primary ? UIHex("3bdcdc") : UIHex("262d2d");
        colors.pressedColor = primary ? UIHex("3bdcdc") : UIWash;
        colors.selectedColor = colors.highlightedColor;
        colors.disabledColor = UIRule;
        colors.colorMultiplier = 1;
        colors.fadeDuration = 0.15f;
        button.colors = colors;
        foreach (var text in button.GetComponentsInChildren<TMP_Text>(true))
            text.color = primary ? UIHex("061414") : UIInk;
    }

    static void UIOutline(Image image, Color color)
    {
        if (image == null) return;
        var outline = image.GetComponent<Outline>();
        if (outline == null) outline = image.gameObject.AddComponent<Outline>();
        outline.effectColor = color;
        outline.effectDistance = new Vector2(1, -1);
        outline.useGraphicAlpha = false;
    }

    static TMP_FontAsset UIFont()
    {
        string path = UIFolder + "/Schibsted Grotesk SDF.asset";
        var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
        if (existing != null) return existing;
        var source = AssetDatabase.LoadAssetAtPath<Font>(UIFolder + "/SchibstedGrotesk-Regular.ttf");
        var font = TMP_FontAsset.CreateFontAsset(source);
        font.name = "Schibsted Grotesk SDF";
        string characters = "°×–…";
        for (int i = 32; i < 127; i++) characters += (char)i;
        font.TryAddCharacters(characters);
        font.atlasPopulationMode = AtlasPopulationMode.Static;
        AssetDatabase.CreateAsset(font, path);
        AssetDatabase.AddObjectToAsset(font.material, font);
        foreach (var texture in font.atlasTextures) AssetDatabase.AddObjectToAsset(texture, font);
        EditorUtility.SetDirty(font);
        return font;
    }

    static Sprite UIRoundedSprite()
    {
        string path = UIFolder + "/Rounded.png";
        var existing = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (existing != null && existing.border.x == 10) return existing;
        const int size = 32, radius = 10;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var delta = new Vector2(Mathf.Max(Mathf.Abs(x + 0.5f - size / 2f) - (size / 2f - radius), 0),
                    Mathf.Max(Mathf.Abs(y + 0.5f - size / 2f) - (size / 2f - radius), 0));
                texture.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(radius + 0.5f - delta.magnitude)));
            }
        File.WriteAllBytes(path, texture.EncodeToPNG());
        Object.DestroyImmediate(texture);
        AssetDatabase.ImportAsset(path);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spriteBorder = new Vector4(radius, radius, radius, radius);
        importer.mipmapEnabled = false;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }
}
