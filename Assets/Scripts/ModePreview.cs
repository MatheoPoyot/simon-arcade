using System.Collections;
using TMPro;
using UnityEngine;

/// <summary>
/// Mini-roue néon de la carte du menu : montre en boucle comment se joue le mode sélectionné.
/// - Mêmes proportions et mêmes mouvements que la vraie roue (rotation, permutation sur le cercle)
/// - Enfant de la carte : elle la suit quand elle glisse et disparaît avec le menu
/// - Rendue au-dessus du canvas par son ordre de tri, sans aucun son
/// </summary>
public class ModePreview : MonoBehaviour
{
    [Header("Dimensions (unités de la vraie roue)")]
    [SerializeField] private float slotRadius = 1.72f;
    [SerializeField] private float arcInnerRadius = 1.08f;
    [SerializeField] private float arcOuterRadius = 2.38f;
    [SerializeField] private float arcGapDegrees = 7f;
    [SerializeField] private float outerRingRadius = 2.62f;
    [SerializeField] private float hubRadius = 0.78f;
    [SerializeField] private float timerRingRadius = 0.93f;

    [Header("Rendu")]
    [Tooltip("Diamètre de la mini-roue, en pixels de la carte")]
    [SerializeField] private float diameter = 240f;
    [Tooltip("Au-dessus du canvas de l'interface (ordre 50)")]
    [SerializeField] private int sortingOrder = 60;
    [SerializeField] private float idleIntensity = 0.75f;
    [SerializeField] private float litIntensity = 2.2f;

    private static readonly Color Player1Color = NeonTheme.Cyan;
    private static readonly Color Player2Color = NeonTheme.Magenta;
    private static readonly int[] Melody = { 0, 2, 1, 3 };

    private Transform spinner;
    private readonly Transform[] slots = new Transform[4];
    private readonly NeonArcMesh[] arcs = new NeonArcMesh[4];
    private NeonArcMesh hubRing;
    private NeonArcMesh timerRing;
    private TMP_Text hubLabel;
    private Color[] colors;
    private Quaternion[] slotRotations;
    private Vector3[] slotPositions;

    private GameMode mode;
    private bool hasMode;
    private Coroutine loop;

    private void Awake()
    {
        Build();
    }

    private void OnEnable()
    {
        if (hasMode) Restart();
    }

    #region Construction

    /// <summary>
    /// Construit la mini-roue, ou retrouve celle enregistrée dans la scène
    /// </summary>
    public void Build()
    {
        Transform scaled = transform.Find("PreviewWheel");
        if (scaled == null)
        {
            scaled = new GameObject("PreviewWheel").transform;
            scaled.SetParent(transform, false);
        }
        scaled.localScale = Vector3.one * (diameter * 0.5f / outerRingRadius);

        spinner = FindOrCreate(scaled, "Spinner");
        Transform hub = FindOrCreate(scaled, "Hub");

        float halfSweep = 45f - arcGapDegrees * 0.5f;
        slotPositions = new Vector3[slots.Length];
        slotRotations = new Quaternion[slots.Length];

        for (int i = 0; i < slots.Length; i++)
        {
            slotPositions[i] = DirectionVector(i) * slotRadius;
            slotRotations[i] = Quaternion.Euler(0f, 0f, -90f * i);

            slots[i] = FindOrCreate(spinner, $"Slot{i}");
            slots[i].localPosition = slotPositions[i];
            slots[i].localRotation = slotRotations[i];

            arcs[i] = FindArc(slots[i], "Arc");
            if (arcs[i] == null)
            {
                arcs[i] = NeonArcMesh.Create("Arc", slots[i], arcInnerRadius, arcOuterRadius,
                    90f - halfSweep, halfSweep * 2f, sortingOrder, new Vector2(0f, -slotRadius), 0.4f);
                arcs[i].SetStyle(0.12f, 0.1f);
            }
        }

        WheelController wheel = FindFirstObjectByType<WheelController>(FindObjectsInactive.Include);
        if (Application.isPlaying && (wheel == null || wheel.showSymbols))
        {
            for (int i = 0; i < slots.Length; i++)
                PadSymbols.Attach(slots[i], i, sortingOrder + 1, 0f);
        }

        if (FindArc(spinner, "OuterRing") == null)
        {
            NeonArcMesh outer = NeonArcMesh.Create("OuterRing", spinner, outerRingRadius - 0.03f, outerRingRadius + 0.03f, 90f, 360f, sortingOrder, default, 0.18f);
            outer.SetStyle(1f, 0.5f);
            outer.SetVisual(new Color(0.35f, 0.55f, 1f), 0f, 0.55f);
        }

        hubRing = FindArc(hub, "HubRing");
        if (hubRing == null)
        {
            hubRing = NeonArcMesh.Create("HubRing", hub, hubRadius - 0.035f, hubRadius + 0.035f, 90f, 360f, sortingOrder + 1, default, 0.25f);
            hubRing.SetStyle(1f, 0.5f);
            hubRing.SetVisual(NeonTheme.Cyan, 0f, 0.9f);
        }

        timerRing = FindArc(hub, "TimerRing");
        if (timerRing == null)
        {
            timerRing = NeonArcMesh.Create("TimerRing", hub, timerRingRadius - 0.05f, timerRingRadius + 0.05f, 90f, -360f, sortingOrder + 2, default, 0.15f);
            timerRing.SetStyle(1f, 0.35f);
            timerRing.SetVisual(NeonTheme.Gold, 0f, 1.1f);
            timerRing.SetAlpha(0f);
        }

        Transform label = transform.Find("HubLabel");
        if (label == null)
        {
            var labelGo = new GameObject("HubLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
            labelGo.transform.SetParent(transform, false);
            hubLabel = labelGo.GetComponent<TMP_Text>();
            hubLabel.fontSize = 26f;
            hubLabel.alignment = TextAlignmentOptions.Center;
            hubLabel.textWrappingMode = TextWrappingModes.NoWrap;
            hubLabel.rectTransform.sizeDelta = new Vector2(90f, 40f);
            hubLabel.text = "";
            NeonTheme.StyleText(hubLabel, true);
            hubLabel.fontSizeMin = 12f;
            hubLabel.characterSpacing = 0f;
        }
        else
        {
            hubLabel = label.GetComponent<TMP_Text>();
        }

        LoadColors();
        ResetWheel();
    }

    private static Transform FindOrCreate(Transform parent, string childName)
    {
        Transform child = parent.Find(childName);
        if (child != null) return child;

        child = new GameObject(childName).transform;
        child.SetParent(parent, false);
        return child;
    }

    private static NeonArcMesh FindArc(Transform parent, string arcName)
    {
        Transform child = parent.Find(arcName);
        return child != null ? child.GetComponent<NeonArcMesh>() : null;
    }

    private static Vector3 DirectionVector(int index) => index switch
    {
        0 => Vector3.up,
        1 => Vector3.right,
        2 => Vector3.down,
        _ => Vector3.left
    };

    private void LoadColors()
    {
        WheelController wheel = FindFirstObjectByType<WheelController>(FindObjectsInactive.Include);
        colors = new Color[4];
        for (int i = 0; i < colors.Length; i++)
            colors[i] = wheel != null ? wheel.GetSlotColor(i) : Color.white;
    }

    #endregion

    /// <summary>
    /// Affiche le mode et relance son animation depuis le début
    /// </summary>
    public void ShowMode(GameMode newMode)
    {
        mode = newMode;
        hasMode = true;
        if (isActiveAndEnabled) Restart();
    }

    private void Restart()
    {
        if (loop != null) StopCoroutine(loop);
        LoadColors();
        ResetWheel();
        loop = StartCoroutine(LoopRoutine());
    }

    private IEnumerator LoopRoutine()
    {
        while (true)
        {
            yield return mode switch
            {
                GameMode.TurboBPM => TurboDemo(),
                GameMode.ContinuousRotate => RotateDemo(),
                GameMode.ContinuousSwap => SwapDemo(),
                GameMode.ClassicDuo => DuoDemo(),
                GameMode.PureClassic => ClassicDemo(),
                _ => EvolutionDemo()
            };
            yield return new WaitForSeconds(0.5f);
            ResetWheel();
        }
    }

    #region Démonstrations

    private IEnumerator ClassicDemo()
    {
        for (int length = 2; length <= Melody.Length; length++)
        {
            SetHub(length.ToString(), NeonTheme.Cyan);
            yield return Sequence(length, 0.32f, 0.14f);
            yield return new WaitForSeconds(0.45f);
        }
    }

    private IEnumerator TurboDemo()
    {
        SetHub("x2", NeonTheme.Gold);
        yield return Sequence(Melody.Length, 0.13f, 0.05f);
        yield return Sequence(Melody.Length, 0.13f, 0.05f);

        // Le chrono réduit fond à vue d'œil
        timerRing.SetAlpha(1f);
        const float duration = 1.1f;
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            timerRing.SetFill(1f - t / duration);
            yield return null;
        }
        timerRing.SetAlpha(0f);
    }

    private IEnumerator RotateDemo()
    {
        SetHub("90°", NeonTheme.Magenta);
        yield return Sequence(3, 0.24f, 0.1f);
        yield return Rotate(90f, 0.45f);
        yield return new WaitForSeconds(0.45f);

        SetHub("180°", NeonTheme.Magenta);
        yield return Sequence(3, 0.24f, 0.1f);
        yield return Rotate(180f, 0.55f);
    }

    private IEnumerator SwapDemo()
    {
        SetHub("SWAP", new Color(1f, 0.15f, 0.4f));
        yield return Sequence(3, 0.24f, 0.1f);
        yield return Swap(0, 1, 0.5f);
        yield return new WaitForSeconds(0.45f);
        yield return Sequence(3, 0.24f, 0.1f);
        yield return Swap(2, 3, 0.5f);
    }

    private IEnumerator EvolutionDemo()
    {
        SetHub("1-4", NeonTheme.Cyan);
        yield return Sequence(2, 0.26f, 0.1f);
        yield return new WaitForSeconds(0.35f);

        SetHub("5-8", NeonTheme.Magenta);
        yield return Sequence(2, 0.22f, 0.1f);
        yield return Rotate(90f, 0.4f);
        yield return new WaitForSeconds(0.35f);

        SetHub("9-12", new Color(1f, 0.15f, 0.4f));
        yield return Sequence(3, 0.2f, 0.08f);
        yield return Swap(1, 2, 0.4f);
        yield return new WaitForSeconds(0.35f);

        SetHub("13+", NeonTheme.Gold);
        yield return Sequence(3, 0.16f, 0.06f);
        yield return Rotate(180f, 0.35f);
        yield return Swap(0, 3, 0.35f);
    }

    private IEnumerator DuoDemo()
    {
        for (int length = 2; length <= 3; length++)
        {
            SetHub("J1", Player1Color);
            yield return Sequence(length, 0.26f, 0.12f);
            yield return new WaitForSeconds(0.3f);

            SetHub("J2", Player2Color);
            yield return Sequence(length, 0.26f, 0.12f);
            yield return new WaitForSeconds(0.3f);
        }
    }

    #endregion

    #region Mouvements

    private IEnumerator Sequence(int length, float highlight, float gap)
    {
        for (int i = 0; i < length; i++)
        {
            yield return Highlight(Melody[i % Melody.Length], highlight);
            yield return new WaitForSeconds(gap);
        }
    }

    private IEnumerator Highlight(int index, float duration)
    {
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            float lit = 1f - Mathf.Pow(t / duration, 2f);
            arcs[index].SetVisual(colors[index], lit, Mathf.Lerp(idleIntensity, litIntensity, lit));
            yield return null;
        }
        SetIdle(index);
    }

    private IEnumerator Rotate(float angle, float duration)
    {
        Quaternion start = spinner.localRotation;
        Quaternion end = start * Quaternion.Euler(0f, 0f, angle);
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            spinner.localRotation = Quaternion.SlerpUnclamped(start, end, Mathf.SmoothStep(0f, 1f, t / duration));
            yield return null;
        }
        spinner.localRotation = end;
    }

    /// <summary>
    /// Même trajectoire que WheelController.SwapTwoSlots : un arc passe par l'extérieur, l'autre par l'intérieur
    /// </summary>
    private IEnumerator Swap(int a, int b, float duration)
    {
        Transform ta = slots[a];
        Transform tb = slots[b];
        Vector3 posA = ta.localPosition;
        Vector3 posB = tb.localPosition;
        Quaternion rotA = ta.localRotation;
        Quaternion rotB = tb.localRotation;

        float angA = Mathf.Atan2(posA.y, posA.x) * Mathf.Rad2Deg;
        float angB = Mathf.Atan2(posB.y, posB.x) * Mathf.Rad2Deg;
        float delta = Mathf.DeltaAngle(angA, angB);
        float radius = posA.magnitude;

        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / duration);
            float bulge = Mathf.Sin(k * Mathf.PI);
            PlaceOnCircle(ta, angA + delta * k, radius * (1f + 0.3f * bulge));
            PlaceOnCircle(tb, angB - delta * k, radius * (1f - 0.22f * bulge));
            yield return null;
        }

        ta.localPosition = posB;
        tb.localPosition = posA;
        ta.localRotation = rotB;
        tb.localRotation = rotA;
    }

    private static void PlaceOnCircle(Transform t, float angleDeg, float radius)
    {
        float rad = angleDeg * Mathf.Deg2Rad;
        t.localPosition = new Vector3(Mathf.Cos(rad), Mathf.Sin(rad), 0f) * radius;
        t.localRotation = Quaternion.Euler(0f, 0f, angleDeg - 90f);
    }

    private void SetHub(string text, Color color)
    {
        hubLabel.text = text;
        hubLabel.color = color;
        hubRing.SetColor(color);
    }

    private void SetIdle(int index)
    {
        arcs[index].SetVisual(colors[index], 0f, idleIntensity);
    }

    private void ResetWheel()
    {
        spinner.localRotation = Quaternion.identity;
        for (int i = 0; i < slots.Length; i++)
        {
            slots[i].localPosition = slotPositions[i];
            slots[i].localRotation = slotRotations[i];
            SetIdle(i);
        }

        timerRing.SetAlpha(0f);
        timerRing.SetFill(1f);
    }

    #endregion
}
