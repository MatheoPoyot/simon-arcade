using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Met l'interface Anatidae (saisie du pseudo, classement, retour au menu) au style néon du jeu.
/// Appliqué au lancement : le prefab Anatidae n'est pas modifié.
/// </summary>
public static class NeonAnatidaeStyle
{
    private static readonly Color Green = new Color(0.2f, 1f, 0.45f);
    private static readonly Color Dim = new Color(0.75f, 0.85f, 1f);

    public static void Apply(Transform root)
    {
        StyleNameInput(root.Find("Highscore Input/Panel"));
        StyleHighscores(root.Find("Highscore/HighscoreScreen/Panel"));
        StyleText(root.Find("QuitText"), NeonTheme.Cyan);
    }

    private static void StyleNameInput(Transform panel)
    {
        if (panel == null) return;

        // Les animations d'Anatidae règlent la position, la couleur et l'alpha de ces objets : on ne change que le reste
        ((RectTransform)panel).sizeDelta = new Vector2(760f, 720f);
        NeonTheme.StyleCard(panel.GetComponent<Image>(), NeonTheme.Cyan);
        panel.gameObject.AddComponent<CanvasGroup>();

        Place(panel.Find("Title"), 0f, 285f, 680f, 70f, 54f, NeonTheme.Gold, "NOUVEAU RECORD !");
        Place(panel.Find("Score"), 0f, 185f, 680f, 120f, 100f, NeonTheme.Cyan);
        Place(panel.Find("Nametag"), 0f, 95f, 680f, 45f, 34f, Dim, "ENTRE TON PSEUDO");
        Place(panel.Find("Name"), 0f, 20f, 500f, 100f, 96f, NeonTheme.Magenta);

        var viewport = (RectTransform)panel.Find("Viewport");
        viewport.anchoredPosition = new Vector2(-340f, -55f);
        viewport.sizeDelta = new Vector2(680f, 200f);
        viewport.GetComponent<Image>().color = new Color(0.02f, 0.06f, 0.1f, 0.35f);

        foreach (TMP_Text letter in viewport.GetComponentsInChildren<TMP_Text>(true))
        {
            bool end = letter.text == "END";
            bool erase = letter.text == "←";
            if (end) letter.text = "OK";
            if (erase) letter.text = "EFF.";
            letter.fontSize = end ? 76f : erase ? 48f : 110f;
            letter.color = end ? Green : erase ? NeonTheme.Magenta : Color.white;
            letter.textWrappingMode = TextWrappingModes.NoWrap;
            letter.alignment = TextAlignmentOptions.Center;
            NeonTheme.StyleText(letter, true);
            letter.characterSpacing = 0f;
        }

        // Cadre de la lettre choisie : le deuxième « Panel », enfant du premier
        var selector = (RectTransform)panel.Find("Panel");
        selector.anchoredPosition = new Vector2(0f, -155f);
        selector.sizeDelta = new Vector2(160f, 200f);
        NeonTheme.StyleFrame(selector.GetComponent<Image>(), NeonTheme.Gold);

        TMP_Text hint = new GameObject("Hint", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
        hint.transform.SetParent(panel, false);
        hint.rectTransform.sizeDelta = new Vector2(680f, 50f);
        hint.rectTransform.anchoredPosition = new Vector2(0f, -305f);
        hint.text = "JOYSTICK : CHOISIR   •   BOUTON 1 : VALIDER";
        hint.fontSize = 30f;
        hint.alignment = TextAlignmentOptions.Center;
        hint.color = Dim;
        NeonTheme.StyleText(hint, false);
    }

    private static void StyleHighscores(Transform panel)
    {
        if (panel == null) return;
        NeonTheme.StyleCard(panel.GetComponent<Image>(), NeonTheme.Gold);

        TMP_Text title = panel.Find("Title").GetComponent<TMP_Text>();
        title.text = "CLASSEMENT";
        title.rectTransform.sizeDelta = new Vector2(340f, 50f);
        title.alignment = TextAlignmentOptions.Center;
        StyleText(title.transform, NeonTheme.Gold);

        // Le masque a besoin d'une image : presque transparente
        panel.Find("Viewport").GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.02f);
        foreach (TMP_Text text in panel.Find("Viewport").GetComponentsInChildren<TMP_Text>(true))
            StyleText(text.transform, Dim);
    }

    private static void Place(Transform target, float x, float y, float width, float height, float size, Color color, string content = null)
    {
        TMP_Text text = target.GetComponent<TMP_Text>();
        text.rectTransform.anchoredPosition = new Vector2(x, y);
        text.rectTransform.sizeDelta = new Vector2(width, height);
        text.fontSize = size;
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        if (content != null) text.text = content;
        StyleText(target, color);
    }

    public static void StyleText(Transform target, Color color)
    {
        if (target == null) return;
        TMP_Text text = target.GetComponent<TMP_Text>();
        text.color = color;
        NeonTheme.StyleText(text, true);
    }
}
