using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Vidéo attract du menu de la borne (attract.mp4, 20 s max, sans son) : la scène 3D tourne en jeu, jouée par
/// DemoPilot, et Unity Recorder l'enregistre en 1920x1080 à 60 images/s régulières. BorneBuilder la copie au build.
/// Ligne de commande (sans -batchmode, le Recorder a besoin de la fenêtre) :
/// Unity.exe -projectPath ... -executeMethod AttractVideoRecorder.RecordAndQuit
/// </summary>
[InitializeOnLoad]
public static class AttractVideoRecorder
{
    public const string OutputFile = "attract"; // attract.mp4 à la racine du projet, comme thumbnail.png
    private const int Fps = 60;
    private const float Seconds = 19.9f; // la borne coupe la vidéo à 19 s, 20 s maximum
    private const string ActiveKey = "AttractVideo.Active";
    private const string QuitKey = "AttractVideo.Quit";

    private static RecorderController controller;

    static AttractVideoRecorder()
    {
        EditorApplication.playModeStateChanged += OnPlayMode;
    }

    [MenuItem("Simon Arcade/Enregistrer la vidéo attract")]
    public static void Record()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.OpenScene("Assets/Scenes/Simon3D.unity");
        SessionState.SetBool(ActiveKey, true);
        EditorApplication.EnterPlaymode();
    }

    public static void RecordAndQuit()
    {
        SessionState.SetBool(QuitKey, true);
        Record();
    }

    private static void OnPlayMode(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(ActiveKey, false))
        {
            SessionState.SetBool(ActiveKey, false);
            new GameObject("DemoPilot").AddComponent<DemoPilot>();
            StartRecording();
        }
        else if (change == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(QuitKey, false))
        {
            SessionState.SetBool(QuitKey, false);
            EditorApplication.Exit(0);
        }
    }

    private static void StartRecording()
    {
        var movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
        movie.name = "Attract";
        movie.Enabled = true;
        movie.EncoderSettings = new CoreEncoderSettings
        {
            Codec = CoreEncoderSettings.OutputCodec.MP4,
            EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.High
        };
        movie.CaptureAudio = false; // la borne joue les vidéos sans son
        movie.ImageInputSettings = new GameViewInputSettings { OutputWidth = 1920, OutputHeight = 1080 };
        movie.OutputFile = OutputFile;

        var settings = ScriptableObject.CreateInstance<RecorderControllerSettings>();
        settings.AddRecorderSettings(movie);
        settings.FrameRate = Fps;
        settings.CapFrameRate = true;
        settings.SetRecordModeToFrameInterval(0, Mathf.RoundToInt(Seconds * Fps) - 1);

        controller = new RecorderController(settings);
        controller.PrepareRecording();
        controller.StartRecording();
        EditorApplication.update += WaitForEnd;
    }

    private static void WaitForEnd()
    {
        if (controller.IsRecording()) return;
        EditorApplication.update -= WaitForEnd;
        controller = null;
        Debug.Log("AttractVideoRecorder : " + OutputFile + ".mp4 enregistrée");
        EditorApplication.ExitPlaymode();
    }
}
