using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Châssis Cyber-Arcade de la Roue de Simon :
/// - Style néon : anneau extérieur, moyeu central et chrono circulaire en arcs lumineux
/// - Moyeu central rétro-éclairé (Core) avec voyant de statut dynamique
/// - Jauge circulaire de temps intégrée, toujours droite même quand la roue tourne
/// - Feedback réactif aux phases de jeu (Observe, Joue, Rotation, Swap)
/// </summary>
public class WheelChassis : MonoBehaviour
{
    public static WheelChassis Instance { get; private set; }

    [Header("Composants du Moyeu Central")]
    public TMP_Text statusLabel;
    public Image timerFillRing;
    public Image centerGlowImage;
    public SpriteRenderer chassisRingSprite;

    [Header("Couleurs")]
    [SerializeField] private Color observeColor = new Color(0.1f, 0.8f, 1f, 1f);   // Cyan
    [SerializeField] private Color playColor = new Color(0.15f, 1f, 0.5f, 1f);     // Vert néon
    [SerializeField] private Color twistColor = new Color(1f, 0.3f, 0.9f, 1f);    // Magenta
    [SerializeField] private Color urgentColor = new Color(1f, 0.15f, 0.25f, 1f); // Rouge alerte

    [Header("Style Néon Vectoriel")]
    [SerializeField] private bool useNeonStyle = true;
    [SerializeField] private float outerRingRadius = 2.62f;
    [SerializeField] private float timerRingRadius = 0.93f;
    [SerializeField] private float hubRadius = 0.78f;
    [Tooltip("Agrandissement du texte de statut au centre de la roue")]
    [SerializeField] private float statusLabelScale = 1.35f;

    private Coroutine pulseCoroutine;
    private Coroutine hubFlashCoroutine;

    // Éléments néon
    private Transform uprightRoot;
    private NeonArcMesh outerRing;
    private NeonArcMesh hubRing;
    private NeonArcMesh timerRing;
    private bool timerUrgent;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else if (Instance != this) { Destroy(gameObject); return; }

        if (useNeonStyle) BuildNeonChassis();
    }

    /// <summary>
    /// Construit les anneaux néon et masque les anciens sprites du châssis.
    /// Hors mode Play, appelé par « Simon Arcade > Appliquer le style néon à la scène » ;
    /// au lancement, les anneaux déjà enregistrés dans la scène sont réutilisés.
    /// </summary>
    public void BuildNeonChassis()
    {
        // Anciens visuels : on masque les renderers sans désactiver les objets
        // (CenterHub contient le canvas du texte de statut)
        foreach (Transform child in GetComponentsInChildren<Transform>(true))
        {
            string n = child.name;
            if (n.StartsWith("ChassisBase") || n.StartsWith("SocketBevel") || n.StartsWith("PadGloss") ||
                n.StartsWith("HubBorder") || n.StartsWith("CenterHub"))
            {
                SpriteRenderer sr = child.GetComponent<SpriteRenderer>();
                if (sr != null) sr.enabled = false;
                Image img = child.GetComponent<Image>();
                if (img != null) img.enabled = false;
            }
        }

        NeonTheme.StyleText(statusLabel, true);
        if (statusLabel != null)
        {
            statusLabel.transform.localScale = Vector3.one * statusLabelScale;
            // Une seule ligne, réduite si besoin pour tenir dans le moyeu (« GAME OVER », « SABOTAGE »)
            statusLabel.textWrappingMode = TextWrappingModes.NoWrap;
            statusLabel.characterSpacing = 1f;
            statusLabel.fontSizeMin = 8f;
            statusLabel.fontSizeMax = 34f;
            statusLabel.rectTransform.sizeDelta = new Vector2(170f, 50f);
        }

        if (chassisRingSprite != null) chassisRingSprite.enabled = false;
        if (timerFillRing != null) timerFillRing.enabled = false;
        if (centerGlowImage != null) centerGlowImage.enabled = false;

        Transform savedHub = transform.Find("NeonHub");
        if (savedHub != null)
        {
            uprightRoot = savedHub;
            outerRing = FindArc(transform, "NeonOuterRing");
            hubRing = FindArc(savedHub, "NeonHubRing");
            timerRing = FindArc(savedHub, "NeonTimerRing");
            return;
        }

        // Anneau extérieur fin (tourne avec la roue)
        outerRing = NeonArcMesh.Create("NeonOuterRing", transform, outerRingRadius - 0.025f, outerRingRadius + 0.025f, 90f, 360f, 1, default, 0.18f);
        outerRing.SetStyle(1f, 0.5f);
        outerRing.SetVisual(new Color(0.35f, 0.55f, 1f), 0f, 0.55f);

        // Moyeu + chrono : enfant de la roue mais maintenu droit (voir LateUpdate)
        uprightRoot = new GameObject("NeonHub").transform;
        uprightRoot.SetParent(transform, false);

        hubRing = NeonArcMesh.Create("NeonHubRing", uprightRoot, hubRadius - 0.03f, hubRadius + 0.03f, 90f, 360f, 10, default, 0.25f);
        hubRing.SetStyle(1f, 0.5f);
        hubRing.SetVisual(observeColor, 0f, 0.9f);

        // Chrono : se vide dans le sens horaire depuis le haut
        timerRing = NeonArcMesh.Create("NeonTimerRing", uprightRoot, timerRingRadius - 0.045f, timerRingRadius + 0.045f, 90f, -360f, 11, default, 0.15f);
        timerRing.SetStyle(1f, 0.35f);
        timerRing.SetVisual(playColor, 0f, 1.1f);
        timerRing.SetAlpha(0f);
    }

    private static NeonArcMesh FindArc(Transform parent, string arcName)
    {
        Transform child = parent.Find(arcName);
        return child != null ? child.GetComponent<NeonArcMesh>() : null;
    }

    private void LateUpdate()
    {
        // Le moyeu, le chrono et le texte restent lisibles quand la roue pivote
        if (uprightRoot != null) uprightRoot.rotation = Quaternion.identity;
        if (statusLabel != null) statusLabel.transform.rotation = Quaternion.identity;

        // Chrono urgent : clignotement
        if (timerRing != null && timerUrgent)
        {
            float blink = 0.6f + 0.4f * Mathf.Sin(Time.time * 18f);
            timerRing.SetIntensity(1.6f * blink + 0.4f);
        }
    }

    public void SetStatus(string message, Color color, bool pulse = true)
    {
        if (statusLabel != null)
        {
            statusLabel.text = message;
            statusLabel.color = color;
        }

        if (centerGlowImage != null && !useNeonStyle)
        {
            centerGlowImage.color = new Color(color.r, color.g, color.b, 0.35f);
        }

        if (hubRing != null)
        {
            hubRing.SetColor(color);
            if (pulse && gameObject.activeInHierarchy)
            {
                if (hubFlashCoroutine != null) StopCoroutine(hubFlashCoroutine);
                hubFlashCoroutine = StartCoroutine(FlashHubRing());
            }
        }

        if (pulse && gameObject.activeInHierarchy)
        {
            if (pulseCoroutine != null) StopCoroutine(pulseCoroutine);
            pulseCoroutine = StartCoroutine(PulseCenterHub());
        }
    }

    public void SetPhaseObserve()
    {
        SetStatus("OBSERVE", observeColor, false);
        SetTimerProgress(1f, false);
        SetTimerVisible(false);
    }

    public void SetPhasePlayerTurn()
    {
        SetStatus("À TOI !", playColor, true);
        SetTimerVisible(true);
    }

    public void SetPhaseTwist(string twistName)
    {
        SetStatus(twistName.ToUpper(), twistColor, true);
    }

    public void SetPhaseSuccess()
    {
        SetStatus("PARFAIT !", new Color(1f, 0.85f, 0.1f), true);
        SetTimerVisible(false);
    }

    public void SetPhaseGameOver()
    {
        SetStatus("GAME OVER", urgentColor, true);
        SetTimerProgress(0f, false);
        SetTimerVisible(false);
    }

    public void SetTimerProgress(float progress, bool isUrgent)
    {
        Color barColor = isUrgent ? urgentColor : Color.Lerp(new Color(1f, 0.85f, 0.1f), playColor, progress);

        if (timerFillRing != null && !useNeonStyle)
        {
            timerFillRing.fillAmount = Mathf.Clamp01(progress);
            timerFillRing.color = barColor;
        }

        if (timerRing != null)
        {
            timerRing.SetFill(progress);
            timerRing.SetColor(barColor);
            timerUrgent = isUrgent;
            if (!isUrgent) timerRing.SetIntensity(1.1f);
        }
    }

    private void SetTimerVisible(bool visible)
    {
        if (timerRing == null) return;
        timerRing.SetAlpha(visible ? 1f : 0f);
        if (!visible) timerUrgent = false;
    }

    private IEnumerator FlashHubRing()
    {
        for (float time = 0; time < 0.35f; time += Time.unscaledDeltaTime)
        {
            hubRing.SetLit(1f - time / 0.35f);
            yield return null;
        }
        hubRing.SetLit(0f);
    }

    private IEnumerator PulseCenterHub()
    {
        if (statusLabel == null) yield break;
        Transform t = statusLabel.transform;
        Vector3 orig = Vector3.one * (useNeonStyle ? statusLabelScale : 1f);

        for (float time = 0; time < 0.25f; time += Time.unscaledDeltaTime)
        {
            float s = Mathf.Lerp(1.35f, 1.0f, time / 0.25f);
            t.localScale = orig * s;
            yield return null;
        }
        t.localScale = orig;
    }
}
