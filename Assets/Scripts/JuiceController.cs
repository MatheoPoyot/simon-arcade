using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Gestionnaire de "Game Feel" et "Juice" :
/// - Secousses caméra (Screen Shake réactif et amorti)
/// - Hitstop (micro-pause tactile pour donner du punch aux impacts)
/// - Flash d'écran (erreur rouge, succès blanc/doré)
/// - Échelle rebondissante (Squash & Stretch sur la roue)
/// </summary>
public class JuiceController : MonoBehaviour
{
    public static JuiceController Instance { get; private set; }

    [Header("Références")]
    [SerializeField] private Camera targetCamera;
    [SerializeField] private Transform wheelTransform;

    /// <summary>Profondeur des étincelles et de l'onde de choc (au-dessus de la roue en 3D)</summary>
    public float EffectDepth { get; set; }

    private Vector3 originalCameraPosition;
    private Coroutine shakeCoroutine;
    private Canvas flashCanvas;
    private Image flashImage;

    // Effets néon
    private ParticleSystem sparks;
    private NeonArcMesh shockwaveRing;
    private Coroutine shockwaveCoroutine;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else if (Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        if (targetCamera == null)
        {
            targetCamera = Camera.main;
        }

        if (targetCamera != null)
        {
            originalCameraPosition = targetCamera.transform.localPosition;
        }

        CreateFlashOverlay();
        CreateNeonEffects();
    }

    private void CreateNeonEffects()
    {
        sparks = NeonParticles.CreateSystem("NeonSparks", transform, 3.2f, 20, 400);
        ParticleSystem.MainModule main = sparks.main;
        main.gravityModifier = 0f;

        // Ralentissement progressif des étincelles
        ParticleSystem.LimitVelocityOverLifetimeModule limit = sparks.limitVelocityOverLifetime;
        limit.enabled = true;
        limit.limit = 0.4f;
        limit.dampen = 0.12f;

        ParticleSystem.SizeOverLifetimeModule size = sparks.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

        sparks.Play();

        shockwaveRing = NeonArcMesh.Create("NeonShockwave", transform, 0.96f, 1.04f, 90f, 360f, 15, default, 0.25f);
        shockwaveRing.SetStyle(1f, 0.5f);
        shockwaveRing.SetAlpha(0f);
    }

    /// <summary>
    /// Gerbe d'étincelles néon à une position (appui sur un quadrant)
    /// </summary>
    public void SpawnBurst(Vector3 position, Color color, int count = 18, float speed = 4.5f)
    {
        if (sparks == null) return;

        var emit = new ParticleSystem.EmitParams();
        for (int i = 0; i < count; i++)
        {
            Vector2 dir = Random.insideUnitCircle.normalized;
            emit.position = new Vector3(position.x, position.y, EffectDepth) + (Vector3)(dir * 0.15f);
            emit.velocity = dir * speed * Random.Range(0.4f, 1.2f);
            emit.startLifetime = Random.Range(0.25f, 0.55f);
            emit.startSize = Random.Range(0.08f, 0.2f);
            emit.startColor = Color.Lerp(color, Color.white, Random.Range(0f, 0.35f));
            sparks.Emit(emit, 1);
        }
    }

    /// <summary>
    /// Anneau lumineux qui s'étend depuis le centre de la roue
    /// </summary>
    public void Shockwave(Color color, float duration = 0.55f, float maxScale = 5f)
    {
        if (shockwaveRing == null) return;
        if (shockwaveCoroutine != null) StopCoroutine(shockwaveCoroutine);
        shockwaveCoroutine = StartCoroutine(ShockwaveRoutine(color, duration, maxScale));
    }

    private IEnumerator ShockwaveRoutine(Color color, float duration, float maxScale)
    {
        Transform t = shockwaveRing.transform;
        Vector3 center = Vector3.zero;
        if (GameManager.Instance != null && GameManager.Instance.wheel != null)
            center = GameManager.Instance.wheel.transform.position;
        t.position = new Vector3(center.x, center.y, EffectDepth);

        shockwaveRing.SetVisual(color, 1f, 2.2f);
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.unscaledDeltaTime)
        {
            float k = elapsed / duration;
            float ease = 1f - Mathf.Pow(1f - k, 3f);
            t.localScale = Vector3.one * Mathf.Lerp(0.8f, maxScale, ease);
            shockwaveRing.SetAlpha(1f - k);
            yield return null;
        }

        shockwaveRing.SetAlpha(0f);
        shockwaveCoroutine = null;
    }

    /// <summary>Erreur : choc rouge, aberration chromatique et distorsion</summary>
    public void ImpactError()
    {
        Shockwave(new Color(1f, 0.08f, 0.2f), 0.6f, 6f);
        if (NeonPostFX.Instance != null) NeonPostFX.Instance.Kick(1f, -0.35f, 0.6f);
    }

    /// <summary>Manche réussie : onde cyan et impulsion de bloom</summary>
    public void ImpactSuccess()
    {
        Shockwave(new Color(0.1f, 1f, 0.85f));
        if (NeonPostFX.Instance != null) NeonPostFX.Instance.PulseBloom(2.2f, 0.45f);
    }

    /// <summary>Sabotage des spectateurs : onde magenta et léger glitch</summary>
    public void ImpactSabotage()
    {
        Shockwave(new Color(1f, 0.12f, 0.63f), 0.5f, 5.5f);
        if (NeonPostFX.Instance != null) NeonPostFX.Instance.Kick(0.7f, 0.2f, 0.4f);
    }

    private void CreateFlashOverlay()
    {
        // Création dynamique d'un Canvas d'overlay pour les flashs d'écran
        GameObject canvasGo = new GameObject("Juice_FlashCanvas");
        canvasGo.transform.SetParent(transform);
        flashCanvas = canvasGo.AddComponent<Canvas>();
        flashCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        flashCanvas.sortingOrder = 999;

        canvasGo.AddComponent<CanvasScaler>();
        CreatePlayerGlow(canvasGo.transform); // avant le flash : le blackout la recouvre aussi

        GameObject imageGo = new GameObject("FlashImage");
        imageGo.transform.SetParent(canvasGo.transform, false);
        flashImage = imageGo.AddComponent<Image>();
        flashImage.color = new Color(1, 1, 1, 0);
        flashImage.raycastTarget = false;

        RectTransform rt = flashImage.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.sizeDelta = Vector2.zero;
    }

    private Image playerGlow;
    private Color glowColor;
    private float glowAlpha;
    private bool glowOn;

    /// <summary>
    /// Duo : lueur néon sur les bords de l'écran, de la couleur du joueur dont c'est le tour (null : éteinte)
    /// </summary>
    public void SetPlayerGlow(Color? color)
    {
        glowOn = color.HasValue;
        if (color.HasValue) glowColor = color.Value;
    }

    private void CreatePlayerGlow(Transform canvas)
    {
        // Bande lumineuse de 96 px sur chaque bord, découpée en 9 : même épaisseur quel que soit l'écran
        const int band = 96, size = band * 2 + 2;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int d = Mathf.Min(Mathf.Min(x, y), Mathf.Min(size - 1 - x, size - 1 - y));
                float k = 1f - Mathf.Clamp01(d / (float)band);
                pixels[y * size + x] = new Color(1f, 1f, 1f, d < 5 ? 1f : k * k * 0.85f); // filet net + halo
            }
        texture.SetPixels(pixels);
        texture.Apply();

        playerGlow = new GameObject("LueurJoueur", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        playerGlow.transform.SetParent(canvas, false);
        playerGlow.sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(band, band, band, band));
        playerGlow.type = Image.Type.Sliced;
        playerGlow.fillCenter = false;
        playerGlow.raycastTarget = false;
        playerGlow.color = Color.clear;
        RectTransform rt = playerGlow.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.sizeDelta = Vector2.zero;
    }

    private void Update()
    {
        if (playerGlow == null) return;
        // Apparition / disparition douce, puis légère respiration
        glowAlpha = Mathf.MoveTowards(glowAlpha, glowOn ? 1f : 0f, Time.unscaledDeltaTime * 3f);
        float pulse = 0.8f + 0.2f * Mathf.Sin(Time.unscaledTime * 4f);
        playerGlow.color = new Color(glowColor.r, glowColor.g, glowColor.b, glowAlpha * pulse);
    }

    /// <summary>
    /// Secousse de caméra avec décroissance exponentielle
    /// </summary>
    public void ShakeCamera(float intensity = 0.35f, float duration = 0.25f)
    {
        if (targetCamera == null) return;
        if (shakeCoroutine != null) StopCoroutine(shakeCoroutine);
        shakeCoroutine = StartCoroutine(CameraShakeRoutine(intensity, duration));
    }

    private IEnumerator CameraShakeRoutine(float intensity, float duration)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            float damping = 1f - (elapsed / duration);
            float offsetX = (Random.value * 2f - 1f) * intensity * damping;
            float offsetY = (Random.value * 2f - 1f) * intensity * damping;

            targetCamera.transform.localPosition = originalCameraPosition + new Vector3(offsetX, offsetY, 0);

            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        targetCamera.transform.localPosition = originalCameraPosition;
        shakeCoroutine = null;
    }

    /// <summary>
    /// Micro-pause temporelle (Hitstop) pour accentuer l'impact physique d'une action
    /// </summary>
    public void Hitstop(float durationSeconds = 0.08f)
    {
        StartCoroutine(HitstopRoutine(durationSeconds));
    }

    private IEnumerator HitstopRoutine(float duration)
    {
        Time.timeScale = 0f;
        yield return new WaitForSecondsRealtime(duration);
        Time.timeScale = 1f;
    }

    /// <summary>
    /// Flash d'écran coloré rapide (rouge pour erreur, cyan/or pour réussite)
    /// </summary>
    public void FlashScreen(Color color, float duration = 0.2f, float maxAlpha = 0.45f)
    {
        if (flashImage == null) return;
        StartCoroutine(FlashRoutine(color, duration, maxAlpha));
    }

    private IEnumerator FlashRoutine(Color color, float duration, float maxAlpha)
    {
        float half = duration * 0.4f;
        float elapsed = 0f;

        // Montée rapide
        while (elapsed < half)
        {
            float a = Mathf.Lerp(0f, maxAlpha, elapsed / half);
            flashImage.color = new Color(color.r, color.g, color.b, a);
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        elapsed = 0f;
        float rest = duration - half;

        // Descente douce
        while (elapsed < rest)
        {
            float a = Mathf.Lerp(maxAlpha, 0f, elapsed / rest);
            flashImage.color = new Color(color.r, color.g, color.b, a);
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        flashImage.color = new Color(color.r, color.g, color.b, 0f);
    }

    /// <summary>
    /// Sabotage BLACKOUT : plonge l'écran dans un noir quasi total, avec quelques
    /// grésillements, puis le rallume (le chrono du joueur continue de tourner)
    /// </summary>
    public void Blackout(float duration = 1.6f)
    {
        if (flashImage == null) return;
        StartCoroutine(BlackoutRoutine(duration));
    }

    private IEnumerator BlackoutRoutine(float duration)
    {
        // Noir complet, puis deux hésitations au rallumage, comme la lampe du décor (DecorActor)
        flashImage.color = Color.black;
        yield return new WaitForSecondsRealtime(duration);
        for (int i = 0; i < 2; i++)
        {
            flashImage.color = new Color(0f, 0f, 0f, 0.3f);
            yield return new WaitForSecondsRealtime(0.06f);
            flashImage.color = Color.black;
            yield return new WaitForSecondsRealtime(0.09f);
        }
        flashImage.color = new Color(0f, 0f, 0f, 0f);
    }

    private Image[] splashes;
    private Coroutine splashCoroutine;

    /// <summary>
    /// Sabotage CAFÉ : taches qui cachent une partie de la roue, coulent puis s'effacent
    /// </summary>
    public void CoffeeSplash(float duration, float strength = 1f)
    {
        if (splashes == null) CreateSplashes();
        if (splashCoroutine != null) StopCoroutine(splashCoroutine);
        splashCoroutine = StartCoroutine(SplashRoutine(duration, strength));
    }

    /// <summary>Retire les taches (manche finie avant qu'elles ne s'effacent)</summary>
    public void ClearSplash()
    {
        if (splashes == null) return;
        if (splashCoroutine != null) StopCoroutine(splashCoroutine);
        foreach (Image splash in splashes) splash.enabled = false;
    }

    private void CreateSplashes()
    {
        Sprite sprite = BuildSplashSprite();
        splashes = new Image[4];
        for (int i = 0; i < splashes.Length; i++)
        {
            var image = new GameObject("CafeSplash", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(flashCanvas.transform, false);
            image.sprite = sprite;
            image.raycastTarget = false;
            image.enabled = false;
            splashes[i] = image;
        }
    }

    private static Sprite BuildSplashSprite()
    {
        const int size = 256;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Vector2 p = new Vector2(x, y) / size * 2f - Vector2.one;
                float angle = Mathf.Atan2(p.y, p.x);
                // Contour irrégulier, plus sombre au bord comme une tache qui sèche
                float edge = 0.7f + 0.1f * Mathf.Sin(angle * 5f + 0.7f) + 0.07f * Mathf.Sin(angle * 9f) + 0.05f * Mathf.Sin(angle * 14f + 2f);
                float d = p.magnitude / edge;
                // Café noir : presque noir au centre, liseré brun au bord
                Color c = Color.Lerp(new Color(0.07f, 0.035f, 0.015f), new Color(0.16f, 0.08f, 0.03f), Mathf.SmoothStep(0.8f, 1f, d));
                c.a = Mathf.Clamp01((1f - d) * 40f);
                pixels[y * size + x] = c;
            }
        }
        texture.SetPixels(pixels);
        texture.Apply();
        return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }

    private IEnumerator SplashRoutine(float duration, float strength)
    {
        // Le canvas n'a pas d'échelle de référence : tailles relatives à la hauteur de l'écran
        float h = Screen.height;
        var starts = new Vector2[splashes.Length];
        for (int i = 0; i < splashes.Length; i++)
        {
            float angle = (i * 360f / splashes.Length + Random.Range(-25f, 25f)) * Mathf.Deg2Rad;
            starts[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (h * 0.17f);
            splashes[i].rectTransform.sizeDelta = Vector2.one * (h * Random.Range(0.5f, 0.62f) * strength);
            splashes[i].rectTransform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            splashes[i].enabled = true;
        }

        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            float appear = Mathf.Clamp01(t / 0.12f);
            float fade = Mathf.Clamp01((duration - t) / 0.5f);
            for (int i = 0; i < splashes.Length; i++)
            {
                splashes[i].rectTransform.anchoredPosition = starts[i] + Vector2.down * (h * 0.03f * t);
                splashes[i].rectTransform.localScale = Vector3.one * appear;
                splashes[i].color = new Color(1f, 1f, 1f, fade);
            }
            yield return null;
        }
        ClearSplash();
    }

    /// <summary>
    /// Pulsion d'échelle sur la roue entière
    /// </summary>
    public void PunchWheelScale(Transform target, float punchScale = 1.12f, float duration = 0.18f)
    {
        if (target == null) return;
        StartCoroutine(PunchScaleRoutine(target, punchScale, duration));
    }

    private IEnumerator PunchScaleRoutine(Transform target, float punchScale, float duration)
    {
        Vector3 initialScale = Vector3.one;
        Vector3 maxScale = initialScale * punchScale;
        float half = duration * 0.4f;
        float elapsed = 0f;

        while (elapsed < half)
        {
            target.localScale = Vector3.Lerp(initialScale, maxScale, elapsed / half);
            elapsed += Time.deltaTime;
            yield return null;
        }

        elapsed = 0f;
        float rest = duration - half;
        while (elapsed < rest)
        {
            // Rebond élastique
            float t = elapsed / rest;
            target.localScale = Vector3.Lerp(maxScale, initialScale, t);
            elapsed += Time.deltaTime;
            yield return null;
        }

        target.localScale = initialScale;
    }
}
