using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

/// <summary>
/// Construit Assets/Scenes/Simon3D.unity à partir de SampleScene (jamais modifiée) :
/// table, objets et boutons exportés par Blender/build_simon3d.py, lumières, caméra et interface.
/// Relancer la commande reconstruit la scène : les retouches faites à la main y sont perdues.
/// La table est dans le plan XY et son dessus regarde vers -Z : les règles du jeu ne changent pas.
/// </summary>
public static class Simon3DSceneBuilder
{
    private const string SourceScene = "Assets/Scenes/SampleScene.unity";
    private const string TargetScene = "Assets/Scenes/Simon3D.unity";
    private const string ModelFolder = "Assets/Models/Simon3D";
    private const string RendererPath = "Assets/Settings/Renderer3D.asset";
    private const string QrPath = "Assets/Resources/SimonArcade/UI/qr-live.png";
    private const string ShadowPath = ModelFolder + "/OmbresTable.png";
    private const string PipelinePath = "Assets/Settings/UniversalRP.asset";

    // Les FBX de Blender arrivent en (-x, z, -y) : ramène le dessus de la table vers -Z
    private static readonly Quaternion ModelRotation = Quaternion.LookRotation(new Vector3(0f, -1f, 0f), new Vector3(0f, 0f, -1f));

#pragma warning disable 0649 // champs remplis par JsonUtility
    [Serializable]
    private class Layout
    {
        public List<Place> objects;
        public List<MaterialData> materials;
    }

    [Serializable]
    private class Place
    {
        public string name;
        public float[] position;
        public float angle;
        public float tilt;
        public string parent;
    }

    [Serializable]
    private class MaterialData
    {
        public string name;
        public float[] color;
        public float roughness;
        public float metallic;
        public float emission;
    }
#pragma warning restore 0649

    [MenuItem("Simon Arcade/Reconstruire la scène 3D")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("Simon3DSceneBuilder : quitte le mode Play avant de construire la scène.");
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        Layout layout = JsonUtility.FromJson<Layout>(File.ReadAllText(ModelFolder + "/layout.json"));
        Dictionary<string, Material> materials = BuildMaterials(layout.materials);
        int rendererIndex = EnsureRenderer();

        NeonTheme.ClearCache();
        NeonSceneBaker.SaveFonts();
        AssetDatabase.SaveAssets();
        NeonTheme.ClearCache();

        AssetDatabase.DeleteAsset(TargetScene);
        AssetDatabase.CopyAsset(SourceScene, TargetScene);
        EditorSceneManager.OpenScene(TargetScene);

        Remove<NeonBackground>();
        Remove<RetroGridBackground>();
        foreach (Light2D light in Object.FindObjectsByType<Light2D>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            Object.DestroyImmediate(light.gameObject);

        WheelController wheel = Object.FindFirstObjectByType<WheelController>();
        wheel.padRenderers = new Renderer[4];
        Transform decor = new GameObject("Decor3D").transform;
        var spawned = new Dictionary<string, Transform>();

        foreach (Place place in layout.objects)
        {
            GameObject instance = SpawnModel(place.name, materials);
            spawned[place.name] = instance.transform;

            // Pièce mobile : placée dans le repère FBX de son objet, en (-x, z, -y)
            if (!string.IsNullOrEmpty(place.parent))
            {
                instance.transform.SetParent(spawned[place.parent], false);
                instance.transform.localPosition = new Vector3(-place.position[0], place.position[2], -place.position[1]);
                instance.transform.localRotation = Quaternion.Euler(place.tilt, -place.angle, 0f);
                continue;
            }
            if (place.name.StartsWith("Bouton"))
            {
                int slot = place.name[place.name.Length - 1] - '0';
                instance.transform.SetParent(wheel.slots[slot].transform, false);
                instance.transform.localRotation = ModelRotation;
                wheel.padRenderers[slot] = instance.GetComponentInChildren<Renderer>();
                continue;
            }

            instance.transform.SetParent(decor, false);
            instance.transform.SetPositionAndRotation(ToUnity(place.position), Quaternion.Euler(0f, 0f, place.angle) * ModelRotation);
        }
        wheel.idleIntensity = 0.45f;
        wheel.padIdleEmission = 0.05f;
        wheel.padLitEmission = 2.2f;
        EditorUtility.SetDirty(wheel);

        RaiseNeon(wheel.transform);
        Light lamp = BuildLights(decor);
        BuildCamera(rendererIndex);
        RectTransform qr = LayoutMenu();
        BuildActors(decor, spawned, lamp, qr);
        ReplacePostFX();
        new GameObject("AdaptiveQuality").AddComponent<AdaptiveQuality>();
        new GameObject("StaticDecorCache").AddComponent<StaticDecorCache>();

        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        RegisterScene();
        AssetDatabase.SaveAssets();
        Debug.Log("Simon3DSceneBuilder : scène 3D construite.");
    }

    private static Vector3 ToUnity(float[] p) => new Vector3(p[0], p[1], -p[2]);
    private static Vector3 ToUnity(float x, float y, float z) => new Vector3(x, y, -z);

    private static void Remove<T>() where T : Component
    {
        foreach (T component in Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            Object.DestroyImmediate(component.gameObject);
    }

    #region Modèles et matériaux

    private static Dictionary<string, Material> BuildMaterials(List<MaterialData> list)
    {
        string folder = ModelFolder + "/Materials";
        Directory.CreateDirectory(folder);
        AssetDatabase.Refresh();

        var result = new Dictionary<string, Material>();
        foreach (MaterialData data in list)
        {
            string path = $"{folder}/{data.name}.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(m, path);
            }

            // Blender donne des couleurs linéaires
            Color color = new Color(data.color[0], data.color[1], data.color[2]).gamma;
            bool pad = data.name.StartsWith("Bouton");
            // Boutons sombres au repos : l'émission fait toute la différence quand ils s'allument
            m.SetColor("_BaseColor", pad ? color * 0.38f : color);
            m.SetFloat("_Smoothness", 1f - data.roughness);
            m.SetFloat("_Metallic", data.metallic);

            m.shader = Shader.Find("Universal Render Pipeline/Lit");
            if (pad || data.emission > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                m.SetColor("_EmissionColor", color * Mathf.Min(data.emission, 2f));
            }
            EditorUtility.SetDirty(m);
            result[data.name] = m;
        }
        return result;
    }

    private static GameObject SpawnModel(string name, Dictionary<string, Material> materials)
    {
        GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelFolder}/{name}.fbx");
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);

        foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>())
        {
            renderer.sharedMaterials = renderer.sharedMaterials.Select(m => materials[m.name]).ToArray();
            // Les ombres sont précalculées (BakeTableShadows)
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            GameObjectUtility.SetStaticEditorFlags(renderer.gameObject, 0);
            // Immobiles : dessinés une fois pour toutes (StaticDecorCache)
            bool mobile = name.StartsWith("Bouton") || name.StartsWith("Canard") || name == "SocleRoue" || name == "CacheCode" || name == "ClapBras";
            if (!mobile) renderer.gameObject.layer = StaticDecorCache.StaticLayer;
        }
        return instance;
    }

    /// <summary>
    /// Passe les éléments lumineux de la roue au-dessus du socle et des boutons
    /// </summary>
    private static void RaiseNeon(Transform wheel)
    {
        foreach (Transform t in wheel.GetComponentsInChildren<Transform>(true))
        {
            Vector3 p = t.localPosition;
            if (t.name == "NeonArc") p.z = -0.83f;
            else if (t.name == "NeonHub" || t.name == "CenterHub") p.z = -0.72f;
            else if (t.name == "NeonOuterRing") p.z = -0.62f;
            else continue;
            t.localPosition = p;
        }
    }

    #endregion

    #region Rendu, lumières et caméra

    /// <summary>
    /// Ajoute un renderer 3D en deuxième position : la version 2D garde le renderer 0
    /// </summary>
    private static int EnsureRenderer()
    {
        var data = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(RendererPath);
        if (data == null)
        {
            MethodInfo create = typeof(UniversalRenderPipelineAsset).GetMethod("CreateRendererAsset", BindingFlags.Static | BindingFlags.NonPublic);
            data = (ScriptableRendererData)create.Invoke(null, new object[] { RendererPath, RendererType.UniversalRenderer, false, "Renderer" });
        }

        var pipeline = new SerializedObject(AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath));
        SerializedProperty list = pipeline.FindProperty("m_RendererDataList");
        for (int i = 0; i < list.arraySize; i++)
            if (list.GetArrayElementAtIndex(i).objectReferenceValue == data) return i;

        list.arraySize++;
        list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = data;
        pipeline.ApplyModifiedProperties();
        return list.arraySize - 1;
    }

    private static void BuildActors(Transform decor, Dictionary<string, Transform> spawned, Light lamp, RectTransform qr)
    {
        var duck = new SerializedObject(spawned["Canard"].gameObject.AddComponent<DuckActor>());
        duck.FindProperty("head").objectReferenceValue = spawned["CanardTete"];
        duck.ApplyModifiedPropertiesWithoutUndo();

        var actor = new SerializedObject(decor.gameObject.AddComponent<DecorActor>());
        actor.FindProperty("codeCover").objectReferenceValue = spawned["CacheCode"];
        actor.FindProperty("clapArm").objectReferenceValue = spawned["ClapBras"];
        actor.FindProperty("lampLight").objectReferenceValue = lamp;
        actor.FindProperty("lampRenderer").objectReferenceValue = spawned["Lampe"].GetComponentInChildren<Renderer>();
        actor.FindProperty("headphonesRenderer").objectReferenceValue = spawned["Casque"].GetComponentInChildren<Renderer>();
        actor.ApplyModifiedPropertiesWithoutUndo();

        var attract = new SerializedObject(new GameObject("AttractMode").AddComponent<AttractMode>());
        attract.FindProperty("qrBlock").objectReferenceValue = qr;
        attract.ApplyModifiedPropertiesWithoutUndo();
    }

    private static Light BuildLights(Transform decor)
    {
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.2f, 0.21f, 0.3f);
        RenderSettings.fog = false;

        Light key = AddLight("Lumiere", LightType.Directional, ToUnity(-9f, -6f, 13f), new Color(1f, 0.9f, 0.78f), 1.15f, decor);
        key.transform.rotation = Quaternion.LookRotation(-key.transform.position, Vector3.up);
        BakeTableShadows(decor, -key.transform.forward);

        Light lamp = AddLight("LumiereLampe", LightType.Point, ToUnity(-8.9f, .3f, 3.2f), new Color(1f, 0.62f, 0.3f), 14f, decor);
        lamp.range = 9f;
        return lamp;
    }

    /// <summary>
    /// Ombres de la lumière principale, calculées une fois pour toutes dans une texture posée sur la table :
    /// le décor ne bouge presque pas, et la borne n'a pas à les recalculer à chaque image.
    /// </summary>
    private static void BakeTableShadows(Transform decor, Vector3 toLight)
    {
        const int width = 1024;
        const int samples = 16;
        const float penumbra = 0.035f;
        // Au-dessus des veines du bois, sous les objets
        const float height = 0.03f;

        var casters = new List<MeshCollider>();
        Bounds table = default;
        foreach (MeshFilter filter in decor.GetComponentsInChildren<MeshFilter>())
        {
            if (HasAncestor(filter.transform, "Table"))
            {
                table = filter.GetComponent<Renderer>().bounds;
                continue;
            }
            if (HasAncestor(filter.transform, "CacheCode")) continue;
            var collider = filter.gameObject.AddComponent<MeshCollider>();
            collider.sharedMesh = filter.sharedMesh;
            casters.Add(collider);
        }
        Physics.SyncTransforms();
        PhysicsScene physics = decor.gameObject.scene.GetPhysicsScene();

        int rows = Mathf.RoundToInt(width * table.size.y / table.size.x);
        Vector3 side = Vector3.Cross(toLight, Vector3.up).normalized;
        Vector3 up = Vector3.Cross(side, toLight);
        var pixels = new Color32[width * rows];
        var random = new System.Random(1);

        for (int y = 0; y < rows; y++)
        for (int x = 0; x < width; x++)
        {
            var origin = new Vector3(
                table.min.x + table.size.x * (x + 0.5f) / width,
                table.min.y + table.size.y * (y + 0.5f) / rows, -height);
            int hits = 0;
            for (int s = 0; s < samples; s++)
            {
                float a = (s + (float)random.NextDouble()) / samples * 2f * Mathf.PI * 5f;
                float r = penumbra * Mathf.Sqrt((s + 0.5f) / samples);
                Vector3 direction = (toLight + side * (Mathf.Cos(a) * r) + up * (Mathf.Sin(a) * r)).normalized;
                // Depuis la lumière : un rayon ne détecte pas les faces vues de dos
                if (physics.Raycast(origin + direction * 30f, -direction, 30f)) hits++;
            }
            pixels[y * width + x] = new Color32(255, 255, 255, (byte)(255 * hits / samples));
        }
        foreach (MeshCollider collider in casters) Object.DestroyImmediate(collider);

        var texture = new Texture2D(width, rows, TextureFormat.RGBA32, false);
        texture.SetPixels32(pixels);
        File.WriteAllBytes(ShadowPath, texture.EncodeToPNG());
        Object.DestroyImmediate(texture);
        AssetDatabase.ImportAsset(ShadowPath);
        var importer = (TextureImporter)AssetImporter.GetAtPath(ShadowPath);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = 100f;
        importer.mipmapEnabled = true;
        importer.alphaIsTransparency = true;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.maxTextureSize = 1024;
        importer.SaveAndReimport();

        var sprite = new GameObject("OmbresTable").AddComponent<SpriteRenderer>();
        sprite.gameObject.layer = StaticDecorCache.StaticLayer;
        sprite.transform.SetParent(decor, false);
        sprite.transform.position = new Vector3(table.center.x, table.center.y, -height);
        sprite.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(ShadowPath);
        Vector2 size = sprite.sprite.bounds.size;
        sprite.transform.localScale = new Vector3(table.size.x / size.x, table.size.y / size.y, 1f);
        sprite.sharedMaterial = AssetDatabase.GetBuiltinExtraResource<Material>("Sprites-Default.mat");
        sprite.color = new Color(0.02f, 0.015f, 0.03f, 0.6f);
        sprite.sortingOrder = -200;
    }

    private static bool HasAncestor(Transform t, string name)
    {
        for (; t != null; t = t.parent)
            if (t.name == name) return true;
        return false;
    }

    private static Light AddLight(string name, LightType type, Vector3 position, Color color, float intensity, Transform parent)
    {
        Light light = new GameObject(name).AddComponent<Light>();
        light.transform.SetParent(parent, false);
        light.transform.position = position;
        light.type = type;
        light.color = color;
        light.intensity = intensity;
        return light;
    }

    private static void BuildCamera(int rendererIndex)
    {
        Camera cam = Camera.main;
        cam.orthographic = false;
        cam.fieldOfView = 40f;
        cam.nearClipPlane = 0.3f;
        cam.farClipPlane = 80f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.03f, 0.035f, 0.08f);

        UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
        data.SetRenderer(rendererIndex);
        data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        data.antialiasingQuality = AntialiasingQuality.Medium;
        data.renderShadows = false;

        Transform rig = new GameObject("CameraRig").transform;
        cam.transform.SetParent(rig, false);
        cam.transform.localPosition = Vector3.zero;
        cam.transform.localRotation = Quaternion.identity;

        Transform menu = AddPose("RepereMenu", ToUnity(-7f, -15.5f, 11.6f), ToUnity(-7f, 0.9f, 0f));
        // Même cadrage que la caméra orthographique de la 2D (demi-hauteur 5)
        float distance = 5f / Mathf.Tan(20f * Mathf.Deg2Rad);
        float tilt = 80f * Mathf.Deg2Rad;
        Transform game = AddPose("ReperePartie", ToUnity(0f, -distance * Mathf.Cos(tilt), distance * Mathf.Sin(tilt)), Vector3.zero);
        rig.SetPositionAndRotation(menu.position, menu.rotation);

        var director = new SerializedObject(new GameObject("CameraDirector").AddComponent<CameraDirector>());
        director.FindProperty("rig").objectReferenceValue = rig;
        director.FindProperty("menuPose").objectReferenceValue = menu;
        director.FindProperty("gamePose").objectReferenceValue = game;
        director.ApplyModifiedPropertiesWithoutUndo();
    }

    private static Transform AddPose(string name, Vector3 position, Vector3 target)
    {
        Transform pose = new GameObject(name).transform;
        pose.SetPositionAndRotation(position, Quaternion.LookRotation(target - position, Vector3.back));
        return pose;
    }

    /// <summary>
    /// L'éclairage 3D est déjà lumineux : le bloom ne doit saisir que les néons
    /// </summary>
    private static void ReplacePostFX()
    {
        var fx = new SerializedObject(Object.FindFirstObjectByType<NeonPostFX>());
        fx.FindProperty("bloomThreshold").floatValue = 1.05f;
        fx.FindProperty("bloomIntensity").floatValue = 0.9f;
        fx.FindProperty("vignetteIntensity").floatValue = 0.3f;
        fx.ApplyModifiedPropertiesWithoutUndo();
    }

    #endregion

    /// <summary>
    /// Carte du mode réduite à gauche : la roue et le canard restent visibles
    /// </summary>
    private static RectTransform LayoutMenu()
    {
        ArcadeHUD hud = Object.FindFirstObjectByType<ArcadeHUD>(FindObjectsInactive.Include);
        hud.hudCanvas.planeDistance = 2f;
        NeonTheme.RefreshFonts(hud.hudCanvas.transform);

        void Place(string name, float scale, Vector2 position)
        {
            RectTransform rt = hud.GetComponentsInChildren<RectTransform>(true).First(r => r.name == name);
            rt.localScale = Vector3.one * scale;
            rt.anchoredPosition = position;
        }

        const float x = -460f;
        Place("ModeCard", 1f, new Vector2(x, -20f));
        Place("NavHint", 1.2f, new Vector2(x, -275f));
        Place("StartPrompt", 1.15f, new Vector2(x, 160f));
        Place("LeftArrow", 1.2f, new Vector2(x - 412f, -20f));
        Place("RightArrow", 1.2f, new Vector2(x + 412f, -20f));
        RectTransform title = hud.menuTitleText.rectTransform;
        title.localScale = Vector3.one;
        title.anchoredPosition = new Vector2(x, title.anchoredPosition.y);

        // Le décor est plus clair que le fond 2D : bandeaux sombres derrière l'aide et le score
        AddBand(hud.inGameHUDPanel, "HelpBand", 0f, 96f);
        AddBand(hud.inGameHUDPanel, "ScoreBand", 1f, 108f);
        RectTransform prompt = AddBand(hud.modeMenuPanel, "PromptBand", 0f, 190f);
        prompt.anchorMin = prompt.anchorMax = new Vector2(0.5f, 0f);
        prompt.anchoredPosition = new Vector2(x, 130f);
        prompt.sizeDelta = new Vector2(766f, 190f);
        prompt.GetComponent<UnityEngine.UI.Image>().color = new Color(0.01f, 0.015f, 0.04f, 0.95f);
        // Devant le voile plein écran, derrière les textes
        int firstText = hud.GetComponentsInChildren<RectTransform>(true)
            .Where(r => r.parent == prompt.parent && (r.name == "NavHint" || r.name == "StartPrompt")).Min(r => r.GetSiblingIndex());
        prompt.SetSiblingIndex(firstText - 1);
        hud.controlsHelpText.color = new Color(0.75f, 0.85f, 1f);

        // Le texte d'exemple resterait affiché pendant le travelling
        hud.statusBannerText.gameObject.SetActive(false);
        hud.comboBadgeText.gameObject.SetActive(false);

        // Voile du menu allégé pour laisser voir la table
        foreach (UnityEngine.UI.Image veil in hud.modeMenuPanel.GetComponentsInChildren<UnityEngine.UI.Image>(true))
        {
            // Par son nom : sa taille n'est pas connue quand la scène est construite sans écran
            if (veil.name == "Backdrop") veil.color = new Color(veil.color.r, veil.color.g, veil.color.b, 0.12f);
        }

        return BuildQrBlock(hud);
    }

    /// <summary>
    /// QR code vers la page Live, en bas à droite du menu
    /// </summary>
    private static RectTransform BuildQrBlock(ArcadeHUD hud)
    {
        var block = new GameObject("QrBlock", typeof(RectTransform), typeof(UnityEngine.UI.Image)).GetComponent<RectTransform>();
        block.SetParent(hud.modeMenuPanel.transform, false);
        block.anchorMin = block.anchorMax = block.pivot = new Vector2(1f, 0f);
        block.anchoredPosition = new Vector2(-40f, 40f);
        block.sizeDelta = new Vector2(250f, 300f);
        block.GetComponent<UnityEngine.UI.Image>().color = new Color(0.01f, 0.015f, 0.04f, 0.95f);

        var qr = new GameObject("QrCode", typeof(RectTransform), typeof(UnityEngine.UI.RawImage)).GetComponent<UnityEngine.UI.RawImage>();
        qr.transform.SetParent(block, false);
        qr.texture = AssetDatabase.LoadAssetAtPath<Texture2D>(QrPath);
        qr.rectTransform.sizeDelta = new Vector2(220f, 220f);
        qr.rectTransform.anchoredPosition = new Vector2(0f, 25f);

        var caption = new GameObject("QrTexte", typeof(RectTransform), typeof(TMPro.TextMeshProUGUI)).GetComponent<TMPro.TMP_Text>();
        caption.transform.SetParent(block, false);
        caption.text = "SABOTE LA PARTIE !";
        caption.fontSize = 24f;
        caption.alignment = TMPro.TextAlignmentOptions.Center;
        caption.color = NeonTheme.Magenta;
        caption.rectTransform.sizeDelta = new Vector2(236f, 50f);
        caption.rectTransform.anchoredPosition = new Vector2(0f, -117f);
        NeonTheme.StyleText(caption, true);
        caption.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
        caption.characterSpacing = 0f;
        return block;
    }

    private static RectTransform AddBand(GameObject panel, string name, float edge, float height)
    {
        var band = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image)).GetComponent<RectTransform>();
        band.SetParent(panel.transform, false);
        band.SetSiblingIndex(0);
        band.anchorMin = new Vector2(0f, edge);
        band.anchorMax = new Vector2(1f, edge);
        band.pivot = new Vector2(0.5f, edge);
        band.anchoredPosition = Vector2.zero;
        band.sizeDelta = new Vector2(0f, height);
        var image = band.GetComponent<UnityEngine.UI.Image>();
        image.color = new Color(0.01f, 0.015f, 0.04f, 0.85f);
        image.raycastTarget = false;
        return band;
    }

    private static void RegisterScene()
    {
        if (EditorBuildSettings.scenes.Any(s => s.path == TargetScene)) return;
        EditorBuildSettings.scenes = EditorBuildSettings.scenes.Append(new EditorBuildSettingsScene(TargetScene, false)).ToArray();
    }
}
