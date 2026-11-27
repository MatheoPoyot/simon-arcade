using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public enum GameMode
{
    ArcadeEvolution = 0,   // Mode Principal : Progression évolutive (1-4 classique, 5-8 rotation, 9-12 swap, 13+ chaos)
    TurboBPM = 1,          // Modificateur continu : Tempo doublé et chrono court dès le début
    ContinuousRotate = 2,  // Modificateur continu : Rotation à CHAQUE manche dès le début
    ContinuousSwap = 3,    // Modificateur continu : Permutation à CHAQUE manche dès le début
    PureClassic = 4,       // Modificateur continu : Simon pur sans aucun twist (mémoire d'endurance)
    ClassicDuo = 5         // 2 joueurs : Simon pur, les joueurs rejouent la même séquence à tour de rôle
}

public enum GameState
{
    ModeSelect,
    Countdown,
    ComputerTurn,
    TwistPhase,
    PlayerTurn,
    RoundSuccess,
    GameOver
}

public static class GameModeInfo
{
    public static string GetTitle(GameMode mode) => mode switch
    {
        GameMode.ArcadeEvolution => "ARCADE ÉVOLUTION",
        GameMode.TurboBPM => "TURBO SPEED",
        GameMode.ContinuousRotate => "TOURNIS NON-STOP",
        GameMode.ContinuousSwap => "SWAP MANIA",
        GameMode.PureClassic => "PUR CLASSIQUE",
        GameMode.ClassicDuo => "DUO CLASSIQUE",
        _ => mode.ToString()
    };

    public static string GetTag(GameMode mode) => mode switch
    {
        GameMode.ArcadeEvolution => "* MODE PRINCIPAL *",
        GameMode.TurboBPM => ">> VITESSE MAX <<",
        GameMode.ContinuousRotate => "< ROTATION CONTINUE >",
        GameMode.ContinuousSwap => "[ PERMUTATION CONTINUE ]",
        GameMode.PureClassic => "+ MEMOIRE PURE +",
        GameMode.ClassicDuo => "+ 2 JOUEURS +",
        _ => ""
    };

    public static string GetDescription(GameMode mode) => mode switch
    {
        GameMode.ArcadeEvolution => "Twists évolutifs : 1-4 Classique, puis Rotation, Permutation et Chaos progressif !",
        GameMode.TurboBPM => "Tempo x2 et chrono réduit à 3s dès la première manche. Pour réflexes éclair !",
        GameMode.ContinuousRotate => "La roue pivote de 90° ou 180° à CHAQUE manche dès le Round 1 !",
        GameMode.ContinuousSwap => "Deux quadrants échangent leur place à CHAQUE manche dès le Round 1 !",
        GameMode.PureClassic => "L'expérience Simon authentique des années 80 sans rotation ni permutation.",
        GameMode.ClassicDuo => "Simon pur à deux : chacun rejoue la même séquence à son tour. Le premier qui se trompe perd !",
        _ => ""
    };

    /// <summary>Titre honorifique selon la manche atteinte</summary>
    public static string GetRank(int round) => round switch
    {
        >= 13 => "MAÎTRE DU SIMON",
        >= 8 => "CANARD CONFIRMÉ",
        >= 4 => "APPRENTI CANARD",
        _ => "MÉMOIRE DE POISSON ROUGE"
    };

    public static Color GetColor(GameMode mode) => mode switch
    {
        GameMode.ArcadeEvolution => new Color(0f, 0.9f, 1f),
        GameMode.TurboBPM => new Color(1f, 0.75f, 0.1f),
        GameMode.ContinuousRotate => new Color(0.85f, 0.2f, 1f),
        GameMode.ContinuousSwap => new Color(1f, 0.15f, 0.4f),
        GameMode.PureClassic => new Color(0.1f, 1f, 0.5f),
        GameMode.ClassicDuo => new Color(1f, 0.9f, 0.15f),
        _ => Color.white
    };
}

/// <summary>
/// Moteur principal de SimonArcade :
/// - Menu d'accueil avec sélection des modes et modificateurs continus
/// - Leaderboard et high scores dédiés et séparés pour chaque mode
/// - Boucle arcade dynamique de 2-4 minutes
/// - Mode Duo Classique (2 joueurs en alternance)
/// - Sabotages envoyés en direct par les spectateurs du site compagnon (ArcadeLink)
/// - Intégration complète avec Anatidae et l'API de la borne
/// </summary>
public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    // Réactions du décor 3D. Les abonnés doivent se désabonner dans OnDestroy :
    // sans rechargement de domaine, ces événements survivent à l'arrêt du mode Play.
    public static event System.Action<int> OnNote;
    public static event System.Action OnGo;
    public static event System.Action OnRoundSuccess;
    public static event System.Action OnError;
    public static event System.Action<float> OnBlackout;

    public static void RaiseNote(int slot) => OnNote?.Invoke(slot);

    [Header("Composants Clés")]
    public WheelController wheel;
    public InputReader inputReader;
    public ScoreSender scoreSender;
    public ArcadeLink arcadeLink;

    [Header("Mode Actuel")]
    public GameMode activeMode = GameMode.ArcadeEvolution;

    [Header("Progression du Mode Arcade Évolution")]
    public int rotateUnlockRound = 5;
    public int swapUnlockRound = 9;
    public int chaosUnlockRound = 13;

    [Header("Sabotages du Site Compagnon")]
    [Tooltip("Nombre max de sabotages en attente (les suivants sont ignorés)")]
    public int maxPendingSabotages = 2;
    [Tooltip("Facteur appliqué au chrono par le sabotage TURBO")]
    public float turboSabotageTimerFactor = 0.6f;
    [Tooltip("Bonus par note de la séquence quand une manche sabotée est réussie")]
    public int sabotageSurvivalBonusPerNote = 250;

    private struct PendingSabotage
    {
        public string kind;
        public string by;
    }

    private GameState currentState = GameState.ModeSelect;
    private List<int> sequence = new List<int>();
    private int playerStep = 0;
    private int score = 0;
    private int round = 0;
    private int comboCount = 1;
    private float lastStepTime = 0f;

    private float turnTimeLimit = 5f;
    private float remainingTime = 5f;
    private float lastTickSecond = -1f;

    // L'écran de fin n'écoute les commandes qu'une fois la saisie du nom terminée
    private bool gameOverInputReady = false;

    // Sabotages
    private readonly Queue<PendingSabotage> pendingSabotages = new Queue<PendingSabotage>();
    private bool sabotagedThisRound = false;
    private float sabotageTimerFactor = 1f;
    // Sabotage qui gêne la vue, appliqué au début du tour du joueur (blackout, coffee, duck)
    private string pendingObstruction = null;

    // Démonstration des règles avant la première partie d'un nouveau joueur
    private bool tutorialPending = true;

    // Mode Duo
    private int currentPlayer = 1;
    private int firstPlayerOfRound = 1;
    private readonly int[] duoScores = new int[2];

    private readonly GameMode[] allModes = new GameMode[]
    {
        GameMode.ArcadeEvolution,
        GameMode.TurboBPM,
        GameMode.ContinuousRotate,
        GameMode.ContinuousSwap,
        GameMode.PureClassic,
        GameMode.ClassicDuo
    };

    private int selectedModeIndex = 0;

    private bool IsDuo => activeMode == GameMode.ClassicDuo;

    /// <summary>Duo : rouge pour J1, bleu pour J2 (lueur des bords, statut, scores)</summary>
    public static Color PlayerColor(int player) => player == 1 ? new Color(1f, 0.16f, 0.2f) : new Color(0.15f, 0.5f, 1f);

    // Les modes "classiques" gardent leur promesse de mémoire pure : pas de sabotage
    private bool SabotageAllowed => activeMode != GameMode.PureClassic && activeMode != GameMode.ClassicDuo;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else if (Instance != this) { Destroy(gameObject); return; }

        EnsureDependencies();
    }

    private void Start()
    {
        // Initialisation de l'API Anatidae pour le mode principal par défaut
        RefreshAnatidaeHighscores();

        if (arcadeLink != null)
            arcadeLink.OnSabotage += HandleSabotageReceived;

        if (ScoreBoard.Instance != null)
            ScoreBoard.Instance.OnRecordsChanged += HandleRecordsChanged;

        // Affichage de l'écran d'accueil de sélection des modes
        ShowModeSelectScreen();
    }

    private void OnDestroy()
    {
        if (arcadeLink != null)
            arcadeLink.OnSabotage -= HandleSabotageReceived;

        if (ScoreBoard.Instance != null)
            ScoreBoard.Instance.OnRecordsChanged -= HandleRecordsChanged;
    }

    private void EnsureDependencies()
    {
        if (wheel == null)
            wheel = FindFirstObjectByType<WheelController>();

        if (inputReader == null)
        {
            inputReader = GetComponent<InputReader>();
            if (inputReader == null) inputReader = gameObject.AddComponent<InputReader>();
        }

        if (scoreSender == null)
            scoreSender = GetComponent<ScoreSender>();

        if (arcadeLink == null)
        {
            arcadeLink = FindFirstObjectByType<ArcadeLink>();
            if (arcadeLink == null)
            {
                GameObject linkGo = new GameObject("ArcadeLink");
                arcadeLink = linkGo.AddComponent<ArcadeLink>();
            }
        }

        if (FindFirstObjectByType<ArcadeAudioSynthesizer>() == null)
        {
            GameObject audioGo = new GameObject("ArcadeAudioSynthesizer");
            audioGo.AddComponent<ArcadeAudioSynthesizer>();
        }

        if (FindFirstObjectByType<ScoreBoard>() == null)
        {
            GameObject boardGo = new GameObject("ScoreBoard");
            boardGo.AddComponent<ScoreBoard>();
        }

        if (FindFirstObjectByType<ArcadeMusicPlayer>() == null)
        {
            GameObject musicGo = new GameObject("ArcadeMusicPlayer");
            musicGo.AddComponent<ArcadeMusicPlayer>();
        }

        // Style néon : post-processing (bloom) et fond animé
        if (FindFirstObjectByType<NeonPostFX>() == null)
        {
            GameObject postGo = new GameObject("NeonPostFX");
            postGo.AddComponent<NeonPostFX>();
        }

        // En 3D, la table remplace le fond animé
        if (FindFirstObjectByType<CameraDirector>() == null && FindFirstObjectByType<NeonBackground>() == null)
        {
            GameObject bgGo = new GameObject("NeonBackground");
            bgGo.AddComponent<NeonBackground>();
        }

        if (FindFirstObjectByType<JuiceController>() == null)
        {
            GameObject juiceGo = new GameObject("JuiceController");
            juiceGo.AddComponent<JuiceController>();
        }

        if (FindFirstObjectByType<ArcadeHUD>() == null)
        {
            GameObject hudGo = new GameObject("ArcadeHUD");
            hudGo.AddComponent<ArcadeHUD>();
        }

        if (FindFirstObjectByType<Anatidae.HighscoreManager>() == null)
        {
            GameObject anatidaePrefab = Resources.Load<GameObject>("AnatidaeInterface");
            if (anatidaePrefab != null)
            {
                Instantiate(anatidaePrefab);
            }
        }
    }

    private void RefreshAnatidaeHighscores()
    {
        StartCoroutine(Anatidae.HighscoreManager.FetchHighscores());
    }

    public void ShowModeSelectScreen()
    {
        currentState = GameState.ModeSelect;
        pendingSabotages.Clear();

        if (arcadeLink != null)
            arcadeLink.SendIdle();

        if (ArcadeHUD.Instance != null)
        {
            ArcadeHUD.Instance.HideGameOver();
        }

        if (wheel != null)
        {
            wheel.ResetWheelToDefaults();
            // La mini-roue de la carte illustre le mode : la grande roue ne doit pas apparaître derrière
            // (en 3D elle fait partie du décor)
            if (CameraDirector.Instance == null) wheel.SetVisible(false);
        }

        if (CameraDirector.Instance != null)
            CameraDirector.Instance.ToMenu();

        if (ArcadeMusicPlayer.Instance != null)
            ArcadeMusicPlayer.Instance.PlayMenu();

        // Préparation des métadonnées des modes pour le HUD
        string[] titles = new string[allModes.Length];
        string[] tags = new string[allModes.Length];
        string[] descriptions = new string[allModes.Length];
        Color[] colors = new Color[allModes.Length];

        for (int i = 0; i < allModes.Length; i++)
        {
            titles[i] = GameModeInfo.GetTitle(allModes[i]);
            tags[i] = GameModeInfo.GetTag(allModes[i]);
            descriptions[i] = GameModeInfo.GetDescription(allModes[i]);
            colors[i] = GameModeInfo.GetColor(allModes[i]);
        }

        ReadRecords(out int[] highscores, out string[] holders);

        if (ArcadeHUD.Instance != null)
        {
            ArcadeHUD.Instance.SetupModeMenu(titles, tags, descriptions, highscores, holders, colors, selectedModeIndex);
        }

        if (ScoreBoard.Instance != null)
            ScoreBoard.Instance.Refresh();
    }

    private void ReadRecords(out int[] highscores, out string[] holders)
    {
        highscores = new int[allModes.Length];
        holders = new string[allModes.Length];

        if (ScoreBoard.Instance == null) return;

        for (int i = 0; i < allModes.Length; i++)
        {
            ScoreBoard.Record record = ScoreBoard.Instance.GetRecord(allModes[i]);
            highscores[i] = record.score;
            holders[i] = record.holder;
        }
    }

    private void HandleRecordsChanged()
    {
        if (currentState != GameState.ModeSelect || ArcadeHUD.Instance == null) return;

        ReadRecords(out int[] highscores, out string[] holders);
        ArcadeHUD.Instance.SetModeRecords(highscores, holders);
    }

    private void Update()
    {
        if (JuiceController.Instance != null)
            JuiceController.Instance.SetPlayerGlow(IsDuo && currentState != GameState.ModeSelect && currentState != GameState.GameOver
                ? PlayerColor(currentPlayer) : (Color?)null);

        // 1. Navigation dans le Menu d'Accueil / Sélection des modes
        if (currentState == GameState.ModeSelect)
        {
            HandleModeSelectInput();
            return;
        }

        // 2. Gestion après Game Over
        if (currentState == GameState.GameOver)
        {
            if (gameOverInputReady && !Anatidae.HighscoreManager.IsHighscoreInputScreenShown)
            {
                // Start / Espace : Rejouer ce même mode
                if (inputReader != null && (inputReader.IsStartButtonPressed() || inputReader.IsActionButtonPressed()))
                {
                    ReplayFromGameOver();
                }
                // Bouton 2 / Échap : Retourner au menu des modes
                else if (inputReader != null && inputReader.IsBackButtonPressed())
                {
                    ReturnToModeMenuFromGameOver();
                }
            }
            return;
        }

        // 3. Gestion du tour du joueur
        if (currentState == GameState.PlayerTurn)
        {
            HandlePlayerTurnTimer();
            if (currentState == GameState.PlayerTurn)
                HandlePlayerInput();
        }
    }

    public void ReplayFromGameOver()
    {
        if (currentState != GameState.GameOver || !gameOverInputReady) return;
        Anatidae.HighscoreManager.HideHighscores();
        if (ArcadeHUD.Instance != null) ArcadeHUD.Instance.HideGameOver();
        StartCoroutine(StartNewGameRoutine());
    }

    public void ReturnToModeMenuFromGameOver()
    {
        if (currentState != GameState.GameOver || !gameOverInputReady) return;
        Anatidae.HighscoreManager.HideHighscores();
        if (ArcadeHUD.Instance != null) ArcadeHUD.Instance.HideGameOver();
        ShowModeSelectScreen();
    }

    private void HandleModeSelectInput()
    {
        if (inputReader == null || Anatidae.HighscoreManager.IsHighscoreInputScreenShown) return;
        if (AttractMode.Instance != null && AttractMode.Instance.ConsumeInput(inputReader)) return;

        int vert = inputReader.ReadMenuVertical();
        if (vert != 0)
        {
            // Navigation verticale : 1 = Haut, -1 = Bas
            if (vert < 0)
                selectedModeIndex = (selectedModeIndex + 1) % allModes.Length;
            else
                selectedModeIndex = (selectedModeIndex - 1 + allModes.Length) % allModes.Length;

            if (ArcadeAudioSynthesizer.Instance != null)
                ArcadeAudioSynthesizer.Instance.PlayMenuNavigate();

            if (ArcadeHUD.Instance != null)
                ArcadeHUD.Instance.SetSelectedMode(selectedModeIndex);
        }

        // Lancement du mode sélectionné avec Start, Espace ou bouton d'action
        if (inputReader.IsStartButtonPressed() || inputReader.IsActionButtonPressed())
        {
            LaunchSelectedMode();
        }
    }

    public void OnModeMenuClicked(int clickedIndex)
    {
        if (clickedIndex == selectedModeIndex)
        {
            LaunchSelectedMode();
        }
        else
        {
            selectedModeIndex = clickedIndex;
            if (ArcadeAudioSynthesizer.Instance != null)
                ArcadeAudioSynthesizer.Instance.PlayMenuNavigate();
            if (ArcadeHUD.Instance != null)
                ArcadeHUD.Instance.SetSelectedMode(selectedModeIndex);
        }
    }

    // Pour le pilote de la vidéo attract (DemoPilot)
    public GameState State => currentState;
    public int ExpectedSlot => playerStep < sequence.Count ? sequence[playerStep] : -1;

    public void LaunchMode(GameMode mode)
    {
        if (currentState != GameState.ModeSelect) return;
        selectedModeIndex = System.Array.IndexOf(allModes, mode);
        tutorialPending = false; // la vidéo montre directement le jeu
        LaunchSelectedMode();
    }

    private void LaunchSelectedMode()
    {
        activeMode = allModes[selectedModeIndex];

        if (ArcadeAudioSynthesizer.Instance != null)
            ArcadeAudioSynthesizer.Instance.PlayMenuSelect();

        RefreshAnatidaeHighscores();

        if (ArcadeHUD.Instance != null)
            ArcadeHUD.Instance.HideModeMenu();

        StartCoroutine(StartNewGameRoutine());
    }

    private IEnumerator StartNewGameRoutine()
    {
        currentState = GameState.Countdown;
        sequence.Clear();
        score = 0;
        round = 0;
        comboCount = 1;
        duoScores[0] = 0;
        duoScores[1] = 0;
        currentPlayer = 1;
        pendingSabotages.Clear();

        if (ArcadeHUD.Instance != null)
        {
            ArcadeHUD.Instance.HideGameOver();
            ArcadeHUD.Instance.HideModeMenu();
            if (IsDuo) ArcadeHUD.Instance.SetDuoScores(0, 0, 1);
            else ArcadeHUD.Instance.UpdateScore(0, false);
            ArcadeHUD.Instance.SetRound(1);
            ArcadeHUD.Instance.SetModeBadge(GameModeInfo.GetTitle(activeMode), GameModeInfo.GetColor(activeMode));
            ArcadeHUD.Instance.HideCombo();
            ArcadeHUD.Instance.SetTimerVisible(false);
            ArcadeHUD.Instance.SetControlsHelp(IsDuo);
        }

        if (wheel != null)
        {
            wheel.SetVisible(true);
            wheel.ResetWheelToDefaults();
        }

        if (ArcadeMusicPlayer.Instance != null)
            ArcadeMusicPlayer.Instance.PlayGame(activeMode, 1);

        // 3D : la caméra passe au-dessus de la roue avant le décompte
        if (CameraDirector.Instance != null)
            yield return CameraDirector.Instance.ToGame();

        if (tutorialPending)
        {
            tutorialPending = false;
            yield return TutorialRoutine();
        }

        if (arcadeLink != null)
            arcadeLink.SendGameStart(activeMode);

        // Décompte arcade : 3... 2... 1... GO !
        string[] counts = { "3", "2", "1", "GO !" };
        for (int i = 0; i < counts.Length; i++)
        {
            bool isGo = (i == counts.Length - 1);
            if (ArcadeAudioSynthesizer.Instance != null)
                ArcadeAudioSynthesizer.Instance.PlayCountdown(isGo);
            if (isGo) OnGo?.Invoke();

            if (ArcadeHUD.Instance != null)
                ArcadeHUD.Instance.ShowStatus(counts[i], isGo ? new Color(0.2f, 1f, 0.4f) : Color.white, isGo ? 1.5f : 1.25f);

            if (JuiceController.Instance != null)
                JuiceController.Instance.ShakeCamera(isGo ? 0.2f : 0.08f, 0.15f);

            yield return new WaitForSeconds(0.6f);
        }

        StartCoroutine(NextRoundRoutine());
    }

    /// <summary>
    /// Un nouveau joueur arrive : la prochaine partie commencera par la démonstration
    /// </summary>
    public void RequestTutorial() => tutorialPending = true;

    /// <summary>
    /// Démonstration des règles sur la roue, en trois temps. Un bouton la passe.
    /// </summary>
    private IEnumerator TutorialRoutine()
    {
        int[] demo = { 0, 1, 2 };
        tutorialSkipped = false;
        if (ArcadeHUD.Instance != null) ArcadeHUD.Instance.SetTutorialHelp();

        // L'appui qui a lancé le mode ne doit pas passer la démonstration
        yield return new WaitForSeconds(0.2f);

        yield return TutorialStep("1. OBSERVE", new Color(0.4f, 0.85f, 1f), demo, 0.4f, 0.3f, false);
        if (!tutorialSkipped)
            yield return TutorialStep("2. REPRODUIS AU JOYSTICK", new Color(0.2f, 1f, 0.5f), demo, 0.35f, 0.35f, true);
        if (!tutorialSkipped)
        {
            if (ArcadeHUD.Instance != null) ArcadeHUD.Instance.ShowCombo(3);
            yield return TutorialStep("3. VA VITE : COMBO !", new Color(1f, 0.85f, 0.15f), new[] { 0, 1, 2, 3 }, 0.16f, 0.12f, true);
        }

        if (wheel != null) wheel.ResetWheelToDefaults();
        if (ArcadeHUD.Instance != null)
        {
            ArcadeHUD.Instance.HideCombo();
            ArcadeHUD.Instance.SetControlsHelp(IsDuo);
        }
        if (!tutorialSkipped) yield return new WaitForSeconds(0.4f);
    }

    private bool tutorialSkipped;

    private IEnumerator TutorialStep(string text, Color color, int[] slots, float light, float gap, bool asPlayer)
    {
        if (ArcadeHUD.Instance != null) ArcadeHUD.Instance.ShowStatus(text, color);
        yield return WaitOrSkip(0.7f);

        foreach (int slot in slots)
        {
            if (tutorialSkipped) yield break;
            StartCoroutine(wheel.HighlightSlot(slot, light, !asPlayer));
            if (asPlayer)
            {
                if (ArcadeAudioSynthesizer.Instance != null) ArcadeAudioSynthesizer.Instance.PlayPlayerNote(slot);
                if (JuiceController.Instance != null) JuiceController.Instance.SpawnBurst(wheel.GetSlotWorldCenter(slot), wheel.GetSlotColor(slot));
            }
            yield return WaitOrSkip(light + gap);
        }
        yield return WaitOrSkip(0.5f);
    }

    private IEnumerator WaitOrSkip(float duration)
    {
        for (float t = 0f; t < duration && !tutorialSkipped; t += Time.deltaTime)
        {
            if (inputReader != null && (inputReader.IsStartButtonPressed() || inputReader.IsActionButtonPressed()))
                tutorialSkipped = true;
            yield return null;
        }
    }

    private IEnumerator NextRoundRoutine()
    {
        round++;
        playerStep = 0;
        currentState = GameState.ComputerTurn;
        sabotagedThisRound = false;
        sabotageTimerFactor = 1f;
        pendingObstruction = null;

        // Duo : le joueur qui commence alterne à chaque manche pour l'équité
        firstPlayerOfRound = (round % 2 == 1) ? 1 : 2;
        currentPlayer = firstPlayerOfRound;

        if (ArcadeHUD.Instance != null)
        {
            ArcadeHUD.Instance.SetRound(round);
            ArcadeHUD.Instance.SetModeBadge(GameModeInfo.GetTitle(activeMode), GameModeInfo.GetColor(activeMode));
            ArcadeHUD.Instance.ShowStatus("OBSERVEZ BIEN !", new Color(0.4f, 0.85f, 1f));
            ArcadeHUD.Instance.SetTimerVisible(false);
        }

        if (arcadeLink != null)
            arcadeLink.SendRound(round, IsDuo ? Mathf.Max(duoScores[0], duoScores[1]) : score, currentPlayer);

        if (WheelChassis.Instance != null)
            WheelChassis.Instance.SetPhaseObserve();

        // La musique suit les manches et s'efface pour laisser entendre la séquence
        if (ArcadeMusicPlayer.Instance != null)
        {
            ArcadeMusicPlayer.Instance.PlayGame(activeMode, round);
            ArcadeMusicPlayer.Instance.SetDucked(true);
        }

        // Ajout d'une nouvelle couleur à la séquence (0 à 3)
        sequence.Add(Random.Range(0, 4));

        yield return new WaitForSeconds(0.4f);

        // 1. Démonstration de la séquence par l'ordinateur
        // Vitesse calibrée selon le mode actif
        float highlightDuration;
        float intervalDuration;

        if (activeMode == GameMode.TurboBPM)
        {
            // Mode Turbo : tempo ultra rapide dès le départ !
            highlightDuration = Mathf.Max(0.09f, 0.18f - (round * 0.008f));
            intervalDuration = Mathf.Max(0.05f, 0.10f - (round * 0.005f));
        }
        else
        {
            // Mode normal : accélération progressive
            highlightDuration = Mathf.Max(0.12f, 0.35f - (round * 0.012f));
            intervalDuration = Mathf.Max(0.08f, 0.18f - (round * 0.008f));
        }

        for (int i = 0; i < sequence.Count; i++)
        {
            yield return wheel.HighlightSlot(sequence[i], highlightDuration, true);
            yield return new WaitForSeconds(intervalDuration);
        }

        yield return new WaitForSeconds(0.2f);

        // 2. Application du Modificateur de Manche (+ sabotage éventuel des spectateurs)
        yield return ApplyActiveTwistRoutine();

        // 3. Tour du Joueur
        BeginPlayerTurn();
    }

    /// <summary>
    /// Démarre le chrono et donne la main au joueur courant
    /// </summary>
    private void BeginPlayerTurn()
    {
        currentState = GameState.PlayerTurn;
        playerStep = 0;
        lastStepTime = Time.time;

        // Le joueur a la main : la musique revient, avec sa couche la plus entraînante
        if (ArcadeMusicPlayer.Instance != null)
        {
            ArcadeMusicPlayer.Instance.SetDucked(false);
            ArcadeMusicPlayer.Instance.SetPlayerTurn(true);
        }

        // Duo : chaque joueur repart de zéro combo (en solo le combo persiste entre manches)
        if (IsDuo) comboCount = 1;

        // Calcul du chrono alloué
        if (activeMode == GameMode.TurboBPM)
        {
            // Chrono très serré en mode Turbo
            turnTimeLimit = Mathf.Max(2.0f, 3.2f + (sequence.Count * 0.45f) - (round * 0.08f));
        }
        else
        {
            turnTimeLimit = Mathf.Max(3.0f, 4.5f + (sequence.Count * 0.75f) - (round * 0.08f));
        }

        // Sabotage TURBO : chrono amputé
        turnTimeLimit *= sabotageTimerFactor;

        remainingTime = turnTimeLimit;
        lastTickSecond = Mathf.Ceil(remainingTime);

        if (ArcadeHUD.Instance != null)
        {
            if (IsDuo)
            {
                Color playerColor = PlayerColor(currentPlayer);
                ArcadeHUD.Instance.ShowStatus($"JOUEUR {currentPlayer} : À VOUS !", playerColor);
                ArcadeHUD.Instance.SetDuoScores(duoScores[0], duoScores[1], currentPlayer);
            }
            else
            {
                ArcadeHUD.Instance.ShowStatus("À VOUS !", new Color(0.2f, 1f, 0.5f));
            }
            ArcadeHUD.Instance.SetTimerVisible(true);
            ArcadeHUD.Instance.SetTimerProgress(1.0f);
        }

        if (WheelChassis.Instance != null)
            WheelChassis.Instance.SetPhasePlayerTurn();

        // Sabotage BLACKOUT : l'écran s'éteint alors que le chrono tourne déjà
        // (même principe pour la tache de café et le passage du canard)
        if (pendingObstruction != null)
        {
            ApplyObstruction(pendingObstruction);
            pendingObstruction = null;
        }
    }

    /// <summary>
    /// Force d'un malus (1 = le plus cher) d'après son coût en énergie sur le site : plus il coûte, plus il gêne.
    /// shortcut: copie des coûts de Web/server/sabotage.js (café 35, canard 45, blackout 50) ; à envoyer dans le
    /// message de sabotage si les coûts deviennent variables
    /// </summary>
    private static float ObstructionStrength(string kind) =>
        (kind == "coffee" ? 35f : kind == "duck" ? 45f : 50f) / 50f;

    private void ApplyObstruction(string kind)
    {
        float strength = ObstructionStrength(kind);
        if (kind == "coffee")
        {
            if (JuiceController.Instance != null)
                JuiceController.Instance.CoffeeSplash(3.6f * strength, strength);
            if (ArcadeAudioSynthesizer.Instance != null)
                ArcadeAudioSynthesizer.Instance.PlaySplash();
            return;
        }

        // En 2D il n'y a pas de canard : blackout à la place
        if (kind == "duck" && DuckActor.Instance != null)
        {
            DuckActor.Instance.Cross(3.2f * strength, strength);
            if (ArcadeAudioSynthesizer.Instance != null)
                ArcadeAudioSynthesizer.Instance.PlayQuack();
            return;
        }

        float duration = 2f * strength;
        if (JuiceController.Instance != null)
            JuiceController.Instance.Blackout(duration);
        if (ArcadeAudioSynthesizer.Instance != null)
            ArcadeAudioSynthesizer.Instance.PlayBlackout();
        OnBlackout?.Invoke(duration);
    }

    private IEnumerator ApplyActiveTwistRoutine()
    {
        bool shouldRotate = false;
        bool shouldSwap = false;

        switch (activeMode)
        {
            case GameMode.ArcadeEvolution:
                // Progression par paliers
                if (round >= rotateUnlockRound && round < swapUnlockRound) shouldRotate = true;
                else if (round >= swapUnlockRound && round < chaosUnlockRound) shouldSwap = true;
                else if (round >= chaosUnlockRound) { shouldRotate = true; shouldSwap = true; }
                break;

            case GameMode.ContinuousRotate:
                // Modificateur continu : Rotation à CHAQUE manche !
                shouldRotate = true;
                break;

            case GameMode.ContinuousSwap:
                // Modificateur continu : Permutation à CHAQUE manche !
                shouldSwap = true;
                break;

            case GameMode.TurboBPM:
                // En mode turbo, rotation légère à partir du round 5
                if (round >= 5) shouldRotate = true;
                break;

            case GameMode.PureClassic:
            case GameMode.ClassicDuo:
                // Puriste : aucun twist
                break;
        }

        if (shouldRotate || shouldSwap)
        {
            currentState = GameState.TwistPhase;

            if (shouldRotate)
            {
                if (ArcadeHUD.Instance != null)
                    ArcadeHUD.Instance.ShowStatus("[ ROTATION ! ]", new Color(1f, 0.6f, 0.1f));

                if (WheelChassis.Instance != null)
                    WheelChassis.Instance.SetPhaseTwist("ROTATION");

                yield return RotateRandomly(0.38f);
                yield return new WaitForSeconds(0.18f);
            }

            if (shouldSwap)
            {
                if (ArcadeHUD.Instance != null)
                    ArcadeHUD.Instance.ShowStatus("[ PERMUTATION ! ]", new Color(1f, 0.2f, 0.8f));

                if (WheelChassis.Instance != null)
                    WheelChassis.Instance.SetPhaseTwist("SWAP");

                yield return SwapRandomly(0.35f);
                yield return new WaitForSeconds(0.18f);
            }
        }

        yield return ApplySabotageRoutine();
    }

    private IEnumerator RotateRandomly(float duration)
    {
        float[] angles = { 90f, -90f, 180f };
        float pickedAngle = angles[Random.Range(0, angles.Length)];
        yield return wheel.RotateWheel(pickedAngle, duration);
    }

    private IEnumerator SwapRandomly(float duration)
    {
        int a = Random.Range(0, 4);
        int b = (a + Random.Range(1, 4)) % 4;
        yield return wheel.SwapTwoSlots(a, b, duration);
    }

    #region Sabotages des spectateurs

    private void HandleSabotageReceived(string kind, string by)
    {
        if (!SabotageAllowed) return;
        if (currentState == GameState.ModeSelect || currentState == GameState.GameOver) return;
        if (pendingSabotages.Count >= maxPendingSabotages) return;

        pendingSabotages.Enqueue(new PendingSabotage { kind = kind, by = by });
    }

    /// <summary>
    /// Applique au maximum un sabotage par manche, juste avant le tour du joueur
    /// </summary>
    private IEnumerator ApplySabotageRoutine()
    {
        if (!SabotageAllowed || pendingSabotages.Count == 0) yield break;

        PendingSabotage sabotage = pendingSabotages.Dequeue();
        currentState = GameState.TwistPhase;
        sabotagedThisRound = true;

        Color sabotageColor = new Color(1f, 0.12f, 0.63f);

        if (ArcadeHUD.Instance != null)
            ArcadeHUD.Instance.ShowStatus($"SABOTAGE DE {sabotage.by.ToUpper()} !", sabotageColor, 1.1f);

        if (WheelChassis.Instance != null)
            WheelChassis.Instance.SetPhaseTwist("SABOTAGE");

        if (JuiceController.Instance != null)
        {
            JuiceController.Instance.FlashScreen(sabotageColor, 0.25f, 0.35f);
            JuiceController.Instance.ShakeCamera(0.15f, 0.2f);
            JuiceController.Instance.ImpactSabotage();
        }

        if (ArcadeAudioSynthesizer.Instance != null)
            ArcadeAudioSynthesizer.Instance.PlaySabotageAlarm();

        yield return new WaitForSeconds(0.5f);

        switch (sabotage.kind)
        {
            case "rotate":
                yield return RotateRandomly(0.32f);
                break;

            case "swap":
                yield return SwapRandomly(0.3f);
                break;

            case "speed":
                sabotageTimerFactor = turboSabotageTimerFactor;
                if (ArcadeAudioSynthesizer.Instance != null)
                    ArcadeAudioSynthesizer.Instance.PlayTurboSabotage();
                if (ArcadeHUD.Instance != null)
                    ArcadeHUD.Instance.ShowStatus("TURBO : CHRONO RÉDUIT !", new Color(1f, 0.75f, 0.1f));
                yield return new WaitForSeconds(0.35f);
                break;

            case "blackout":
            case "coffee":
            case "duck":
                pendingObstruction = sabotage.kind;
                string warning = sabotage.kind == "coffee" ? "ATTENTION AU CAFÉ !"
                    : sabotage.kind == "duck" && DuckActor.Instance != null ? "COIN COIN !" : "BLACKOUT IMMINENT !";
                if (ArcadeHUD.Instance != null)
                    ArcadeHUD.Instance.ShowStatus(warning, new Color(0.6f, 0.8f, 1f));
                yield return new WaitForSeconds(0.35f);
                break;
        }

        if (arcadeLink != null)
            arcadeLink.SendSabotageApplied(sabotage.kind, sabotage.by);

        yield return new WaitForSeconds(0.18f);
    }

    #endregion

    private void HandlePlayerTurnTimer()
    {
        remainingTime -= Time.deltaTime;
        float progress = Mathf.Clamp01(remainingTime / turnTimeLimit);

        if (ArcadeHUD.Instance != null)
        {
            ArcadeHUD.Instance.SetTimerProgress(progress);
        }

        if (WheelChassis.Instance != null)
        {
            WheelChassis.Instance.SetTimerProgress(progress, remainingTime <= 2.0f);
        }

        // Ticks sonores d'alerte pour les 3 dernières secondes
        float currentSecond = Mathf.Ceil(remainingTime);
        if (remainingTime <= 3.0f && currentSecond != lastTickSecond && remainingTime > 0f)
        {
            lastTickSecond = currentSecond;
            float pitch = 1.0f + (3.0f - remainingTime) * 0.3f;
            if (ArcadeAudioSynthesizer.Instance != null)
                ArcadeAudioSynthesizer.Instance.PlayTick(pitch);

            if (JuiceController.Instance != null)
                JuiceController.Instance.ShakeCamera(0.08f, 0.08f);
        }

        if (remainingTime <= 0f)
        {
            TriggerFailure("TEMPS ÉCOULÉ !");
        }
    }

    private void HandlePlayerInput()
    {
        if (inputReader == null || wheel == null) return;

        // En Duo, seul le joystick du joueur dont c'est le tour est lu
        int stickDir = inputReader.ReadStickDirection(IsDuo ? currentPlayer : 1, IsDuo);
        if (stickDir == -1) return;

        // Récupère le slot qui est PHYSIQUEMENT dans cette direction à l'écran
        int targetSlot = wheel.GetSlotIndexAtPhysicalDirection(stickDir);

        // Illumination du quadrant physique + gerbe d'étincelles
        StartCoroutine(wheel.HighlightSlot(targetSlot, 0.16f, false));
        if (ArcadeAudioSynthesizer.Instance != null)
            ArcadeAudioSynthesizer.Instance.PlayPlayerNote(targetSlot);
        if (JuiceController.Instance != null)
            JuiceController.Instance.SpawnBurst(wheel.GetSlotWorldCenter(targetSlot), wheel.GetSlotColor(targetSlot));

        // Vérification de la couleur attendue dans la séquence
        if (targetSlot == sequence[playerStep])
        {
            float reactionSpeed = Time.time - lastStepTime;
            lastStepTime = Time.time;

            if (reactionSpeed < 0.45f)
            {
                comboCount++;
                if (ArcadeAudioSynthesizer.Instance != null && comboCount > 1)
                    ArcadeAudioSynthesizer.Instance.PlayComboBonus(comboCount);
                if (ArcadeHUD.Instance != null)
                    ArcadeHUD.Instance.ShowCombo(comboCount);
            }

            int notePoints = 50 * comboCount;
            if (activeMode == GameMode.TurboBPM) notePoints = (int)(notePoints * 1.5f);

            AddPoints(notePoints);

            playerStep++;

            // Séquence complète pour ce joueur
            if (playerStep >= sequence.Count)
            {
                bool secondPlayerStillToPlay = IsDuo && currentPlayer == firstPlayerOfRound;
                if (secondPlayerStillToPlay)
                {
                    currentState = GameState.RoundSuccess;
                    StartCoroutine(DuoSwitchPlayerRoutine());
                }
                else
                {
                    currentState = GameState.RoundSuccess;
                    StartCoroutine(RoundSuccessRoutine());
                }
            }
        }
        else
        {
            TriggerFailure("ERREUR !");
        }
    }

    private void AddPoints(int points)
    {
        if (IsDuo)
        {
            duoScores[currentPlayer - 1] += points;
            if (ArcadeHUD.Instance != null)
                ArcadeHUD.Instance.SetDuoScores(duoScores[0], duoScores[1], currentPlayer);
        }
        else
        {
            score += points;
            if (ArcadeHUD.Instance != null)
                ArcadeHUD.Instance.UpdateScore(score);
        }
    }

    private void TriggerFailure(string reason)
    {
        if (currentState == GameState.GameOver) return;
        currentState = GameState.GameOver;
        gameOverInputReady = false;
        OnError?.Invoke();
        if (JuiceController.Instance != null) JuiceController.Instance.ClearSplash();
        StartCoroutine(GameOverRoutine(reason));
    }

    /// <summary>
    /// Duo : le premier joueur a réussi, on passe la main au second sur la même séquence
    /// </summary>
    private IEnumerator DuoSwitchPlayerRoutine()
    {
        if (ArcadeMusicPlayer.Instance != null)
            ArcadeMusicPlayer.Instance.SetPlayerTurn(false);

        if (ArcadeHUD.Instance != null)
        {
            ArcadeHUD.Instance.SetTimerVisible(false);
            ArcadeHUD.Instance.HideCombo();
            ArcadeHUD.Instance.ShowStatus($"BIEN JOUÉ J{currentPlayer} !", new Color(0.2f, 1f, 0.4f), 1.2f);
        }

        if (ArcadeAudioSynthesizer.Instance != null)
            ArcadeAudioSynthesizer.Instance.PlayDuoSwitch();

        if (JuiceController.Instance != null)
            JuiceController.Instance.PunchWheelScale(wheel != null ? wheel.transform : null, 1.08f, 0.15f);

        yield return new WaitForSeconds(0.7f);

        currentPlayer = currentPlayer == 1 ? 2 : 1;

        if (arcadeLink != null)
            arcadeLink.SendRound(round, Mathf.Max(duoScores[0], duoScores[1]), currentPlayer);

        BeginPlayerTurn();
    }

    private IEnumerator RoundSuccessRoutine()
    {
        OnRoundSuccess?.Invoke();
        if (JuiceController.Instance != null) JuiceController.Instance.ClearSplash();

        if (ArcadeMusicPlayer.Instance != null)
            ArcadeMusicPlayer.Instance.SetPlayerTurn(false);

        if (ArcadeHUD.Instance != null)
        {
            ArcadeHUD.Instance.ShowStatus("PARFAIT !", new Color(0.2f, 1f, 0.4f), 1.4f);
            ArcadeHUD.Instance.SetTimerVisible(false);
        }

        if (WheelChassis.Instance != null)
            WheelChassis.Instance.SetPhaseSuccess();

        int roundBonus = sequence.Count * 150 * comboCount;
        if (activeMode == GameMode.TurboBPM) roundBonus = (int)(roundBonus * 1.5f);

        if (IsDuo)
        {
            // Les deux joueurs ont survécu à la manche : bonus pour chacun
            duoScores[0] += sequence.Count * 150;
            duoScores[1] += sequence.Count * 150;
            if (ArcadeHUD.Instance != null)
                ArcadeHUD.Instance.SetDuoScores(duoScores[0], duoScores[1], currentPlayer);
        }
        else
        {
            score += roundBonus;

            // Bonus de survie : donne envie au joueur d'être saboté
            if (sabotagedThisRound)
            {
                int survivalBonus = sequence.Count * sabotageSurvivalBonusPerNote;
                score += survivalBonus;
                if (ArcadeHUD.Instance != null)
                    ArcadeHUD.Instance.ShowStatus($"SABOTAGE SURVÉCU ! +{survivalBonus}", new Color(1f, 0.85f, 0.1f), 1.3f);
            }

            if (ArcadeHUD.Instance != null)
                ArcadeHUD.Instance.UpdateScore(score);
        }

        if (arcadeLink != null)
            arcadeLink.SendRound(round, IsDuo ? Mathf.Max(duoScores[0], duoScores[1]) : score, currentPlayer);

        if (ArcadeAudioSynthesizer.Instance != null)
            ArcadeAudioSynthesizer.Instance.PlayRoundClear(comboCount);

        if (JuiceController.Instance != null)
        {
            JuiceController.Instance.FlashScreen(new Color(0.1f, 1f, 0.8f), 0.22f, 0.35f);
            JuiceController.Instance.PunchWheelScale(wheel != null ? wheel.transform : null, 1.15f, 0.2f);
            JuiceController.Instance.ImpactSuccess();
        }

        yield return new WaitForSeconds(0.85f);
        StartCoroutine(NextRoundRoutine());
    }

    private IEnumerator GameOverRoutine(string failReason)
    {
        // Duo : le joueur qui vient d'échouer perd, l'autre gagne avec son score
        int duoWinner = currentPlayer == 1 ? 2 : 1;
        if (IsDuo)
            score = duoScores[duoWinner - 1];

        if (JuiceController.Instance != null)
        {
            JuiceController.Instance.Hitstop(0.09f);
            JuiceController.Instance.ShakeCamera(0.45f, 0.45f);
            JuiceController.Instance.FlashScreen(new Color(1f, 0.05f, 0.15f), 0.4f, 0.55f);
            JuiceController.Instance.ImpactError();
        }

        if (WheelChassis.Instance != null)
            WheelChassis.Instance.SetPhaseGameOver();

        if (ArcadeAudioSynthesizer.Instance != null)
            ArcadeAudioSynthesizer.Instance.PlayErrorBuzzer();

        if (ArcadeMusicPlayer.Instance != null)
            ArcadeMusicPlayer.Instance.Stop();

        if (ArcadeHUD.Instance != null)
        {
            string message = IsDuo ? $"J{currentPlayer} : {failReason}" : failReason;
            ArcadeHUD.Instance.ShowStatus(message, new Color(1f, 0.1f, 0.2f), 1.5f);
            ArcadeHUD.Instance.SetTimerVisible(false);
            ArcadeHUD.Instance.HideCombo();
        }

        if (arcadeLink != null)
            arcadeLink.SendGameOver(score, IsDuo ? $"J{currentPlayer} {failReason}" : failReason);

        if (wheel != null)
            yield return wheel.FlashAllSlotsRoutine(new Color(0.9f, 0.05f, 0.1f), 3, 0.1f);

        yield return new WaitForSeconds(0.4f);

        // 1. Comparaison au record du mode, le même que sur le site et la borne
        int previousBest = ScoreBoard.Instance != null ? ScoreBoard.Instance.GetRecord(activeMode).score : 0;
        bool isNewRecord = score > previousBest;

        if (ArcadeAudioSynthesizer.Instance != null)
        {
            if (isNewRecord) ArcadeAudioSynthesizer.Instance.PlayNewRecord();
            else ArcadeAudioSynthesizer.Instance.PlayGameOver();
        }

        if (ArcadeHUD.Instance != null)
        {
            if (IsDuo)
                ArcadeHUD.Instance.ShowDuoGameOver(duoWinner, duoScores[0], duoScores[1], round, isNewRecord);
            else
                ArcadeHUD.Instance.ShowGameOver(score, Mathf.Max(score, previousBest), isNewRecord, GameModeInfo.GetTitle(activeMode), round);
        }

        yield return new WaitForSeconds(1.2f);

        // 2. Intégration Highscores de la borne Anatidae sous le slug spécifique à ce mode
        // Réinitialisé pour savoir si ce joueur a bien saisi un nom, et ne pas reprendre celui du précédent
        Anatidae.HighscoreManager.PlayerName = null;

        if (Anatidae.HighscoreManager.Instance != null)
        {
            if (Anatidae.HighscoreManager.IsHighscore(score))
            {
                Anatidae.HighscoreManager.ShowHighscoreInput(score);
            }
            else
            {
                Anatidae.HighscoreManager.ShowHighscores();
            }
        }

        // 3. Envoi du score au site compagnon, une fois le nom saisi
        yield return SendScoreAfterNameEntry(score, activeMode);

        // 4. Courte pause : l'appui qui valide le nom ne doit pas relancer une partie
        yield return new WaitForSeconds(0.5f);
        gameOverInputReady = true;
    }

    /// <summary>
    /// Attend la fin de la saisie du nom Anatidae pour envoyer le score avec le bon pseudo
    /// </summary>
    private IEnumerator SendScoreAfterNameEntry(int finalScore, GameMode mode)
    {
        float waited = 0f;
        while (Anatidae.HighscoreManager.IsHighscoreInputScreenShown && waited < 90f)
        {
            waited += Time.unscaledDeltaTime;
            yield return null;
        }

        string playerTag = string.IsNullOrEmpty(Anatidae.HighscoreManager.PlayerName) ? "???" : Anatidae.HighscoreManager.PlayerName;

        // Une partie à zéro point n'a pas sa place au classement
        if (finalScore <= 0) yield break;

        if (ScoreBoard.Instance != null)
            ScoreBoard.Instance.ReportScore(mode, finalScore, playerTag);

        if (scoreSender != null)
        {
            scoreSender.SendScore(playerTag, finalScore, mode, () =>
            {
                if (ScoreBoard.Instance != null) ScoreBoard.Instance.Refresh();
            });
        }
    }
}
