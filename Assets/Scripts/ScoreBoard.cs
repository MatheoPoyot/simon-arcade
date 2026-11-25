using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using Anatidae;

/// <summary>
/// Record de chaque mode, identique sur le site et dans le jeu :
/// - Le site fait foi pour le record de chaque mode
/// - La borne Anatidae n'a qu'un classement, commun à tous les modes : elle reçoit le meilleur score du site s'il lui manque
/// - Se met à jour en direct quand le site annonce un nouveau score, et toutes les 30 secondes
/// - PlayerPrefs ne sert que de copie hors ligne : dès que le site répond, il fait foi
/// </summary>
public class ScoreBoard : MonoBehaviour
{
    public static ScoreBoard Instance { get; private set; }

    [Header("Synchronisation")]
    [SerializeField] private float refreshInterval = 30f;
    [SerializeField] private int requestTimeout = 5;

    private const string AnatidaeApi = "http://localhost:3000/api/?game=" + HighscoreManager.GameName;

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
    /// Demande une lecture des records ; si une lecture est en cours, une autre suivra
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

        if (site != null)
        {
            Merge(site);
            yield return PushBestToAnatidae(site);
        }

        refreshing = false;
        if (refreshQueued)
        {
            refreshQueued = false;
            Refresh();
        }
    }

    private void Merge(SiteRecords site)
    {
        bool changed = false;

        foreach (GameMode mode in AllModes)
        {
            SiteRecord siteRecord = site.records?.Find(r => r.game_mode == mode.ToString());
            int best = siteRecord != null ? siteRecord.score : 0;
            string holder = siteRecord?.player_tag ?? "";

            Record current = records[mode];
            if (current.score != best || current.holder != holder)
            {
                SetRecord(mode, best, holder);
                changed = true;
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

    private IEnumerator PushBestToAnatidae(SiteRecords site)
    {
        SiteRecord best = null;
        if (site.records != null)
            foreach (SiteRecord record in site.records)
                if (best == null || record.score > best.score) best = record;
        if (best == null) yield break;

        bool online = false;
        int anatidaeScore = 0;
        yield return FetchAnatidaeBest(score => { online = true; anatidaeScore = score; });

        // Un serveur qui refuserait le record ne doit pas le recevoir à chaque lecture
        if (!online || anatidaeScore >= best.score || !pushed.Add($"{best.player_tag}:{best.score}")) yield break;

        // Le site retire les « _ » des pseudos, alors qu'Anatidae exige trois caractères
        string name = (best.player_tag ?? "").PadRight(3, '_');
        string json = JsonUtility.ToJson(new HighscoreManager.HighscoreEntry { name = name, score = best.score });
        using UnityWebRequest request = new UnityWebRequest(AnatidaeApi, "POST")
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

    private IEnumerator FetchAnatidaeBest(Action<int> onResult)
    {
        using UnityWebRequest request = UnityWebRequest.Get(AnatidaeApi);
        request.timeout = requestTimeout;
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success) yield break;

        int best = 0;
        try
        {
            var data = JsonUtility.FromJson<HighscoreManager.HighscoreData>(request.downloadHandler.text);
            if (data.highscores != null)
            {
                foreach (HighscoreManager.HighscoreEntry entry in data.highscores)
                    best = Mathf.Max(best, entry.score);
            }
        }
        catch (ArgumentException)
        {
            yield break;
        }

        onResult(best);
    }
}
