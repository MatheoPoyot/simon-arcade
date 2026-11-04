using UnityEngine;

/// <summary>
/// Arc néon procédural (quadrant de la roue, anneau, chrono, onde de choc) :
/// - Génère un maillage en anneau partiel autour de "center", avec une marge pour le halo
/// - Rendu par le shader SimonArcade/NeonArc (additif HDR, alimente le bloom)
/// - Couleur, allumage, intensité et remplissage pilotés par MaterialPropertyBlock
/// - Actif aussi hors mode Play : seuls les paramètres sont enregistrés dans la scène,
///   le maillage et le matériau sont recréés à l'activation
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class NeonArcMesh : MonoBehaviour
{
    [Header("Géométrie")]
    public float innerRadius = 1f;
    public float outerRadius = 2.4f;
    [Tooltip("Angle de départ en degrés (0 = droite, 90 = haut)")]
    public float startAngle = 0f;
    [Tooltip("Ouverture en degrés (négatif = sens horaire)")]
    public float sweepAngle = 90f;
    [Tooltip("Marge de halo de chaque côté de la bande (unités)")]
    public float haloPadding = 0.35f;
    public Vector2 center = Vector2.zero;
    public int segments = 48;

    [Header("Apparence")]
    [SerializeField] private Color color = Color.cyan;
    [SerializeField] private float lit;
    [SerializeField] private float intensity = 1f;
    [SerializeField] private float fill = 1f;
    [SerializeField] private float alpha = 1f;
    [SerializeField] private float fillAlpha = 0.12f;
    [SerializeField] private float rimWidth = 0.12f;

    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int LitId = Shader.PropertyToID("_Lit");
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private static readonly int FillId = Shader.PropertyToID("_Fill");
    private static readonly int BandId = Shader.PropertyToID("_Band");
    private static readonly int FillAlphaId = Shader.PropertyToID("_FillAlpha");
    private static readonly int RimWidthId = Shader.PropertyToID("_RimWidth");
    private static readonly int AlphaId = Shader.PropertyToID("_Alpha");

    private static Material sharedMaterial;

    private MeshRenderer meshRenderer;
    private MaterialPropertyBlock block;
    private Mesh mesh;

    public static Material SharedMaterial
    {
        get
        {
            if (sharedMaterial == null)
            {
                Shader shader = Resources.Load<Shader>("SimonArcade/NeonArc");
                if (shader == null) shader = Shader.Find("SimonArcade/NeonArc");
                sharedMaterial = new Material(shader) { name = "NeonArc (runtime)", hideFlags = HideFlags.HideAndDontSave };
            }
            return sharedMaterial;
        }
    }

    /// <summary>
    /// Crée un arc néon enfant de "parent" et le configure en une seule ligne
    /// </summary>
    public static NeonArcMesh Create(string name, Transform parent, float inner, float outer, float start, float sweep, int sortingOrder, Vector2 center = default, float halo = 0.35f)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        NeonArcMesh arc = go.AddComponent<NeonArcMesh>();
        arc.innerRadius = inner;
        arc.outerRadius = outer;
        arc.startAngle = start;
        arc.sweepAngle = sweep;
        arc.center = center;
        arc.haloPadding = halo;
        arc.segments = Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(sweep) / 2.5f), 8, 160);
        arc.Rebuild();
        arc.SetSortingOrder(sortingOrder);
        return arc;
    }

    private void OnEnable()
    {
        if (mesh == null) Rebuild();
    }

    private void OnDisable()
    {
        // Hors mode Play : libère le maillage, il sera recréé à la prochaine activation
        if (!Application.isPlaying && mesh != null) DestroyImmediate(mesh);
    }

    private void EnsureInit()
    {
        if (meshRenderer != null && block != null) return;
        meshRenderer = GetComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = SharedMaterial;
        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        block = new MaterialPropertyBlock();
    }

    public void SetSortingOrder(int order)
    {
        EnsureInit();
        meshRenderer.sortingOrder = order;
    }

    /// <summary>
    /// Reconstruit le maillage à partir des paramètres de géométrie
    /// </summary>
    public void Rebuild()
    {
        EnsureInit();

        if (mesh == null)
        {
            mesh = new Mesh { name = "NeonArc", hideFlags = HideFlags.HideAndDontSave };
            mesh.MarkDynamic();
            GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        float rMin = Mathf.Max(0f, innerRadius - haloPadding);
        float rMax = outerRadius + haloPadding;
        int count = Mathf.Max(2, segments);

        var vertices = new Vector3[(count + 1) * 2];
        var uvs = new Vector2[vertices.Length];
        var triangles = new int[count * 6];

        for (int s = 0; s <= count; s++)
        {
            float t = (float)s / count;
            float angle = (startAngle + sweepAngle * t) * Mathf.Deg2Rad;
            Vector2 dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));

            vertices[s * 2] = center + dir * rMin;
            vertices[s * 2 + 1] = center + dir * rMax;
            uvs[s * 2] = new Vector2(t, 0f);
            uvs[s * 2 + 1] = new Vector2(t, 1f);

            if (s < count)
            {
                int v = s * 2;
                int tri = s * 6;
                triangles[tri] = v;
                triangles[tri + 1] = v + 1;
                triangles[tri + 2] = v + 2;
                triangles[tri + 3] = v + 1;
                triangles[tri + 4] = v + 3;
                triangles[tri + 5] = v + 2;
            }
        }

        mesh.Clear();
        mesh.vertices = vertices;
        mesh.uv = uvs;
        mesh.triangles = triangles;
        mesh.RecalculateBounds();

        // Position de la bande dans l'épaisseur totale (halo compris)
        float total = Mathf.Max(rMax - rMin, 1e-4f);
        block.SetVector(BandId, new Vector4((innerRadius - rMin) / total, (outerRadius - rMin) / total, 0f, 0f));
        Apply();
    }

    public void SetColor(Color newColor) { color = newColor; Apply(); }
    public void SetLit(float newLit) { lit = Mathf.Clamp01(newLit); Apply(); }
    public void SetIntensity(float newIntensity) { intensity = Mathf.Max(0f, newIntensity); Apply(); }
    public void SetFill(float newFill) { fill = Mathf.Clamp01(newFill); Apply(); }
    public void SetAlpha(float newAlpha) { alpha = Mathf.Clamp01(newAlpha); Apply(); }

    /// <summary>Opacité du remplissage au repos et largeur relative du liseré</summary>
    public void SetStyle(float newFillAlpha, float newRimWidth)
    {
        fillAlpha = newFillAlpha;
        rimWidth = newRimWidth;
        Apply();
    }

    public void SetVisual(Color newColor, float newLit, float newIntensity)
    {
        color = newColor;
        lit = Mathf.Clamp01(newLit);
        intensity = Mathf.Max(0f, newIntensity);
        Apply();
    }

    private void Apply()
    {
        EnsureInit();
        block.SetColor(ColorId, color);
        block.SetFloat(LitId, lit);
        block.SetFloat(IntensityId, intensity);
        block.SetFloat(FillId, fill);
        block.SetFloat(AlphaId, alpha);
        block.SetFloat(FillAlphaId, fillAlpha);
        block.SetFloat(RimWidthId, rimWidth);
        meshRenderer.SetPropertyBlock(block);
    }

    private void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
    }
}
