using UnityEngine;

/// <summary>
/// Fond néon vectoriel (remplace RetroGridBackground) :
/// - Quad plein écran derrière la roue, rendu par le shader SimonArcade/NeonBackground
/// - Noir profond, lueur bleu nuit centrale, grille de points discrète
/// - Pulse() à chaque note : la grille s'illumine et une onde circulaire part du centre
/// - Poussière lumineuse qui dérive lentement (en jeu uniquement)
/// Actif aussi hors mode Play : le quad et le matériau sont recréés à l'activation, sans être enregistrés.
/// </summary>
[ExecuteAlways]
public class NeonBackground : MonoBehaviour
{
    public static NeonBackground Instance { get; private set; }

    [Header("Ambiance")]
    [SerializeField] private float rippleSpeed = 9f;
    [SerializeField] private float pulseDecay = 2.5f;
    [SerializeField] private float dustPerSecond = 7f;

    private static readonly int PulseId = Shader.PropertyToID("_Pulse");
    private static readonly int PulseColorId = Shader.PropertyToID("_PulseColor");
    private static readonly int RippleRadiusId = Shader.PropertyToID("_RippleRadius");
    private static readonly int RippleAlphaId = Shader.PropertyToID("_RippleAlpha");

    private Material material;
    private Mesh quadMesh;
    private float pulse;
    private float rippleRadius;
    private float rippleAlpha;

    private void Awake()
    {
        if (Application.isPlaying)
        {
            if (Instance == null) Instance = this;
            else if (Instance != this) { Destroy(gameObject); return; }
        }

        // L'ancien fond procédural est remplacé
        RetroGridBackground oldGrid = FindFirstObjectByType<RetroGridBackground>(FindObjectsInactive.Include);
        if (oldGrid != null) oldGrid.gameObject.SetActive(false);

        if (Application.isPlaying) BuildDust();
    }

    private void OnEnable()
    {
        if (material == null) BuildQuad();
    }

    private void OnDisable()
    {
        // Hors mode Play : libère le quad et le matériau, ils seront recréés à la prochaine activation
        if (Application.isPlaying) return;
        if (material != null) DestroyImmediate(material);
        if (quadMesh != null) DestroyImmediate(quadMesh);
    }

    private void BuildQuad()
    {
        Camera cam = Camera.main;
        float halfHeight = cam != null && cam.orthographic ? cam.orthographicSize : 5f;
        float halfWidth = halfHeight * (16f / 9f);
        // Marge pour les secousses de caméra et la distorsion
        halfHeight *= 1.35f;
        halfWidth *= 1.35f;

        Vector3 camPos = cam != null ? cam.transform.position : Vector3.zero;
        transform.position = new Vector3(camPos.x, camPos.y, 5f);

        quadMesh = new Mesh { name = "NeonBackgroundQuad", hideFlags = HideFlags.HideAndDontSave };
        quadMesh.vertices = new[]
        {
            new Vector3(-halfWidth, -halfHeight, 0f),
            new Vector3(halfWidth, -halfHeight, 0f),
            new Vector3(-halfWidth, halfHeight, 0f),
            new Vector3(halfWidth, halfHeight, 0f)
        };
        quadMesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
        quadMesh.RecalculateBounds();

        if (!TryGetComponent(out MeshFilter filter)) filter = gameObject.AddComponent<MeshFilter>();
        filter.sharedMesh = quadMesh;
        if (!TryGetComponent(out MeshRenderer mr)) mr = gameObject.AddComponent<MeshRenderer>();

        Shader shader = Resources.Load<Shader>("SimonArcade/NeonBackground");
        if (shader == null) shader = Shader.Find("SimonArcade/NeonBackground");
        material = new Material(shader) { name = "NeonBackground (runtime)", hideFlags = HideFlags.HideAndDontSave };
        mr.sharedMaterial = material;
        mr.sortingOrder = -100;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    private void BuildDust()
    {
        ParticleSystem dust = NeonParticles.CreateSystem("NeonDust", transform, 1.1f, -50, 120);

        ParticleSystem.MainModule main = dust.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(7f, 12f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.04f, 0.18f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.11f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.2f, 0.7f, 1f, 0.35f), new Color(1f, 0.25f, 0.8f, 0.3f));

        ParticleSystem.EmissionModule emission = dust.emission;
        emission.rateOverTime = dustPerSecond;

        ParticleSystem.ShapeModule shape = dust.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(18f, 10f, 0.1f);

        // Apparition et disparition en douceur
        ParticleSystem.ColorOverLifetimeModule col = dust.colorOverLifetime;
        col.enabled = true;
        Gradient fade = new Gradient();
        fade.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
        col.color = fade;

        dust.Simulate(10f, true, true);
        dust.Play();
    }

    /// <summary>
    /// Fait réagir le fond à une note jouée
    /// </summary>
    public void Pulse(Color color)
    {
        if (material == null) return;
        material.SetColor(PulseColorId, color);
        pulse = 1f;
        rippleRadius = 1f;
        rippleAlpha = 1f;
    }

    private void Update()
    {
        if (material == null) return;

        float dt = Time.unscaledDeltaTime;
        pulse = Mathf.MoveTowards(pulse, 0f, pulseDecay * dt);
        rippleRadius += rippleSpeed * dt;
        rippleAlpha = Mathf.MoveTowards(rippleAlpha, 0f, 1.1f * dt);

        material.SetFloat(PulseId, pulse);
        material.SetFloat(RippleRadiusId, rippleRadius);
        material.SetFloat(RippleAlphaId, rippleAlpha);
    }

    private void OnDestroy()
    {
        if (material != null) Destroy(material);
        if (quadMesh != null) Destroy(quadMesh);
    }
}
