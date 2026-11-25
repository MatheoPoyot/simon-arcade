using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Enregistre le style néon dans la scène ouverte, pour le voir et le retoucher hors mode Play :
/// - Polices TextMeshPro et sprites d'interface enregistrés dans Resources/SimonArcade
/// - Arcs de la roue, moyeu, fond et post-processing ajoutés à la scène
/// - Interface agrandie et thème appliqué une seule fois (relancer la commande ne cumule rien)
/// </summary>
public static class NeonSceneBaker
{
    private const string FontFolder = "Assets/Resources/SimonArcade/Fonts";
    private const string UiFolder = "Assets/Resources/SimonArcade/UI";

    [MenuItem("Simon Arcade/Appliquer le style néon à la scène")]
    public static void Apply()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("NeonSceneBaker : quitte le mode Play avant d'appliquer le style.");
            return;
        }

        NeonTheme.ClearCache();
        SaveFonts();
        SaveSprite(NeonTheme.PanelFillName, () => NeonTheme.BuildPanelSprite(false));
        SaveSprite(NeonTheme.PanelFrameName, () => NeonTheme.BuildPanelSprite(true));
        SaveSprite(NeonTheme.BarName, NeonTheme.BuildBarSprite);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        NeonTheme.ClearCache();

        WheelController wheel = Object.FindFirstObjectByType<WheelController>(FindObjectsInactive.Include);
        if (wheel != null) wheel.ApplyStyle();

        WheelChassis chassis = Object.FindFirstObjectByType<WheelChassis>(FindObjectsInactive.Include);
        if (chassis != null) chassis.BuildNeonChassis();

        EnsureSceneObject<NeonPostFX>("NeonPostFX");
        EnsureSceneObject<NeonBackground>("NeonBackground");

        ArcadeHUD hud = Object.FindFirstObjectByType<ArcadeHUD>(FindObjectsInactive.Include);
        if (hud != null)
        {
            hud.EnsureCanvasSetup();
            EditorUtility.SetDirty(hud);
        }

        // Les objets modifiés par code ne sont enregistrés que si la scène est marquée comme modifiée
        EditorSceneManager.MarkAllScenesDirty();
        EditorSceneManager.SaveOpenScenes();
        AssetDatabase.SaveAssets();

        Debug.Log("NeonSceneBaker : style néon enregistré dans la scène.");
    }

    private static void EnsureSceneObject<T>(string objectName) where T : MonoBehaviour
    {
        if (Object.FindFirstObjectByType<T>(FindObjectsInactive.Include) == null)
            new GameObject(objectName).AddComponent<T>();
    }

    /// <summary>Enregistre les polices du thème si elles ne le sont pas déjà</summary>
    public static void SaveFonts()
    {
        SaveFont(NeonTheme.DisplayFontFile);
        SaveFont(NeonTheme.BodyFontFile);
    }

    private static void SaveFont(string fileName)
    {
        string path = $"{FontFolder}/{fileName} SDF.asset";
        if (AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path) != null) return;

        TMP_FontAsset font = NeonTheme.CreateFontAsset(fileName);
        if (font == null) return;

        font.name = fileName + " SDF";
        font.atlasTextures[0].name = fileName + " Atlas";
        font.material.name = fileName + " Material";

        AssetDatabase.CreateAsset(font, path);
        AssetDatabase.AddObjectToAsset(font.atlasTextures[0], font);
        AssetDatabase.AddObjectToAsset(font.material, font);
    }

    private static void SaveSprite(string spriteName, System.Func<Sprite> build)
    {
        Directory.CreateDirectory(UiFolder);
        string path = $"{UiFolder}/{spriteName}.asset";
        if (AssetDatabase.LoadAssetAtPath<Sprite>(path) != null) return;

        AssetDatabase.Refresh();
        Sprite sprite = build();
        sprite.name = spriteName;
        AssetDatabase.CreateAsset(sprite, path);
        AssetDatabase.AddObjectToAsset(sprite.texture, sprite);
    }
}
