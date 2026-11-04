using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using Anatidae;

/// <summary>
/// Record de chaque mode, identique sur le site, la borne et dans le jeu :
/// - Lit le record du site compagnon et les highscores Anatidae de chaque mode, et garde le plus haut
/// - Si l'une des deux sources a un retard (site hors ligne pendant une partie...), lui renvoie le record manquant
/// - Se met à jour en direct quand le site annonce un nouveau score, et toutes les 30 secondes
/// - PlayerPrefs ne sert que de copie hors ligne : dès qu'une source répond, elle fait foi
/// </summary>
public class ScoreBoard : MonoBehaviour
{
    public static ScoreBoard Instance { get; private set; }

    [Header("Synchronisation")]
    [SerializeField] private float refreshInterval = 30f;
    [SerializeField] private int requestTimeout = 5;

    private const string AnatidaeApi = "http://localhost:3000/api/?game=";

    public struct Record
    {
        public int score;
        public string holder;
    }

#pragma warning disable 0649 // champs remplis par JsonUtility
    [Serializable]
    private class SiteRecord
    {
        public string game_mode;
        public string player_tag;
        public int score;
    }

    [Serializable]
    private class SiteRecords
    {
        public List<SiteRecord> records;
    }
#pragma warning restore 0649

    /// <summary>Un record a changé : l'affichage doit être rafraîchi</summary>
    public event Action OnRecordsChanged;

    private readonly Dictionary<GameMode, Record> records = new Dictionary<GameMode, Record>();
    private readonly HashSet<string> pushed = new HashSet<string>();
    private ScoreSender scoreSender;
    private bool refreshing;
    private bool refreshQueued;

    private static GameMode[] AllModes => (GameMode[])Enum.GetValues(typeof(GameMode));

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else if (Instance != this) { Destroy(gameObject); return; }

        foreach (GameMode mode in AllModes)
        {
            records[mode] = new Record
            {
                score = PlayerPrefs.GetInt($"HighScore_{mode}", 0),
                holder = PlayerPrefs.GetString($"HighScoreTag_{mode}", "")
            };
        }
    }

    private void Start()
    {
        scoreSender = FindFirstObjectByType<ScoreSender>();
        if (ArcadeLink.Instance != null) ArcadeLink.Instance.OnScoreRecorded += HandleLiveScore;
        StartCoroutine(RefreshLoop());
    }

    private void OnDestroy()
    {
        if (ArcadeLink.Instance != null) ArcadeLink.Instance.OnScoreRecorded -= HandleLiveScore;
    }

    public Record GetRecord(GameMode mode) => records[mode];

    /// <summary>
    /// Demande une lecture des deux sources ; si une lecture est en cours, une autre suivra
    /// </summary>
    public void Refresh()
    {
        if (refreshing) refreshQueued = true;
        else StartCoroutine(RefreshRoutine());
    }

    /// <summary>
    /// Score tout juste réalisé : le record affiché n'attend pas la réponse des serveurs
    /// </summary>
    public void ReportScore(GameMode mode, int score, string holder)
    {
        if (score <= records[mode].score) return;
        SetRecord(mode, score, holder);
        OnRecordsChanged?.Invoke();
    }

    private void HandleLiveScore(string modeName, int score, string holder)
    {
        if (Enum.TryParse(modeName, out GameMode mode)) ReportScore(mode, score, holder);
    }

    private IEnumerator RefreshLoop()
    {
        while (true)
        {
            Refresh();
            yield return new WaitForSeconds(refreshInterval);
        }
    }

    private IEnumerator RefreshRoutine()
    {
        refreshing = true;

        SiteRecords site = null;
        yield return FetchSite(result => site = result);

        var anatidae = new Dictionary<GameMode, HighscoreManager.HighscoreEntry>();
        bool anatidaeOnline = true;
        foreach (GameMode mode in AllModes)
        {
            bool reached = false;
            yield return FetchAnatidae(mode, (ok, best) =>
            {
                reached = ok;
                if (ok) anatidae[mode] = best;
            });

            // Hors de la borne, inutile d'interroger les autres modes
            if (!reached)
            {
                anatidaeOnline = false;
                break;
            }
        }

        if (site != null || anatidaeOnline)
            Merge(site, anatidaeOnline ? anatidae : null);

        refreshing = false;
        if (refreshQueued)
        {
            refreshQueued = false;
            Refresh();
        }
    }

    private void Merge(SiteRecords site, Dictionary<GameMode, HighscoreManager.HighscoreEntry> anatidae)
    {
        bool changed = false;

        foreach (GameMode mode in AllModes)
        {
            SiteRecord siteRecord = site?.records?.Find(r => r.game_mode == mode.ToString());
            int siteScore = siteRecord != null ? siteRecord.score : 0;

            int anatidaeScore = 0;
            string anatidaeName = "";
            if (anatidae != null && anatidae.TryGetValue(mode, out HighscoreManager.HighscoreEntry entry))
            {
                anatidaeScore = entry.score;
                anatidaeName = entry.name;
            }

            int best = Mathf.Max(siteScore, anatidaeScore);
            string holder = siteScore >= anatidaeScore ? siteRecord?.player_tag : anatidaeName;

            Record current = records[mode];
            if (current.score != best || current.holder != (holder ?? ""))
            {
                SetRecord(mode, best, holder ?? "");
                changed = true;
            }

            // Les deux sources répondent mais diffèrent : celle en retard reçoit le record
            if (site != null && anatidae != null)
            {
                if (anatidaeScore > siteScore) PushOnce($"site:{mode}:{anatidaeScore}", () => PushToSite(mode, anatidaeScore, anatidaeName));
                else if (siteScore > anatidaeScore) PushOnce($"anatidae:{mode}:{siteScore}", () => StartCoroutine(PushToAnatidae(mode, siteScore, holder)));
            }
        }

        if (changed)
        {
            PlayerPrefs.Save();
            OnRecordsChanged?.Invoke();
        }
    }

    private void SetRecord(GameMode mode, int score, string holder)
    {
        records[mode] = new Record { score = score, holder = holder };
        PlayerPrefs.SetInt($"HighScore_{mode}", score);
        PlayerPrefs.SetString($"HighScoreTag_{mode}", holder);
    }

    // Un serveur qui refuserait le record ne doit pas le recevoir à chaque lecture
    private void PushOnce(string key, Action push)
    {
        if (pushed.Add(key)) push();
    }

    private void PushToSite(GameMode mode, int score, string holder)
    {
        if (scoreSender != null) scoreSender.SendScore(holder, score, mode);
    }

    private IEnumerator PushToAnatidae(GameMode mode, int score, string holder)
    {
        string json = JsonUtility.ToJson(new HighscoreManager.HighscoreEntry { name = holder, score = score });
        using UnityWebRequest request = new UnityWebRequest(AnatidaeApi + GameModeInfo.GetSlug(mode), "POST")
        {
            uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json)) { contentType = "application/json" },
            downloadHandler = new DownloadHandlerBuffer(),
            timeout = requestTimeout
        };
        yield return request.SendWebRequest();
    }

    private IEnumerator FetchSite(Action<SiteRecords> onResult)
    {
        if (scoreSender == null) yield break;

        using UnityWebRequest request = scoreSender.CreateRecordsRequest();
        request.timeout = requestTimeout;
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success) yield break;

        try { onResult(JsonUtility.FromJson<SiteRecords>(request.downloadHandler.text)); }
        catch (ArgumentException) { /* réponse illisible : le site est considéré absent */ }
    }

    private IEnumerator FetchAnatidae(GameMode mode, Action<bool, HighscoreManager.HighscoreEntry> onResult)
    {
        using UnityWebRequest request = UnityWebRequest.Get(AnatidaeApi + GameModeInfo.GetSlug(mode));
        request.timeout = requestTimeout;
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            onResult(false, default);
            yield break;
        }

        var best = new HighscoreManager.HighscoreEntry();
        try
        {
            var data = JsonUtility.FromJson<HighscoreManager.HighscoreData>(request.downloadHandler.text);
            if (data.highscores != null)
            {
                foreach (HighscoreManager.HighscoreEntry entry in data.highscores)
                    if (entry.score > best.score) best = entry;
            }
        }
        catch (ArgumentException)
        {
            onResult(false, default);
            yield break;
        }

        onResult(true, best);
    }
}
