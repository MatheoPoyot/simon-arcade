using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Version 3D, pour la borne sans carte graphique : quand la caméra est fixe (menu, partie), le décor immobile
/// est dessiné une seule fois en pleine définition, puis réaffiché comme une image. Seuls la roue, le canard,
/// les petites pièces mobiles et l'interface sont redessinés. Pendant un travelling, tout est dessiné normalement.
/// </summary>
[DefaultExecutionOrder(900)] // après les mouvements de caméra
public class StaticDecorCache : MonoBehaviour
{
    public const int StaticLayer = 9;
    private const int BackdropLayer = 10;

    // Distance de la table en partie : l'image suit les secousses de la caméra comme le ferait la table
    private const float Distance = 14.6f;
    // L'image déborde du cadre (bords étirés) : une secousse ne découvre pas de vide
    private const float Overscan = 0.1f;

    private static StaticDecorCache instance;

    private Camera cam;
    private Camera captureCamera;
    private Transform rig;
    private RenderTexture texture;
    private GameObject backdrop;
    private Mesh quad;
    private Material material;
    private int liveMask;
    private bool captured;
    private bool dirty;
    private Vector3 lastPosition;
    private Quaternion lastRotation;

    /// <summary>L'éclairage du décor a changé : l'image doit être refaite</summary>
    public static void MarkDirty()
    {
        if (instance != null) instance.dirty = true;
    }

    private void Awake()
    {
        instance = this;
    }

    private void Start()
    {
        cam = Camera.main;
        rig = cam.transform.parent;
        liveMask = cam.cullingMask & ~(1 << BackdropLayer);

        captureCamera = new GameObject("DecorCamera").AddComponent<Camera>();
        captureCamera.transform.SetParent(transform, false);
        captureCamera.CopyFrom(cam);
        captureCamera.cullingMask = 1 << StaticLayer;
        captureCamera.depth = cam.depth - 10;
        captureCamera.allowHDR = true;
        captureCamera.allowMSAA = true;
        captureCamera.enabled = false;
        UniversalAdditionalCameraData data = captureCamera.GetUniversalAdditionalCameraData();
        data.SetRenderer(1);
        data.renderPostProcessing = false; // appliqué ensuite à l'image complète
        data.renderShadows = false;
        data.antialiasing = AntialiasingMode.None;

        BuildBackdrop();
        SetCached(false);
    }

    /// <summary>Image et plan à la taille de l'écran ; refaits si elle change (fenêtre redimensionnée)</summary>
    private void FitScreen()
    {
        if (texture != null)
        {
            texture.Release();
            Destroy(texture);
        }
        texture = new RenderTexture(Screen.width, Screen.height, 24, RenderTextureFormat.RGB111110Float)
        {
            name = "DecorFixe",
            antiAliasing = 4, // une seule image à calculer : on peut la lisser au mieux
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        captureCamera.targetTexture = texture;
        captureCamera.aspect = cam.aspect;
        material.mainTexture = texture;

        float h = Distance * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * (1f + 2f * Overscan);
        float w = h * cam.aspect;
        quad.vertices = new[] { new Vector3(-w, -h), new Vector3(-w, h), new Vector3(w, h), new Vector3(w, -h) };
        quad.RecalculateBounds();
        captured = false;
    }

    private void BuildBackdrop()
    {
        quad = new Mesh
        {
            name = "DecorFixe",
            vertices = new Vector3[4],
            uv = new[]
            {
                new Vector2(-Overscan, -Overscan), new Vector2(-Overscan, 1f + Overscan),
                new Vector2(1f + Overscan, 1f + Overscan), new Vector2(1f + Overscan, -Overscan)
            },
            triangles = new[] { 0, 1, 2, 0, 2, 3 }
        };
        material = new Material(Resources.Load<Shader>("SimonArcade/StaticBackdrop"));
        FitScreen();

        backdrop = new GameObject("DecorFixe", typeof(MeshFilter), typeof(MeshRenderer)) { layer = BackdropLayer };
        backdrop.transform.SetParent(transform, false);
        backdrop.GetComponent<MeshFilter>().sharedMesh = quad;
        var meshRenderer = backdrop.GetComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = material;
        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
    }

    private void LateUpdate()
    {
        // Le rig, et non la caméra : les secousses ne comptent pas comme un mouvement
        Vector3 position = rig.position;
        Quaternion rotation = rig.rotation;
        bool moving = position != lastPosition || rotation != lastRotation;
        lastPosition = position;
        lastRotation = rotation;

        captureCamera.enabled = false;
        if (texture.width != Screen.width || texture.height != Screen.height) FitScreen();
        if (moving)
        {
            SetCached(false);
            captured = false;
            return;
        }

        if (!captured || dirty || !texture.IsCreated())
        {
            captured = true;
            dirty = false;
            captureCamera.transform.SetPositionAndRotation(position, rotation);
            captureCamera.enabled = true; // rendue cette image, avant la caméra principale
            backdrop.transform.SetPositionAndRotation(position + rotation * Vector3.forward * Distance, rotation);
        }
        SetCached(true);
    }

    private void SetCached(bool cached)
    {
        backdrop.SetActive(cached);
        cam.cullingMask = cached ? (liveMask & ~(1 << StaticLayer)) | (1 << BackdropLayer) : liveMask;
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
        if (texture != null)
        {
            texture.Release();
            Destroy(texture);
        }
        if (quad != null) Destroy(quad);
        if (material != null) Destroy(material);
    }
}
