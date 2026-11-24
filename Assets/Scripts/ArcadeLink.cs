using System;
using System.Collections.Concurrent;
using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#else
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
#endif

/// <summary>
/// Liaison temps réel avec le site compagnon (WebSocket) :
/// - Diffuse l'état de la partie (début, manche, fin) aux spectateurs du site
/// - Reçoit les sabotages validés par le serveur et les transmet au GameManager
/// - Reconnexion automatique ; le jeu reste 100% jouable hors ligne
/// WebGL : passe par ArcadeLink.jslib. Éditeur / Standalone : ClientWebSocket.
/// </summary>
public class ArcadeLink : MonoBehaviour
{
    public static ArcadeLink Instance { get; private set; }

    [Header("URL WebSocket du site compagnon")]
    [SerializeField] private string serverUrl = "ws://localhost:5000/ws?role=arcade";
    [SerializeField] private bool enableLink = true;
    [Tooltip("Dans l'éditeur, se connecte au serveur local et jamais au vrai site")]
    [SerializeField] private bool useLocalServerInEditor = true;

    private const string LocalServerUrl = "ws://localhost:5000/ws?role=arcade";

    private string ServerUrl => Application.isEditor && useLocalServerInEditor ? LocalServerUrl : serverUrl;

    /// <summary>Sabotage reçu du site : (type, pseudo du saboteur)</summary>
    public event Action<string, string> OnSabotage;

    /// <summary>Score enregistré par le site : (mode, score, pseudo)</summary>
    public event Action<string, int, string> OnScoreRecorded;

    public bool IsConnected { get; private set; }

    [Serializable]
    private class OutMessage
    {
        public string type;
        public string mode;
        public int round;
        public int score;
        public int player;
        public string reason;
        public string kind;
        public string by;
        public string key;
    }

#pragma warning disable 0649 // champs remplis par JsonUtility
    [Serializable]
    private class ScoreEntry
    {
        public string player_tag;
        public int score;
        public string game_mode;
    }

    [Serializable]
    private class InMessage
    {
        public string type;
        public string kind;
        public string by;
        public ScoreEntry entry;
    }
#pragma warning restore 0649

    private readonly ConcurrentQueue<string> inbox = new ConcurrentQueue<string>();

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern void ArcadeLink_Connect(string url, string gameObjectName);
    [DllImport("__Internal")] private static extern void ArcadeLink_Send(string message);
#else
    private ClientWebSocket socket;
    private CancellationTokenSource cts;
    private readonly SemaphoreSlim sendLock = new SemaphoreSlim(1, 1);
#endif

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else if (Instance != this) { Destroy(gameObject); return; }
    }

    private void Start()
    {
        if (!enableLink || string.IsNullOrEmpty(serverUrl)) return;

#if UNITY_WEBGL && !UNITY_EDITOR
        ArcadeLink_Connect(ServerUrl, gameObject.name);
#else
        cts = new CancellationTokenSource();
        _ = ConnectLoop(cts.Token);
#endif
    }

    private void Update()
    {
        // Les messages sont traités sur le thread principal de Unity
        while (inbox.TryDequeue(out string raw))
        {
            HandleMessage(raw);
        }
    }

    private void HandleMessage(string raw)
    {
        InMessage msg;
        try { msg = JsonUtility.FromJson<InMessage>(raw); }
        catch { return; }

        if (msg != null && msg.type == "sabotage" && !string.IsNullOrEmpty(msg.kind))
        {
            OnSabotage?.Invoke(msg.kind, string.IsNullOrEmpty(msg.by) ? "Anonyme" : msg.by);
        }
        else if (msg != null && msg.type == "score:new" && msg.entry != null)
        {
            OnScoreRecorded?.Invoke(msg.entry.game_mode, msg.entry.score, msg.entry.player_tag);
        }
    }

    #region Messages envoyés au site

    /// <summary>Premier message : la borne s'identifie auprès du serveur</summary>
    private void SendHello() =>
        Send(new OutMessage { type = "hello", key = ArcadeKey.Value });

    public void SendGameStart(GameMode mode) =>
        Send(new OutMessage { type = "game:start", mode = mode.ToString() });

    public void SendRound(int round, int score, int player = 1) =>
        Send(new OutMessage { type = "game:round", round = round, score = score, player = player });

    public void SendGameOver(int score, string reason) =>
        Send(new OutMessage { type = "game:over", score = score, reason = reason });

    public void SendIdle() =>
        Send(new OutMessage { type = "game:idle" });

    public void SendSabotageApplied(string kind, string by) =>
        Send(new OutMessage { type = "sabotage:applied", kind = kind, by = by });

    private void Send(OutMessage message)
    {
        if (!enableLink || !IsConnected) return;
        string json = JsonUtility.ToJson(message);

#if UNITY_WEBGL && !UNITY_EDITOR
        ArcadeLink_Send(json);
#else
        _ = SendAsync(json);
#endif
    }

    #endregion

#if UNITY_WEBGL && !UNITY_EDITOR
    // Callbacks appelés par ArcadeLink.jslib
    public void OnSocketOpen(string _) { IsConnected = true; SendHello(); Debug.Log("ArcadeLink: connecté au site compagnon."); }
    public void OnSocketClosed(string _) { IsConnected = false; }
    public void OnSocketMessage(string raw) { inbox.Enqueue(raw); }
#else
    private async Task ConnectLoop(CancellationToken token)
    {
        int retryMs = 1000;
        while (!token.IsCancellationRequested)
        {
            socket = new ClientWebSocket();
            try
            {
                await socket.ConnectAsync(new Uri(ServerUrl), token);
                IsConnected = true;
                retryMs = 1000;
                SendHello();
                Debug.Log("ArcadeLink: connecté au site compagnon.");
                await ReceiveLoop(token);
            }
            catch (Exception)
            {
                // Serveur absent : on réessaie plus tard sans gêner la partie
            }
            finally
            {
                IsConnected = false;
                socket.Dispose();
            }

            if (token.IsCancellationRequested) break;
            try { await Task.Delay(retryMs, token); } catch (TaskCanceledException) { break; }
            retryMs = Mathf.Min(retryMs * 2, 15000);
        }
    }

    private async Task ReceiveLoop(CancellationToken token)
    {
        var buffer = new byte[4096];
        var builder = new StringBuilder();

        while (socket.State == WebSocketState.Open && !token.IsCancellationRequested)
        {
            WebSocketReceiveResult result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token);
            if (result.MessageType == WebSocketMessageType.Close) break;

            builder.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
            if (result.EndOfMessage)
            {
                inbox.Enqueue(builder.ToString());
                builder.Clear();
            }
        }
    }

    private async Task SendAsync(string json)
    {
        await sendLock.WaitAsync();
        try
        {
            if (socket != null && socket.State == WebSocketState.Open)
            {
                var bytes = Encoding.UTF8.GetBytes(json);
                await socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None);
            }
        }
        catch (Exception)
        {
            // Envoi perdu : sans importance, l'état est rediffusé à la manche suivante
        }
        finally
        {
            sendLock.Release();
        }
    }

    private void OnDestroy()
    {
        if (cts != null)
        {
            cts.Cancel();
            cts.Dispose();
            cts = null;
        }
    }
#endif
}
