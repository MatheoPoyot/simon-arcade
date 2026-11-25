using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

/// <summary>
/// Thème néon vectoriel de l'interface, appliqué au lancement :
/// - Police Fredoka (titres et chiffres en SemiBold, textes en Medium) chargée depuis Resources
/// - Panneaux à coins coupés : fond sombre translucide + liseré néon (sprites générés, 9-slice)
/// - Bandeau supérieur avec ligne lumineuse
/// La lueur des textes vient du bloom de NeonPostFX (textes clairs au-dessus du seuil).
/// Polices et sprites sont chargés depuis Resources s'ils ont été enregistrés par
/// « Simon Arcade > Appliquer le style néon à la scène », sinon générés au lancement.
/// </summary>
public static class NeonTheme
{
    public static readonly Color Cyan = new Color(0f, 0.9f, 1f);
    public static readonly Color Magenta = new Color(1f, 0.12f, 0.63f);
    public static readonly Color Gold = new Color(1f, 0.85f, 0.15f);
    public static readonly Color PanelFill = new Color(0.01f, 0.015f, 0.04f, 0.94f);

    // Textes courants (Fredoka Medium) ; tous les autres utilisent Fredoka SemiBold
    private static readonly HashSet<string> BodyTextNames = new HashSet<string>
    {
        "ModeDescription", "NavHint", "ControlsHelp", "Subtitle", "ReplayPrompt"
    };

    private static TMP_FontAsset displayFont;
    private static TMP_FontAsset bodyFont;
    private static Sprite panelFillSprite;
    private static Sprite panelFrameSprite;
    private static Sprite barSprite;

    public static TMP_FontAsset DisplayFont => displayFont != null ? displayFont : (displayFont = LoadFont(DisplayFontFile));
    public static TMP_FontAsset BodyFont => bodyFont != null ? bodyFont : (bodyFont = LoadFont(BodyFontFile));

    public const string DisplayFontFile = "Fredoka-SemiBold";
    public const string BodyFontFile = "Fredoka-Medium";
    public const string PanelFillName = "NeonPanelFill";
    public const string PanelFrameName = "NeonPanelFrame";
    public const string BarName = "NeonBar";

    /// <summary>
    /// Oublie les polices et sprites en mémoire pour recharger ceux enregistrés dans le projet
    /// </summary>
    public static void ClearCache()
    {
        displayFont = null;
        bodyFont = null;
        panelFillSprite = null;
        panelFrameSprite = null;
        barSprite = null;
    }

    private static TMP_FontAsset LoadFont(string fileName)
    {
        TMP_FontAsset saved = Resources.Load<TMP_FontAsset>($"SimonArcade/Fonts/{fileName} SDF");
        if (saved != null) return saved;

        TMP_FontAsset asset = CreateFontAsset(fileName);
        if (asset != null) asset.name = fileName + " SDF (runtime)";
        return asset;
    }

    public static TMP_FontAsset CreateFontAsset(string fileName)
    {
        Font font = Resources.Load<Font>("SimonArcade/Fonts/" + fileName);
        if (font == null)
        {
            Debug.LogWarning($"NeonTheme: police {fileName} introuvable dans Resources/SimonArcade/Fonts.");
            return null;
        }

        TMP_FontAsset asset = TMP_FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
        if (asset == null) return null;

        // Secours pour les caractères absents (symboles, accents rares)
        if (TMP_Settings.defaultFontAsset != null)
            asset.fallbackFontAssetTable = new List<TMP_FontAsset> { TMP_Settings.defaultFontAsset };

        return asset;
    }

    /// <summary>
    /// Applique le thème à tout un canvas (textes + panneaux)
    /// </summary>
    public static void ApplyToHierarchy(Transform root)
    {
        if (root == null) return;

        foreach (TMP_Text text in root.GetComponentsInChildren<TMP_Text>(true))
            StyleText(text, !BodyTextNames.Contains(text.gameObject.name));

        foreach (Image image in root.GetComponentsInChildren<Image>(true))
            StylePanel(image);
    }

    /// <summary>
    /// Police néon + taille automatique bornée pour absorber la différence de largeur des polices
    /// </summary>
    public static void StyleText(TMP_Text text, bool display)
    {
        if (text == null) return;
        TMP_FontAsset font = display ? DisplayFont : BodyFont;
        if (font == null) return;

        float size = text.fontSize;
        text.font = font;
        text.fontSharedMaterial = font.material;
        text.fontStyle &= ~FontStyles.Bold;
        text.enableAutoSizing = true;
        text.fontSizeMax = size;
        text.fontSizeMin = Mathf.Max(10f, size * 0.55f);
        if (display) text.characterSpacing = Mathf.Max(text.characterSpacing, 3f);
    }

    /// <summary>
    /// Interface déjà mise au style et enregistrée dans la scène : remplace seulement les anciennes polices du thème
    /// </summary>
    public static void RefreshFonts(Transform root)
    {
        foreach (TMP_Text text in root.GetComponentsInChildren<TMP_Text>(true))
        {
            if (text.font == null) continue;
            TMP_FontAsset font = text.font.name.StartsWith("Audiowide") ? DisplayFont
                : text.font.name.StartsWith("Rajdhani") ? BodyFont : null;
            if (font == null) continue;
            text.font = font;
            text.fontSharedMaterial = font.material;
        }
    }

    private static void StylePanel(Image image)
    {
        switch (image.gameObject.name)
        {
            case "ModeCard":
            case "GameOverCard":
                SetSliced(image, PanelFillSprite);
                image.color = PanelFill;
                // L'Outline d'origine dessine des copies colorées sous le fond translucide (voile turquoise) :
                // le liseré néon (Border) le remplace
                foreach (Shadow effect in image.GetComponents<Shadow>())
                    effect.enabled = false;
                break;

            case "Border":
                // Rectangle plein désactivé dans la scène d'origine : il devient le liseré néon de la carte
                SetSliced(image, PanelFrameSprite);
                image.gameObject.SetActive(true);
                image.enabled = true;
                break;

            case "ModeBadge":
                SetSliced(image, PanelFrameSprite);
                break;

            case "TopBar":
                SetSliced(image, BarSprite);
                image.color = new Color(0.35f, 0.6f, 1f, 0.9f);
                break;
        }
    }

    /// <summary>Carte à coins coupés : fond sombre et liseré néon</summary>
    public static void StyleCard(Image image, Color frameColor)
    {
        SetSliced(image, PanelFillSprite);
        image.color = PanelFill;

        Image frame = new GameObject("NeonFrame", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        frame.transform.SetParent(image.transform, false);
        frame.transform.SetAsFirstSibling();
        frame.rectTransform.anchorMin = Vector2.zero;
        frame.rectTransform.anchorMax = Vector2.one;
        frame.rectTransform.offsetMin = frame.rectTransform.offsetMax = Vector2.zero;
        StyleFrame(frame, frameColor);
    }

    /// <summary>Liseré néon seul</summary>
    public static void StyleFrame(Image image, Color color)
    {
        SetSliced(image, PanelFrameSprite);
        image.color = color;
        image.raycastTarget = false;
    }

    private static void SetSliced(Image image, Sprite sprite)
    {
        image.sprite = sprite;
        image.type = Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = 1f;
        image.fillCenter = true;
    }

    #region Sprites générés

    private const int PanelSize = 64;
    private const int Chamfer = 14;
    private const int SliceBorder = 22;

    private static Sprite PanelFillSprite => panelFillSprite != null ? panelFillSprite : (panelFillSprite = LoadSprite(PanelFillName) ?? BuildPanelSprite(false));
    private static Sprite PanelFrameSprite => panelFrameSprite != null ? panelFrameSprite : (panelFrameSprite = LoadSprite(PanelFrameName) ?? BuildPanelSprite(true));
    private static Sprite BarSprite => barSprite != null ? barSprite : (barSprite = LoadSprite(BarName) ?? BuildBarSprite());

    private static Sprite LoadSprite(string spriteName)
    {
        Sprite saved = Resources.Load<Sprite>("SimonArcade/UI/" + spriteName);
        return saved != null ? saved : null;
    }

    /// <summary>
    /// Rectangle à coins coupés (haut-gauche et bas-droite) : plein, ou liseré avec lueur intérieure
    /// </summary>
    public static Sprite BuildPanelSprite(bool frameOnly)
    {
        var tex = new Texture2D(PanelSize, PanelSize, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            name = frameOnly ? "NeonPanelFrame" : "NeonPanelFill"
        };

        var pixels = new Color[PanelSize * PanelSize];
        for (int y = 0; y < PanelSize; y++)
        {
            for (int x = 0; x < PanelSize; x++)
            {
                float d = DistanceToChamferedEdge(x + 0.5f, y + 0.5f);
                float alpha;
                if (d < 0f)
                {
                    alpha = 0f;
                }
                else if (frameOnly)
                {
                    // Liseré net de 2 px + lueur qui s'estompe vers l'intérieur
                    float line = d < 2f ? 1f : 0f;
                    float glow = Mathf.Clamp01(1f - (d - 2f) / 9f) * 0.28f;
                    alpha = Mathf.Max(line, glow);
                    alpha *= Mathf.Clamp01(d + 0.5f);
                }
                else
                {
                    alpha = Mathf.Clamp01(d + 0.5f);
                }
                pixels[y * PanelSize + x] = new Color(1f, 1f, 1f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, PanelSize, PanelSize), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(SliceBorder, SliceBorder, SliceBorder, SliceBorder));
    }

    /// <summary>
    /// Distance (px) au bord le plus proche du rectangle à coins coupés ; négative à l'extérieur
    /// </summary>
    private static float DistanceToChamferedEdge(float x, float y)
    {
        float s = PanelSize;
        float d = Mathf.Min(Mathf.Min(x, s - x), Mathf.Min(y, s - y));

        // Coin haut-gauche coupé : droite x + (s - y) = Chamfer
        float cutTopLeft = (x + (s - y) - Chamfer) / 1.41421f;
        // Coin bas-droite coupé : droite (s - x) + y = Chamfer
        float cutBottomRight = ((s - x) + y - Chamfer) / 1.41421f;

        return Mathf.Min(d, Mathf.Min(cutTopLeft, cutBottomRight));
    }

    /// <summary>
    /// Bandeau : fond sombre dégradé et ligne lumineuse en bas
    /// </summary>
    public static Sprite BuildBarSprite()
    {
        const int w = 8, h = 64;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            name = "NeonBar"
        };

        var pixels = new Color[w * h];
        for (int y = 0; y < h; y++)
        {
            Color c;
            if (y < 2) c = new Color(1f, 1f, 1f, 1f);                             // ligne lumineuse
            else if (y < 8) c = new Color(1f, 1f, 1f, 0.25f * (1f - (y - 2) / 6f)); // halo
            else c = new Color(0.02f, 0.03f, 0.07f, Mathf.Lerp(0.15f, 0.75f, (y - 8f) / (h - 8f)));
            for (int x = 0; x < w; x++) pixels[y * w + x] = c;
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(0, 12, 0, 12));
    }

    #endregion
}
