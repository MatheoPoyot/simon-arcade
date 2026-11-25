using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>Build WebGL de la version 3D, prêt à copier sur la borne (avec info.json et vignette).</summary>
public static class BorneBuilder
{
    private const string Output = "Builds/simon-arcade-3d";

    [MenuItem("Simon Arcade/Construire la version borne (3D)")]
    public static void Build()
    {
        if (!File.Exists("Assets/Resources/SimonArcade/arcade-key.txt"))
            Debug.LogWarning("arcade-key.txt absent : le site refusera les scores si une clé est définie sur le serveur.");

        BuildReport report = BuildPipeline.BuildPlayer(
            new[] { "Assets/Scenes/Simon3D.unity" }, Output, BuildTarget.WebGL, BuildOptions.None);
        if (report.summary.result != BuildResult.Succeeded)
            throw new System.Exception("Build raté : " + report.summary.result);

        File.Copy("info.json", Output + "/info.json", true);
        File.Copy("thumbnail.png", Output + "/thumbnail.png", true);
        Debug.Log("Build borne terminé : " + Output);
    }
}
