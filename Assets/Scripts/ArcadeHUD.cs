using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Interface HUD Cyber-Arcade Synthwave 100% Canvas UGUI & TextMeshPro.
/// - Menus et carrousel de sélection des modes en plein écran
/// - Bandeau supérieur en-jeu (Score roll-up, Round, Badge de mode, Record)
/// - Bannière d'annonces centrale avec punch & fade
/// - Badge de combo dynamique avec rebond élastique
/// - Écran Game Over vitré néon coordonné avec le système de highscores Anatidae
/// - Bandeau d'aide des touches de la borne d'arcade et PC
/// </summary>
public class ArcadeHUD : MonoBehaviour
{
    public static ArcadeHUD Instance { get; private set; }

    [Header("Panneaux Principaux (Canvas UGUI)")]
    public Canvas hudCanvas;
    public GameObject modeMenuPanel;
    public GameObject inGameHUDPanel;
    public GameObject gameOverPanel;

    [Header("Éléments du Menu de Sélection")]
    public TMP_Text menuTitleText;
    public TMP_Text modeTitleText;
    public TMP_Text modeTagText;
    public TMP_Text modeDescriptionText;
    public TMP_Text modeHighscoreText;
    public Image modeCardBorder;
    public TMP_Text menuStartPromptText;

    [Header("Éléments du HUD En-Jeu")]
    public TMP_Text scoreText;
    public TMP_Text bestScoreText;
    public TMP_Text roundText;
    public TMP_Text modeBadgeText;
    public Image modeBadgeBackground;
    public TMP_Text statusBannerText;
    public TMP_Text comboBadgeText;
    public Image timerBarFill;
    public GameObject timerBarContainer;
    public TMP_Text controlsHelpText;

    [Header("Éléments de l'Écran Game Over")]
    public TMP_Text gameOverTitleText;
    public TMP_Text gameOverSubtitleText;
    public TMP_Text gameOverFinalScoreText;
    public TMP_Text gameOverRecordBadgeText;
    public Image gameOverCardBorder;
    public TMP_Text gameOverPromptText;

    [Header("Thème Néon")]
    public bool useNeonTheme = true;
    [Tooltip("Agrandissement global de l'interface (lisibilité sur la borne)")]
    public float uiScale = 1.35f;
    // Thème et mise en page déjà enregistrés dans la scène : ne pas les réappliquer (l'agrandissement se cumulerait)
    [SerializeField, HideInInspector] private bool neonApplied;

    // Aides affichées : uniquement les commandes de la borne (le clavier reste actif pour les tests)
    private const string HelpSolo = "JOYSTICK : JOUER   •   MAINTENIR LE BOUTON BLANC : QUITTER";
    private const string HelpDuo = "J1 ET J2 : CHACUN SON JOYSTICK, À TOUR DE RÔLE   •   BOUTON BLANC : QUITTER";
    private const string HelpTutorial = "START OU BOUTON 1 : PASSER LA DÉMONSTRATION";
    private const string HelpNav = "JOYSTICK : CHANGER DE MODE";
    private const string HelpStart = "START OU BOUTON 1 : JOUER";
    private const string HelpReplay = "START / BOUTON 1 : REJOUER   •   BOUTON 2 : MENU DES MODES";

    // Animations néon
    private Coroutine cardSlideCoroutine;
    private Coroutine scoreFlashCoroutine;
    private Coroutine glitchCoroutine;
    private Vector2 modeCardBasePos;
    private Vector2 gameOverCardBasePos;
    private bool cardPositionsCached;
    private Color scoreBaseColor = Color.white;
    private float statusBannerBaseScale = 1f;
    private ModePreview modePreview;

    // Métadonnées du menu des modes
    private string[] cachedModeTitles;
    private string[] cachedModeTags;
    private string[] cachedModeDescriptions;
    private int[] cachedModeHighscores;
    private string[] cachedModeHolders;
    private Color[] cachedModeColors;
    private int currentSelectedMode = 0;

    // État du jeu
    private int displayedScore = 0;
    private int targetScore = 0;
    private bool isGameOverActive = false;
    private Coroutine scoreRollCoroutine;
    private Coroutine statusBannerCoroutine;
    private Coroutine comboPulseCoroutine;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else if (Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        EnsureCanvasSetup();
    }

    private void Update()
    {
        // Masquer le panneau Game Over si la saisie de nom d'Anatidae est affichée
        if (gameOverPanel != null && isGameOverActive)
        {
            bool anatidaeInputActive = Anatidae.HighscoreManager.IsHighscoreInputScreenShown;
            if (gameOverPanel.activeSelf == anatidaeInputActive)
            {
                gameOverPanel.SetActive(!anatidaeInputActive);
            }
        }
    }

    #region Configuration du Menu de Sélection des Modes

    public void SetupModeMenu(string[] titles, string[] tags, string[] descriptions, int[] highscores, string[] holders, Color[] colors, int initialIndex)
    {
        cachedModeTitles = titles;
        cachedModeTags = tags;
        cachedModeDescriptions = descriptions;
        cachedModeHighscores = highscores;
        cachedModeHolders = holders;
        cachedModeColors = colors;
        currentSelectedMode = initialIndex;

        if (modeMenuPanel != null) modeMenuPanel.SetActive(true);
        if (inGameHUDPanel != null) inGameHUDPanel.SetActive(false);
        if (gameOverPanel != null) gameOverPanel.SetActive(false);

        RefreshModeCard();
    }

    /// <summary>
    /// Met à jour les records du menu sans relancer l'animation de la carte
    /// </summary>
    public void SetModeRecords(int[] highscores, string[] holders)
    {
        cachedModeHighscores = highscores;
        cachedModeHolders = holders;
        RefreshModeRecord();
    }

    private void RefreshModeRecord()
    {
        if (modeHighscoreText == null || cachedModeHighscores == null) return;
        int idx = Mathf.Clamp(currentSelectedMode, 0, cachedModeHighscores.Length - 1);

        string holder = cachedModeHolders != null ? cachedModeHolders[idx] : "";
        modeHighscoreText.text = cachedModeHighscores[idx] < 0 ? "MODE À DEUX : SANS SCORE" // Duo
            : string.IsNullOrEmpty(holder)
            ? $"RECORD DU MODE : {cachedModeHighscores[idx]:D6} PTS"
            : $"RECORD : {cachedModeHighscores[idx]:D6} PTS PAR {holder}";
        modeHighscoreText.color = new Color(1f, 0.85f, 0.2f);
    }

    public void SetSelectedMode(int modeIndex)
    {
        int count = cachedModeTitles != null ? cachedModeTitles.Length : 0;
        int direction = 0;
        if (count > 1 && modeIndex != currentSelectedMode)
            direction = (modeIndex == (currentSelectedMode + 1) % count) ? 1 : -1;

        currentSelectedMode = modeIndex;
        RefreshModeCard();

        if (useNeonTheme && direction != 0 && modeCardBorder != null)
        {
            if (cardSlideCoroutine != null) StopCoroutine(cardSlideCoroutine);
            cardSlideCoroutine = StartCoroutine(CardSlideRoutine(direction));
        }
    }

    /// <summary>
    /// La carte du mode arrive par le côté avec un léger rebond
    /// </summary>
    private IEnumerator CardSlideRoutine(int direction)
    {
        RectTransform card = modeCardBorder.rectTransform.parent as RectTransform;
        if (card == null) yield break;
        CacheCardPositions();

        const float duration = 0.28f;
        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            float k = t / duration;
            // Ease-out-back : dépasse légèrement puis revient
            float back = 1f + 2.2f * Mathf.Pow(k - 1f, 3f) + 1.2f * Mathf.Pow(k - 1f, 2f);
            card.anchoredPosition = modeCardBasePos + new Vector2(direction * 90f * (1f - back), 0f);
            yield return null;
        }
        card.anchoredPosition = modeCardBasePos;
    }

    private void CacheCardPositions()
    {
        if (cardPositionsCached) return;
        if (modeCardBorder != null && modeCardBorder.rectTransform.parent is RectTransform mc)
            modeCardBasePos = mc.anchoredPosition;
        if (gameOverCardBorder != null && gameOverCardBorder.rectTransform.parent is RectTransform gc)
            gameOverCardBasePos = gc.anchoredPosition;
        cardPositionsCached = true;
    }

    public void HideModeMenu()
    {
        if (modeMenuPanel != null) modeMenuPanel.SetActive(false);
        if (inGameHUDPanel != null) inGameHUDPanel.SetActive(true);
    }

    private void RefreshModeCard()
    {
        if (cachedModeTitles == null || cachedModeTitles.Length == 0) return;
        int idx = Mathf.Clamp(currentSelectedMode, 0, cachedModeTitles.Length - 1);

        Color col = (cachedModeColors != null && idx < cachedModeColors.Length) ? cachedModeColors[idx] : Color.cyan;

        if (modeTitleText != null)
        {
            modeTitleText.text = cachedModeTitles[idx];
            modeTitleText.color = col;
        }

        if (modeTagText != null && cachedModeTags != null)
        {
            modeTagText.text = cachedModeTags[idx];
            modeTagText.color = col;
        }

        if (modeDescriptionText != null && cachedModeDescriptions != null)
        {
            modeDescriptionText.text = cachedModeDescriptions[idx];
        }

        RefreshModeRecord();

        if (modeCardBorder != null)
        {
            modeCardBorder.color = col;
        }

        if (modePreview != null)
        {
            modePreview.ShowMode((GameMode)idx);
        }
    }

    #endregion

    #region HUD En-Jeu

    public void UpdateScore(int newTargetScore, bool animate = true)
    {
        targetScore = newTargetScore;

        if (!animate)
        {
            displayedScore = targetScore;
            ApplyScoreText(displayedScore);
            return;
        }

        if (scoreRollCoroutine != null) StopCoroutine(scoreRollCoroutine);
        scoreRollCoroutine = StartCoroutine(ScoreRollRoutine());
    }

    private IEnumerator ScoreRollRoutine()
    {
        int start = displayedScore;
        float duration = 0.35f;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / duration;
            // Interpolation cubique fluide
            float ease = 1f - Mathf.Pow(1f - t, 3f);
            displayedScore = Mathf.RoundToInt(Mathf.Lerp(start, targetScore, ease));
            ApplyScoreText(displayedScore);
            yield return null;
        }

        displayedScore = targetScore;
        ApplyScoreText(displayedScore);
    }

    private void ApplyScoreText(int scoreVal)
    {
        if (scoreText != null)
        {
            scoreText.enableAutoSizing = true;
            scoreText.text = $"SCORE : {scoreVal:D6}";
        }
    }

    /// <summary>
    /// Mode Duo (sans score) : J1 et J2, le joueur actif en surbrillance dans sa couleur
    /// </summary>
    public void SetDuoTurn(int activePlayer)
    {
        if (scoreRollCoroutine != null)
        {
            StopCoroutine(scoreRollCoroutine);
            scoreRollCoroutine = null;
        }

        if (scoreText != null)
        {
            // Deux scores sur une seule ligne : taille fixe, plus petite qu'en solo
            scoreText.enableAutoSizing = false;
            scoreText.textWrappingMode = TextWrappingModes.NoWrap;
            scoreText.fontSize = 24f;
            string c1 = ColorUtility.ToHtmlStringRGB(GameManager.PlayerColor(1));
            string c2 = ColorUtility.ToHtmlStringRGB(GameManager.PlayerColor(2));
            string p1 = "JOUEUR 1";
            string p2 = "JOUEUR 2";
            scoreText.text = activePlayer == 1
                ? $"<color=#{c1}>> {p1}</color>   <alpha=#88>{p2}"
                : $"<alpha=#88>{p1}<alpha=#FF>   <color=#{c2}>> {p2}</color>";
        }
    }

    public void SetRound(int roundNumber)
    {
        if (roundText != null)
        {
            roundText.text = $"ROUND {roundNumber:D2}";
        }
    }

    public void SetModeBadge(string modeTitle, Color modeColor)
    {
        if (modeBadgeText != null)
        {
            modeBadgeText.text = modeTitle.ToUpper();
            modeBadgeText.color = modeColor;
        }

        if (modeBadgeBackground != null)
        {
            // En néon le badge est un liseré : couleur pleine
            modeBadgeBackground.color = new Color(modeColor.r, modeColor.g, modeColor.b, useNeonTheme ? 0.95f : 0.2f);
        }
    }

    public void SetBestScore(int bestScore)
    {
        if (bestScoreText != null)
        {
            bestScoreText.text = $"RECORD : {bestScore:D6}";
        }
    }

    public void ShowStatus(string message, Color color, float scale = 1.0f)
    {
        if (statusBannerText == null) return;

        if (statusBannerCoroutine != null) StopCoroutine(statusBannerCoroutine);
        statusBannerCoroutine = StartCoroutine(StatusBannerRoutine(message, color, scale));
    }

    private IEnumerator StatusBannerRoutine(string message, Color color, float targetScale)
    {
        statusBannerText.gameObject.SetActive(true);
        statusBannerText.text = message;
        statusBannerText.color = color;

        Transform t = statusBannerText.transform;
        Vector3 baseScale = Vector3.one * targetScale * statusBannerBaseScale;

        // Punch & Fade
        float punchDuration = 0.22f;
        for (float elapsed = 0; elapsed < punchDuration; elapsed += Time.unscaledDeltaTime)
        {
            float p = elapsed / punchDuration;
            t.localScale = Vector3.Lerp(baseScale * 1.4f, baseScale, p);
            yield return null;
        }
        t.localScale = baseScale;

        yield return new WaitForSeconds(0.9f);

        // Disparition en fondu
        float fadeDuration = 0.25f;
        Color baseCol = color;
        for (float elapsed = 0; elapsed < fadeDuration; elapsed += Time.unscaledDeltaTime)
        {
            float alpha = 1f - (elapsed / fadeDuration);
            statusBannerText.color = new Color(baseCol.r, baseCol.g, baseCol.b, alpha);
            yield return null;
        }

        statusBannerText.gameObject.SetActive(false);
    }

    public void SetTimerVisible(bool visible)
    {
        if (timerBarContainer != null)
        {
            timerBarContainer.SetActive(visible);
        }
    }

    public void SetTimerProgress(float progress)
    {
        if (timerBarFill != null)
        {
            timerBarFill.fillAmount = Mathf.Clamp01(progress);

            // Teinte dynamique du vert au rouge
            Color barColor = progress > 0.35f
                ? Color.Lerp(Color.yellow, new Color(0.1f, 1f, 0.5f), (progress - 0.35f) / 0.65f)
                : Color.Lerp(new Color(1f, 0.15f, 0.25f), Color.yellow, progress / 0.35f);

            timerBarFill.color = barColor;
        }
    }

    public void ShowCombo(int comboCount)
    {
        if (comboBadgeText == null) return;

        if (comboCount > 1)
        {
            comboBadgeText.gameObject.SetActive(true);
            comboBadgeText.text = useNeonTheme
                ? $"COMBO x{comboCount}\n<size=55%>POINTS x{comboCount}</size>"
                : $"* COMBO x{comboCount} ! *";

            if (comboPulseCoroutine != null) StopCoroutine(comboPulseCoroutine);
            comboPulseCoroutine = StartCoroutine(PulseComboRoutine());

            // Le score s'illumine dans la couleur du combo
            if (useNeonTheme && scoreText != null)
            {
                if (scoreFlashCoroutine != null) StopCoroutine(scoreFlashCoroutine);
                scoreFlashCoroutine = StartCoroutine(ScoreFlashRoutine(comboCount));
            }
        }
        else
        {
            HideCombo();
        }
    }

    public void HideCombo()
    {
        if (comboBadgeText != null)
        {
            comboBadgeText.gameObject.SetActive(false);
        }
    }

    private IEnumerator PulseComboRoutine()
    {
        Transform t = comboBadgeText.transform;
        Vector3 baseScale = Vector3.one;

        for (float elapsed = 0; elapsed < 0.2f; elapsed += Time.unscaledDeltaTime)
        {
            float s = Mathf.Lerp(1.35f, 1.0f, elapsed / 0.2f);
            t.localScale = baseScale * s;
            yield return null;
        }
        t.localScale = baseScale;
    }

    private IEnumerator ScoreFlashRoutine(int comboCount)
    {
        Color flash = comboCount >= 5 ? NeonTheme.Magenta : NeonTheme.Gold;
        const float duration = 0.35f;
        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            scoreText.color = Color.Lerp(flash, scoreBaseColor, t / duration);
            yield return null;
        }
        scoreText.color = scoreBaseColor;
    }

    #endregion

    #region Écran Game Over

    private Color? gameOverTitleBaseColor;

    /// <param name="titleColor">Duo : couleur du joueur gagnant ; sinon la couleur d'origine du titre</param>
    public void ShowGameOver(int finalScore, int bestScore, bool isNewRecord, string modeTitle, int roundReached, Color? titleColor = null)
    {
        isGameOverActive = true;

        if (gameOverPanel != null)
        {
            gameOverPanel.SetActive(true);
        }

        if (gameOverTitleText != null)
        {
            gameOverTitleText.text = "GAME OVER";
            gameOverTitleBaseColor ??= gameOverTitleText.color;
            gameOverTitleText.color = titleColor ?? gameOverTitleBaseColor.Value; // avant le glitch, qui restaure cette couleur
        }

        if (gameOverSubtitleText != null)
        {
            gameOverSubtitleText.text = $"« {GameModeInfo.GetRank(roundReached)} »   •   ROUND {roundReached:D2}   •   {modeTitle.ToUpper()}";
        }

        if (gameOverFinalScoreText != null)
        {
            gameOverFinalScoreText.text = $"VOTRE SCORE : {finalScore:D6} PTS";
        }

        if (gameOverRecordBadgeText != null)
        {
            if (isNewRecord)
            {
                gameOverRecordBadgeText.gameObject.SetActive(true);
                gameOverRecordBadgeText.text = "* NOUVEAU RECORD ! *";
                gameOverRecordBadgeText.color = new Color(1f, 0.85f, 0.1f);
            }
            else
            {
                gameOverRecordBadgeText.gameObject.SetActive(true);
                gameOverRecordBadgeText.text = $"MEILLEUR RECORD DU MODE : {bestScore:D6} PTS";
                gameOverRecordBadgeText.color = new Color(0.6f, 0.8f, 1f);
            }
        }

        if (gameOverCardBorder != null)
        {
            gameOverCardBorder.color = isNewRecord ? new Color(1f, 0.85f, 0.1f) : new Color(1f, 0.2f, 0.3f);
        }

        if (useNeonTheme && gameOverCardBorder != null)
        {
            if (glitchCoroutine != null) StopCoroutine(glitchCoroutine);
            glitchCoroutine = StartCoroutine(GameOverGlitchRoutine());
        }
    }

    /// <summary>
    /// Apparition « glitch » de la carte de fin : saccades, titre qui alterne cyan/magenta
    /// </summary>
    private IEnumerator GameOverGlitchRoutine()
    {
        RectTransform card = gameOverCardBorder.rectTransform.parent as RectTransform;
        if (card == null) yield break;
        CacheCardPositions();

        Color titleColor = gameOverTitleText != null ? gameOverTitleText.color : Color.white;
        if (NeonPostFX.Instance != null) NeonPostFX.Instance.Kick(0.8f, 0f, 0.4f);

        const float duration = 0.38f;
        float nextJump = 0f;
        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            if (t >= nextJump)
            {
                float strength = 1f - t / duration;
                card.anchoredPosition = gameOverCardBasePos + new Vector2(Random.Range(-16f, 16f), Random.Range(-6f, 6f)) * strength;
                if (gameOverTitleText != null)
                    gameOverTitleText.color = Random.value > 0.5f ? NeonTheme.Cyan : NeonTheme.Magenta;
                nextJump = t + 0.04f;
            }
            yield return null;
        }

        card.anchoredPosition = gameOverCardBasePos;
        if (gameOverTitleText != null) gameOverTitleText.color = titleColor;
    }

    /// <summary>
    /// Écran de fin du mode Duo : annonce le vainqueur et les deux scores
    /// </summary>
    public void ShowDuoGameOver(int winner, int roundReached)
    {
        Color winnerColor = GameManager.PlayerColor(winner);
        ShowGameOver(0, 0, false, GameModeInfo.GetTitle(GameMode.ClassicDuo), roundReached, winnerColor);
        if (gameOverRecordBadgeText != null) gameOverRecordBadgeText.gameObject.SetActive(false); // pas de record en Duo


        if (gameOverTitleText != null)
        {
            gameOverTitleText.text = $"JOUEUR {winner} GAGNE !";
        }

        if (gameOverFinalScoreText != null)
        {
            gameOverFinalScoreText.text = $"VICTOIRE AU ROUND {roundReached:D2}";
        }

        if (gameOverCardBorder != null)
        {
            gameOverCardBorder.color = winnerColor;
        }
    }

    public void HideGameOver()
    {
        isGameOverActive = false;
        if (gameOverPanel != null)
        {
            gameOverPanel.SetActive(false);
        }
    }

    #endregion

    #region Mise en page néon (lisibilité)

    /// <summary>
    /// Agrandit l'interface pour la borne et dégage la roue :
    /// les blocs sont mis à l'échelle en entier (leur mise en page interne est conservée),
    /// la bannière passe au-dessus de la roue et le combo à sa droite.
    /// </summary>
    private void ApplyNeonLayout(Transform root)
    {
        var rects = new Dictionary<string, RectTransform>();
        foreach (RectTransform rt in root.GetComponentsInChildren<RectTransform>(true))
        {
            if (!rects.ContainsKey(rt.name)) rects[rt.name] = rt;
        }

        float s = uiScale;

        // Menu des modes
        ScaleBlock(rects, "MainTitle", s);
        ScaleBlock(rects, "ModeCard", s);
        ScaleBlock(rects, "NavHint", s, new Vector2(0f, -352f));
        ScaleBlock(rects, "StartPrompt", s, new Vector2(0f, 95f));
        ScaleBlock(rects, "LeftArrow", s, new Vector2(-590f, -20f));
        ScaleBlock(rects, "RightArrow", s, new Vector2(590f, -20f));

        // Fin de partie
        ScaleBlock(rects, "GameOverCard", s);

        // Bandeau supérieur : plus haut, éléments agrandis en gardant leur ancrage au bord
        if (rects.TryGetValue("TopBar", out RectTransform topBar))
            topBar.sizeDelta = new Vector2(topBar.sizeDelta.x, 80f * s);
        ScaleKeepingEdge(rects, "ScoreText", s);
        ScaleKeepingEdge(rects, "RoundText", s);
        ScaleKeepingEdge(rects, "ModeBadge", s);

        // Bannière d'annonce entre le bandeau et la roue (StatusBannerRoutine applique l'échelle)
        ScaleBlock(rects, "StatusBanner", statusBannerBaseScale, new Vector2(0f, 385f));

        // Combo à droite de la roue, sans la chevaucher
        if (rects.TryGetValue("ComboBadge", out RectTransform combo))
        {
            combo.anchoredPosition = new Vector2(650f, 30f);
            combo.sizeDelta = new Vector2(520f, 170f);
            combo.localScale = Vector3.one;
            if (comboBadgeText != null)
            {
                comboBadgeText.enableAutoSizing = true;
                comboBadgeText.fontSizeMax = 64f;
                comboBadgeText.fontSizeMin = 30f;
                comboBadgeText.alignment = TextAlignmentOptions.Center;
            }
        }

        // Aide des commandes en bas
        if (rects.TryGetValue("ControlsHelp", out RectTransform help))
        {
            help.anchoredPosition = new Vector2(help.anchoredPosition.x, 22f);
            help.sizeDelta = new Vector2(help.sizeDelta.x, 56f);
        }
        if (controlsHelpText != null)
        {
            controlsHelpText.fontSizeMax = 30f;
            controlsHelpText.fontSizeMin = 18f;
        }

        ApplyArcadeHelpTexts(rects);
    }

    /// <summary>
    /// Deux colonnes sous le titre : texte et record à gauche, mini-roue animée à droite.
    /// La mise en page n'est posée qu'une fois, pour conserver les retouches faites dans la scène.
    /// </summary>
    private void SetupModePreview()
    {
        RectTransform card = modeCardBorder != null ? modeCardBorder.rectTransform.parent as RectTransform : null;
        if (card == null) return;

        Transform anchor = card.Find("PreviewAnchor");
        if (anchor != null)
        {
            modePreview = anchor.GetComponent<ModePreview>();
            return;
        }

        if (modeDescriptionText != null)
        {
            modeDescriptionText.rectTransform.anchoredPosition = new Vector2(-150f, -5f);
            modeDescriptionText.rectTransform.sizeDelta = new Vector2(400f, 170f);
        }

        if (modeHighscoreText != null)
        {
            modeHighscoreText.rectTransform.anchoredPosition = new Vector2(-150f, 35f);
            modeHighscoreText.rectTransform.sizeDelta = new Vector2(410f, 40f);
        }

        var anchorGo = new GameObject("PreviewAnchor", typeof(RectTransform), typeof(ModePreview));
        var rect = anchorGo.GetComponent<RectTransform>();
        rect.SetParent(card, false);
        rect.sizeDelta = new Vector2(240f, 240f);
        rect.anchoredPosition = new Vector2(205f, -45f);

        modePreview = anchorGo.GetComponent<ModePreview>();

        // Hors mode Play, Awake ne s'exécute pas : la scène doit quand même recevoir la mini-roue
        if (!Application.isPlaying) modePreview.Build();
    }

    private static void ScaleBlock(Dictionary<string, RectTransform> rects, string name, float scale, Vector2? position = null)
    {
        if (!rects.TryGetValue(name, out RectTransform rt)) return;
        rt.localScale = Vector3.one * scale;
        if (position.HasValue) rt.anchoredPosition = position.Value;
    }

    /// <summary>
    /// Agrandit un élément ancré à gauche ou à droite sans le décoller de son bord
    /// </summary>
    private static void ScaleKeepingEdge(Dictionary<string, RectTransform> rects, string name, float scale)
    {
        if (!rects.TryGetValue(name, out RectTransform rt)) return;
        rt.localScale = Vector3.one * scale;

        float width = rt.sizeDelta.x;
        Vector2 pos = rt.anchoredPosition;
        if (rt.anchorMin.x == 0f && rt.anchorMax.x == 0f)
            pos.x += width * rt.pivot.x * (scale - 1f);
        else if (rt.anchorMin.x == 1f && rt.anchorMax.x == 1f)
            pos.x -= width * (1f - rt.pivot.x) * (scale - 1f);
        rt.anchoredPosition = pos;
    }

    private void ApplyArcadeHelpTexts(Dictionary<string, RectTransform> rects)
    {
        SetTextOf(rects, "NavHint", HelpNav);
        SetTextOf(rects, "StartPrompt", HelpStart);
        SetTextOf(rects, "ReplayPrompt", HelpReplay);
        if (menuStartPromptText != null) menuStartPromptText.text = HelpStart;
        if (gameOverPromptText != null) gameOverPromptText.text = HelpReplay;
        SetControlsHelp(false);
    }

    private static void SetTextOf(Dictionary<string, RectTransform> rects, string name, string text)
    {
        if (rects.TryGetValue(name, out RectTransform rt) && rt.TryGetComponent(out TMP_Text tmp))
            tmp.text = text;
    }

    /// <summary>
    /// Aide en bas d'écran adaptée au mode (solo ou Duo)
    /// </summary>
    public void SetControlsHelp(bool duo)
    {
        if (controlsHelpText != null && useNeonTheme)
            controlsHelpText.text = duo ? HelpDuo : HelpSolo;
    }

    public void SetTutorialHelp()
    {
        if (controlsHelpText != null && useNeonTheme)
            controlsHelpText.text = HelpTutorial;
    }

    #endregion

    #region Initialisation Automatique du Canvas

    public void EnsureCanvasSetup()
    {
        if (hudCanvas == null)
        {
            hudCanvas = GetComponentInChildren<Canvas>();
        }

        if (useNeonTheme)
        {
            statusBannerBaseScale = Mathf.Min(uiScale, 1.25f);
            if (!neonApplied)
            {
                Transform root = hudCanvas != null ? hudCanvas.transform : transform;
                NeonTheme.ApplyToHierarchy(root);
                ApplyNeonLayout(root);
                neonApplied = true;
            }
            NeonTheme.RefreshFonts(hudCanvas != null ? hudCanvas.transform : transform);
            SetupModePreview();
            CacheCardPositions();
        }

        if (scoreText != null) scoreBaseColor = scoreText.color;
    }

    #endregion
}
