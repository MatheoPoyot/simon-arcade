using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// Version 3D, pour la borne sans carte graphique : le décor est dessiné dans une image réduite,
/// puis agrandi sous l'interface, qui garde sa pleine définition.
/// Si le jeu tourne sous le seuil, l'image est réduite d'un cran (jamais ré-agrandie : pas de va-et-vient).
/// En dernier recours, le décor n'est redessiné qu'une image sur deux ; l'interface et les commandes gardent leur cadence.
/// </summary>
[DefaultExecutionOrder(1000)] // après la construction de la mini-roue de la carte
public class AdaptiveResolution : MonoBehaviour
{
    // Couche sans nom, réservée à l'interface : la caméra 3D ne la dessine pas, la caméra d'interface ne dessine qu'elle
    private const int HudLayer = 8;

    [Tooltip("Hauteur de l'image 3D, du plus beau au plus léger")]
    [SerializeField] private int[] heights = { 900, 756, 648, 540 };
    [SerializeField] private int startLevel = 1;
    [SerializeField] private float minFps = 50f;
    [SerializeField] private float warmup = 4f;
    [SerializeField] private float window = 2f;

    private Camera worldCamera;
    private RenderTexture texture;
    private RawImage screen;
    private int level;
    private float settleUntil;
    private float elapsed;
    private int frames;
    private bool halfRate;

    private void Start()
    {
        worldCamera = Camera.main;
        Canvas hud = ArcadeHUD.Instance.hudCanvas;

        Camera hudCamera = new GameObject("HudCamera").AddComponent<Camera>();
        hudCamera.transform.SetParent(transform, false);
        hudCamera.orthographic = true;
        hudCamera.cullingMask = 1 << HudLayer;
        hudCamera.clearFlags = CameraClearFlags.SolidColor;
        hudCamera.backgroundColor = Color.black;
        hudCamera.depth = worldCamera.depth + 1;
        hudCamera.allowHDR = false;
        UniversalAdditionalCameraData data = hudCamera.GetUniversalAdditionalCameraData();
        data.SetRenderer(1);
        data.renderShadows = false;
        data.renderPostProcessing = false;

        worldCamera.cullingMask &= ~(1 << HudLayer);
        foreach (Transform t in hud.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = HudLayer;
        hud.worldCamera = hudCamera;

        Canvas back = new GameObject("Image3D", typeof(Canvas)).GetComponent<Canvas>();
        back.gameObject.layer = HudLayer;
        back.transform.SetParent(transform, false);
        back.renderMode = RenderMode.ScreenSpaceCamera;
        back.worldCamera = hudCamera;
        back.planeDistance = 50f;
        back.sortingOrder = -1000;

        screen = new GameObject("Image", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
        screen.gameObject.layer = HudLayer;
        screen.transform.SetParent(back.transform, false);
        screen.raycastTarget = false;
        screen.rectTransform.anchorMin = Vector2.zero;
        screen.rectTransform.anchorMax = Vector2.one;
        screen.rectTransform.offsetMin = screen.rectTransform.offsetMax = Vector2.zero;

        SetLevel(startLevel);
        settleUntil = Time.realtimeSinceStartup + warmup;
    }

    // URP suit le format de la cible : sans HDR, le bloom ne verrait plus les néons
    private void SetLevel(int value)
    {
        level = Mathf.Clamp(value, 0, heights.Length - 1);
        RenderTexture old = texture;

        texture = new RenderTexture(Mathf.RoundToInt(heights[level] * 16f / 9f), heights[level], 24, RenderTextureFormat.RGB111110Float)
        {
            name = "Decor3D",
            filterMode = FilterMode.Bilinear
        };
        worldCamera.targetTexture = texture;
        screen.texture = texture;
        if (old != null) Release(old);

        Debug.Log($"AdaptiveResolution : 3D en {texture.width}x{texture.height} ({SystemInfo.graphicsDeviceName})");
    }

    private void Update()
    {
        if (halfRate) worldCamera.enabled = Time.frameCount % 2 == 0;

        // Dans l'éditeur, la cadence dépend de la fenêtre active
        if (Application.isEditor || Time.realtimeSinceStartup < settleUntil) return;

        float dt = Time.unscaledDeltaTime;
        if (dt > 0.9f) // onglet en arrière-plan (1 image/s) ou chargement
        {
            elapsed = frames = 0;
            return;
        }

        elapsed += dt;
        frames++;
        if (elapsed < window) return;

        float fps = frames / elapsed;
        elapsed = frames = 0;
        if (fps >= minFps || halfRate) return;

        if (level == heights.Length - 1)
        {
            Debug.Log($"AdaptiveResolution : {fps:0} images/s, décor une image sur deux");
            halfRate = true;
            return;
        }

        Debug.Log($"AdaptiveResolution : {fps:0} images/s, image 3D réduite");
        SetLevel(level + 1);
        settleUntil = Time.realtimeSinceStartup + 1f;
    }

    private static void Release(RenderTexture rt)
    {
        rt.Release();
        Destroy(rt);
    }

    private void OnDestroy()
    {
        if (worldCamera != null) worldCamera.targetTexture = null;
        if (texture != null) Release(texture);
    }
}
