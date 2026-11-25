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
        new GameObject("AdaptiveResolution").AddComponent<AdaptiveResolution>();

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

            // Matières mates : éclairage simple, bien moins coûteux (la table couvre presque tout l'écran)
            bool matte = data.roughness >= 0.5f && data.metallic < 0.1f && data.emission <= 0f;
            m.shader = Shader.Find(matte ? "Universal Render Pipeline/Simple Lit" : "Universal Render Pipeline/Lit");
            if (matte)
            {
                m.SetFloat("_SpecularHighlights", 0f);
                m.DisableKeyword("_SPECULAR_COLOR");
                m.DisableKeyword("_SPECGLOSSMAP");
            }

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
            // Objets plats : leur ombre ne se voit pas
            if (name == "Table" || name == "CacheCode" || name == "PostIt" || name == "Nuancier" || name.StartsWith("Bouton"))
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            GameObjectUtility.SetStaticEditorFlags(renderer.gameObject, 0);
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
        // Ombres : sans effet sur la version 2D, qui n'en a pas
        pipeline.FindProperty("m_ShadowDistance").floatValue = 34f;
        pipeline.FindProperty("m_SoftShadowsSupported").boolValue = true;
        pipeline.FindProperty("m_MainLightShadowmapResolution").intValue = 1024;
        pipeline.FindProperty("m_SoftShadowQuality").intValue = (int)SoftShadowQuality.Low;
        pipeline.ApplyModifiedProperties();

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
        key.shadows = LightShadows.Soft;
        key.shadowStrength = 0.75f;

        Light lamp = AddLight("LumiereLampe", LightType.Point, ToUnity(-8.9f, .3f, 3.2f), new Color(1f, 0.62f, 0.3f), 14f, decor);
        lamp.range = 9f;
        return lamp;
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
        data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
        data.renderShadows = true;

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
        fx.FindProperty("bloomDownscale").enumValueIndex = (int)BloomDownscaleMode.Quarter;
        fx.FindProperty("bloomIterations").intValue = 4;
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
