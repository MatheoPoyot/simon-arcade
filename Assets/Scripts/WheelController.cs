using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public enum DirectionIndex { Up = 0, Right = 1, Down = 2, Left = 3 }

/// <summary>
/// Contrôleur visuel de la roue de Simon avec :
/// - Style néon vectoriel : 4 arcs lumineux HDR (NeonArcMesh) qui alimentent le bloom
/// - Rebond d'échelle élastique (Juicy Punch) à chaque illumination
/// - Rotation fluide avec interpolation et overshoot
/// - Échange de quadrants (Swap) : les arcs glissent le long du cercle
/// - Effets sonores procéduraux synchronisés
/// Le style d'origine (sprites) reste disponible en décochant useNeonStyle.
/// </summary>
public class WheelController : MonoBehaviour
{
    [Header("Slots physiques (0=Haut, 1=Droite, 2=Bas, 3=Gauche)")]
    public SpriteRenderer[] slots;

    [Header("Couleurs")]
    public Color[] normalColors;
    public Color[] litColors;

    [Header("Style Néon Vectoriel")]
    public bool useNeonStyle = true;
    public float slotRadius = 1.72f;
    public float arcInnerRadius = 1.08f;
    public float arcOuterRadius = 2.38f;
    [Tooltip("Espace entre deux quadrants, en degrés")]
    public float arcGapDegrees = 7f;
    [Tooltip("Intensité HDR des arcs au repos")]
    public float idleIntensity = 0.75f;
    [Tooltip("Intensité HDR des arcs allumés")]
    public float litIntensity = 2.2f;

    [Tooltip("Symboles pour les joueurs daltoniens")]
    public bool showSymbols = true;

    [Header("Version 3D (optionnel)")]
    [Tooltip("Boutons en volume, dans l'ordre des slots : leur émission suit l'allumage")]
    public Renderer[] padRenderers;
    public float padIdleEmission = 0.12f;
    public float padLitEmission = 2.4f;

    private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
    private MaterialPropertyBlock padBlock;

    private Vector3[] defaultSlotPositions;
    private Vector3[] defaultSlotScales;
    private Quaternion[] defaultSlotRotations;
    private NeonArcMesh[] arcs;

    public bool IsNeon => useNeonStyle && arcs != null;

    private void Awake()
    {
        ApplyStyle();
    }

    /// <summary>
    /// Prépare la roue. Appelé au lancement, ou hors mode Play par « Simon Arcade > Appliquer le style néon à la scène »
    /// </summary>
    public void ApplyStyle()
    {
        InitializeSlotsIfMissing();
        InitializeColors();
        if (useNeonStyle) SetupNeonSlots();
        CacheDefaults();
        ResetAllColors();
    }

    private void InitializeSlotsIfMissing()
    {
        if (slots == null || slots.Length < 4 || slots[0] == null)
        {
            // Récupère les SpriteRenderers des enfants dans l'ordre
            SpriteRenderer[] found = GetComponentsInChildren<SpriteRenderer>();
            if (found != null && found.Length >= 4)
            {
                slots = new SpriteRenderer[4];
                // Essai de mapping par nom
                for (int i = 0; i < found.Length; i++)
                {
                    string n = found[i].gameObject.name.ToLower();
                    if (n.Contains("up")) slots[0] = found[i];
                    else if (n.Contains("right")) slots[1] = found[i];
                    else if (n.Contains("down")) slots[2] = found[i];
                    else if (n.Contains("left")) slots[3] = found[i];
                }
                // Si non mappés par nom, prend les 4 premiers
                for (int i = 0; i < 4; i++)
                {
                    if (slots[i] == null) slots[i] = found[i];
                }
            }
        }
    }

    private void InitializeColors()
    {
        // Vérifie si les couleurs ont un alpha nul ou sont manquantes, et applique la palette néon arcade
        bool needsFix = normalColors == null || normalColors.Length < 4 || litColors == null || litColors.Length < 4;
        if (!needsFix)
        {
            for (int i = 0; i < 4; i++)
            {
                if (normalColors[i].a < 0.2f || litColors[i].a < 0.2f)
                {
                    needsFix = true;
                    break;
                }
            }
        }

        if (needsFix)
        {
            // Palette Rétro-Néon dynamique (Haut=Rouge, Droite=Bleu, Bas=Jaune, Gauche=Vert)
            normalColors = new Color[]
            {
                new Color(0.60f, 0.05f, 0.15f, 1f), // Up - Rouge sombre
                new Color(0.02f, 0.25f, 0.65f, 1f), // Right - Bleu sombre
                new Color(0.65f, 0.48f, 0.00f, 1f), // Down - Jaune/Or sombre
                new Color(0.04f, 0.50f, 0.20f, 1f)  // Left - Vert sombre
            };

            litColors = new Color[]
            {
                new Color(1.00f, 0.15f, 0.35f, 1f), // Up - Rouge vif éclatant
                new Color(0.00f, 0.85f, 1.00f, 1f), // Right - Cyan/Bleu électrique
                new Color(1.00f, 0.90f, 0.15f, 1f), // Down - Jaune éclatant
                new Color(0.15f, 1.00f, 0.50f, 1f)  // Left - Vert émeraude électrique
            };
        }
    }

    /// <summary>
    /// Remplace les pads carrés par des arcs néon. Chaque slot est placé à direction × slotRadius
    /// et tourné vers sa direction : l'arc est construit autour du centre de la roue dans son
    /// espace local, ce qui permet de le faire tourner ou glisser avec son transform.
    /// </summary>
    private void SetupNeonSlots()
    {
        if (slots == null || slots.Length < 4) return;

        arcs = new NeonArcMesh[slots.Length];
        float halfSweep = 45f - arcGapDegrees * 0.5f;

        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] == null) continue;

            // Masque l'ancien pad et ses reflets
            foreach (SpriteRenderer sr in slots[i].GetComponentsInChildren<SpriteRenderer>(true))
                sr.enabled = false;

            Transform slotTrans = slots[i].transform;
            slotTrans.localPosition = DirectionVector(i) * slotRadius;
            slotTrans.localRotation = Quaternion.Euler(0f, 0f, -90f * i);
            slotTrans.localScale = Vector3.one;

            if (showSymbols && Application.isPlaying)
                PadSymbols.Attach(slotTrans, i, slots[i].sortingOrder + 2, PadDepth(slotTrans) - 0.02f);

            // Arc déjà enregistré dans la scène : on le réutilise tel quel
            Transform existing = slotTrans.Find("NeonArc");
            if (existing != null && existing.TryGetComponent(out arcs[i])) continue;

            // Dans l'espace du slot, le centre de la roue est en (0, -slotRadius) et l'arc pointe vers le haut
            arcs[i] = NeonArcMesh.Create("NeonArc", slotTrans, arcInnerRadius, arcOuterRadius,
                90f - halfSweep, halfSweep * 2f, slots[i].sortingOrder, new Vector2(0f, -slotRadius), 0.4f);
            arcs[i].SetStyle(0.12f, 0.1f);
        }
    }

    // En 3D, l'arc du slot est relevé au-dessus du bouton
    private static float PadDepth(Transform slot)
    {
        Transform arc = slot.Find("NeonArc");
        return arc != null ? arc.localPosition.z : 0f;
    }

    private static Vector3 DirectionVector(int index) => index switch
    {
        0 => Vector3.up,
        1 => Vector3.right,
        2 => Vector3.down,
        3 => Vector3.left,
        _ => Vector3.zero
    };

    public void CacheDefaults()
    {
        if (slots == null) return;
        if (defaultSlotPositions == null || defaultSlotPositions.Length != slots.Length)
            defaultSlotPositions = new Vector3[slots.Length];
        if (defaultSlotScales == null || defaultSlotScales.Length != slots.Length)
            defaultSlotScales = new Vector3[slots.Length];
        if (defaultSlotRotations == null || defaultSlotRotations.Length != slots.Length)
            defaultSlotRotations = new Quaternion[slots.Length];

        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] != null)
            {
                // Position canonique selon le quadrant de base
                defaultSlotPositions[i] = i < 4 ? DirectionVector(i) * slotRadius : slots[i].transform.localPosition;
                defaultSlotScales[i] = slots[i].transform.localScale;
                defaultSlotRotations[i] = IsNeon ? Quaternion.Euler(0f, 0f, -90f * i) : slots[i].transform.localRotation;
            }
        }
    }

    /// <summary>
    /// Couleur et allumage d'un slot (arc néon ou sprite d'origine)
    /// </summary>
    private void ApplySlotVisual(int index, Color color, float lit)
    {
        if (padRenderers != null && index < padRenderers.Length && padRenderers[index] != null)
        {
            if (padBlock == null) padBlock = new MaterialPropertyBlock();
            padBlock.SetColor(EmissionId, color * Mathf.Lerp(padIdleEmission, padLitEmission, lit));
            padRenderers[index].SetPropertyBlock(padBlock);
        }

        if (IsNeon)
        {
            if (arcs[index] != null)
                arcs[index].SetVisual(color, lit, Mathf.Lerp(idleIntensity, litIntensity, lit));
        }
        else if (slots[index] != null)
        {
            slots[index].color = color;
        }
    }

    private void ApplySlotIdle(int index)
    {
        ApplySlotVisual(index, IsNeon ? litColors[index] : normalColors[index], 0f);
    }

    public void ResetAllColors()
    {
        if (slots == null) return;
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] != null && normalColors != null && i < normalColors.Length)
            {
                ApplySlotIdle(i);
                if (defaultSlotScales != null && i < defaultSlotScales.Length)
                    slots[i].transform.localScale = defaultSlotScales[i];
            }
        }
    }

    /// <summary>
    /// Renvoie l'indice du slot (0 à 3) qui se trouve actuellement à la position physique demandée
    /// (0=Haut, 1=Droite, 2=Bas, 3=Gauche de l'écran).
    /// Garantit que la flèche gauche actionne TOUJOURS le slot situé physiquement à gauche de l'écran,
    /// quelle que soit la rotation ou permutation actuelle de la roue !
    /// </summary>
    public int GetSlotIndexAtPhysicalDirection(int physicalDirection)
    {
        if (slots == null || slots.Length == 0) return physicalDirection;

        Vector3 center = transform.position;
        float bestDot = -999f;
        int bestSlot = 0;

        Vector2 targetDir = physicalDirection switch
        {
            (int)DirectionIndex.Up => Vector2.up,
            (int)DirectionIndex.Right => Vector2.right,
            (int)DirectionIndex.Down => Vector2.down,
            (int)DirectionIndex.Left => Vector2.left,
            _ => Vector2.zero
        };

        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] == null) continue;
            Vector2 slotOffset = (Vector2)(slots[i].transform.position - center).normalized;
            float dot = Vector2.Dot(targetDir, slotOffset);
            if (dot > bestDot)
            {
                bestDot = dot;
                bestSlot = i;
            }
        }

        return bestSlot;
    }

    /// <summary>
    /// Position monde du milieu d'un quadrant (pour les étincelles)
    /// </summary>
    public Vector3 GetSlotWorldCenter(int index)
    {
        if (slots == null || index < 0 || index >= slots.Length || slots[index] == null)
            return transform.position;
        return slots[index].transform.position;
    }

    public Color GetSlotColor(int index)
    {
        return litColors != null && index >= 0 && index < litColors.Length ? litColors[index] : Color.white;
    }

    /// <summary>
    /// Allume un quadrant avec son audio procédural et un punch d'échelle élastique
    /// </summary>
    public IEnumerator HighlightSlot(int index, float duration, bool playAudio = true)
    {
        if (slots == null || index < 0 || index >= slots.Length || slots[index] == null)
            yield break;

        // Audio rétro
        if (playAudio && ArcadeAudioSynthesizer.Instance != null)
        {
            ArcadeAudioSynthesizer.Instance.PlaySlotTone(index, duration);
        }

        GameManager.RaiseNote(index);

        // Le fond réagit à chaque note
        if (NeonBackground.Instance != null)
            NeonBackground.Instance.Pulse(litColors[index]);

        // Illumination
        ApplySlotVisual(index, litColors[index], 1f);

        Transform slotTrans = slots[index].transform;
        Vector3 baseScale = defaultSlotScales != null && index < defaultSlotScales.Length
            ? defaultSlotScales[index]
            : Vector3.one;

        Vector3 punchedScale = baseScale * (IsNeon ? 1.12f : 1.25f);

        // Animation d'expansion et retour élastique
        float half = duration * 0.45f;
        float elapsed = 0f;

        while (elapsed < half)
        {
            slotTrans.localScale = Vector3.Lerp(baseScale, punchedScale, elapsed / half);
            elapsed += Time.deltaTime;
            yield return null;
        }

        elapsed = 0f;
        float rest = duration - half;
        while (elapsed < rest)
        {
            float t = elapsed / rest;
            slotTrans.localScale = Vector3.Lerp(punchedScale, baseScale, t);
            if (IsNeon)
                ApplySlotVisual(index, litColors[index], 1f - t * t);
            elapsed += Time.deltaTime;
            yield return null;
        }

        slotTrans.localScale = baseScale;
        ApplySlotIdle(index);
    }

    /// <summary>
    /// Twist ROTATE : Fait tourner l'ensemble de la roue avec un amorti dynamique
    /// </summary>
    public IEnumerator RotateWheel(float angleOffset, float duration)
    {
        if (ArcadeAudioSynthesizer.Instance != null)
            ArcadeAudioSynthesizer.Instance.PlayTwistSound(false);

        if (JuiceController.Instance != null)
            JuiceController.Instance.ShakeCamera(0.12f, duration * 0.8f);

        Quaternion startRot = transform.rotation;
        Quaternion targetRot = startRot * Quaternion.Euler(0, 0, angleOffset);
        float elapsed = 0f;

        while (elapsed < duration)
        {
            float t = elapsed / duration;
            // Easing SmoothStep pour une rotation vivante et fluide
            float smoothT = Mathf.SmoothStep(0f, 1f, t);
            transform.rotation = Quaternion.Slerp(startRot, targetRot, smoothT);
            elapsed += Time.deltaTime;
            yield return null;
        }

        transform.rotation = targetRot;
    }

    /// <summary>
    /// Twist SWAP : Échange la place de deux quadrants.
    /// Néon : les deux arcs glissent le long du cercle, l'un par l'extérieur, l'autre par l'intérieur.
    /// </summary>
    public IEnumerator SwapTwoSlots(int indexA, int indexB, float duration)
    {
        if (slots == null || slots[indexA] == null || slots[indexB] == null)
            yield break;

        if (ArcadeAudioSynthesizer.Instance != null)
            ArcadeAudioSynthesizer.Instance.PlayTwistSound(true);

        if (JuiceController.Instance != null)
            JuiceController.Instance.ShakeCamera(0.15f, duration * 0.6f);

        Transform ta = slots[indexA].transform;
        Transform tb = slots[indexB].transform;
        Vector3 posA = ta.localPosition;
        Vector3 posB = tb.localPosition;
        Quaternion rotA = ta.localRotation;
        Quaternion rotB = tb.localRotation;

        if (IsNeon)
        {
            float angA = Mathf.Atan2(posA.y, posA.x) * Mathf.Rad2Deg;
            float angB = Mathf.Atan2(posB.y, posB.x) * Mathf.Rad2Deg;
            float delta = Mathf.DeltaAngle(angA, angB);
            float radius = posA.magnitude;

            float elapsed = 0f;
            while (elapsed < duration)
            {
                float t = Mathf.SmoothStep(0f, 1f, elapsed / duration);
                float bulge = Mathf.Sin(t * Mathf.PI);

                PlaceOnCircle(ta, angA + delta * t, radius * (1f + 0.3f * bulge));
                PlaceOnCircle(tb, angB - delta * t, radius * (1f - 0.22f * bulge));

                elapsed += Time.deltaTime;
                yield return null;
            }
        }
        else
        {
            Vector3 perpendicular = Vector3.Cross(posB - posA, Vector3.forward).normalized * 0.9f;

            float elapsed = 0f;
            while (elapsed < duration)
            {
                float t = elapsed / duration;
                float arc = Mathf.Sin(t * Mathf.PI);

                // Arc courbé opposé pour éviter le croisement plat
                ta.localPosition = Vector3.Lerp(posA, posB, t) + perpendicular * arc;
                tb.localPosition = Vector3.Lerp(posB, posA, t) - perpendicular * arc;

                elapsed += Time.deltaTime;
                yield return null;
            }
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

    /// <summary>
    /// Réinitialise l'orientation et les positions d'origine de tous les slots de la roue
    /// </summary>
    public void ResetWheelToDefaults()
    {
        StopAllCoroutines();
        transform.rotation = Quaternion.identity;

        if (defaultSlotPositions == null || defaultSlotPositions.Length != (slots != null ? slots.Length : 0))
        {
            CacheDefaults();
        }

        if (slots != null && defaultSlotPositions != null)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] != null)
                {
                    if (i < defaultSlotPositions.Length)
                        slots[i].transform.localPosition = defaultSlotPositions[i];
                    if (defaultSlotRotations != null && i < defaultSlotRotations.Length)
                        slots[i].transform.localRotation = defaultSlotRotations[i];
                    if (defaultSlotScales != null && i < defaultSlotScales.Length)
                        slots[i].transform.localScale = defaultSlotScales[i];
                    if (normalColors != null && i < normalColors.Length)
                        ApplySlotIdle(i);
                }
            }
        }
    }

    /// <summary>
    /// Affiche ou masque la roue néon et le texte du moyeu, sans toucher à son état
    /// </summary>
    public void SetVisible(bool visible)
    {
        foreach (NeonArcMesh arc in GetComponentsInChildren<NeonArcMesh>(true))
            arc.GetComponent<MeshRenderer>().enabled = visible;

        foreach (Canvas canvas in GetComponentsInChildren<Canvas>(true))
            canvas.enabled = visible;
    }

    /// <summary>
    /// Fait clignoter tous les quartiers (ex: célébration de manche ou game over)
    /// </summary>
    public IEnumerator FlashAllSlotsRoutine(Color flashColor, int flashCount, float interval)
    {
        for (int c = 0; c < flashCount; c++)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] != null) ApplySlotVisual(i, flashColor, 1f);
            }
            yield return new WaitForSeconds(interval);

            ResetAllColors();
            yield return new WaitForSeconds(interval);
        }
    }
}
