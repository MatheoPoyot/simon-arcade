using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using Anatidae;

/// <summary>
/// Envoi des scores vers le serveur web externe compagnon.
/// Utilise AnatidaeProxyWebRequest pour contourner les blocages CORS sur la borne Anatidae en WebGL.
/// </summary>
public class ScoreSender : MonoBehaviour
{
    [Header("URL de l'API de votre site Web compagnon")]
    [SerializeField] private string apiUrl = "http://localhost:5000/api/scores";
    [SerializeField] private bool useAnatidaeProxy = true;
    [Tooltip("Dans l'éditeur, envoie les scores au serveur local et jamais au vrai site")]
    [SerializeField] private bool useLocalServerInEditor = true;

    private const string LocalApiUrl = "http://localhost:5000/api/scores";

    private string ApiUrl => Application.isEditor && useLocalServerInEditor ? LocalApiUrl : apiUrl;

    [System.Serializable]
    public class ScorePayload
    {
        public string player_tag;
        public int score;
        public string game_mode;
        public string key;
    }

    public void SendScore(string tag, int finalScore, GameMode mode, System.Action onSent = null)
    {
        StartCoroutine(PostScoreRoutine(tag, finalScore, mode.ToString(), onSent));
    }

    /// <summary>
    /// Requête de lecture des records par mode, par le même chemin que l'envoi des scores
    /// </summary>
    public UnityWebRequest CreateRecordsRequest()
    {
        string url = ApiUrl.Replace("/api/scores", "/api/records");
        return useAnatidaeProxy && Application.platform == RuntimePlatform.WebGLPlayer
            ? AnatidaeProxyWebRequest.Get(url)
            : UnityWebRequest.Get(url);
    }

    private IEnumerator PostScoreRoutine(string tag, int finalScore, string modeName, System.Action onSent)
    {
        ScorePayload data = new ScorePayload
        {
            player_tag = string.IsNullOrEmpty(tag) ? "P1" : tag,
            score = finalScore,
            game_mode = modeName,
            key = ArcadeKey.Value
        };

        string json = JsonUtility.ToJson(data);
        UnityWebRequest request;

        if (useAnatidaeProxy && Application.platform == RuntimePlatform.WebGLPlayer)
        {
            request = AnatidaeProxyWebRequest.Post(ApiUrl, json, "application/json");
        }
        else
        {
            request = new UnityWebRequest(ApiUrl, "POST");
            byte[] bodyRaw = Encoding.UTF8.GetBytes(json);
            request.uploadHandler = new UploadHandlerRaw(bodyRaw);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
        }

        yield return request.SendWebRequest();

        if (request.result == UnityWebRequest.Result.Success)
        {
            Debug.Log($"ScoreSender: Score {finalScore} synchronisé avec le serveur web pour le mode {modeName} !");
        }
        else
        {
            Debug.LogWarning($"ScoreSender: Notification serveur web indisponible ({request.error}).");
        }

        onSent?.Invoke();
    }
}