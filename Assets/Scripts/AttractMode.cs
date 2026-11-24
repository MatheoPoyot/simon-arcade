using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Mode attract (version 3D) : après un moment sans action dans le menu, la caméra tourne autour
/// de la table et les records défilent. La première commande en sort sans rien déclencher d'autre.
/// Ne touche pas au minuteur d'inactivité de la borne (MenuManager).
/// </summary>
public class AttractMode : MonoBehaviour
{
    public static AttractMode Instance { get; private set; }

    [SerializeField] private float idleDelay = 20f;
    [SerializeField] private float secondsPerRecord = 3f;
    [Tooltip("Bloc QR code du menu, recopié dans l'attract")]
    [SerializeField] private RectTransform qrBlock;

    private GameObject panel;
    private TMP_Text recordText;
    private float idleTime;
    private bool swallowing;

    public bool Active { get; private set; }

    private void Awake()
    {
        Instance = this;
    }

    /// <summary>
    /// Appelé à chaque image du menu. Vrai : les commandes sont pour l'attract, le menu doit les ignorer.
    /// </summary>
    public bool ConsumeInput(InputReader reader)
    {
        bool input = reader.AnyInput();

        if (swallowing)
        {
            // La commande qui a réveillé la borne doit être relâchée avant de servir au menu
            if (!input) swallowing = false;
            return true;
        }

        if (input)
        {
            idleTime = 0f;
            if (!Active) return false;
            Exit();
            swallowing = true;
            return true;
        }

        idleTime += Time.unscaledDeltaTime;
        if (!Active && idleTime >= idleDelay) Enter();
        if (Active) UpdateRecord();
        return Active;
    }

    private void Enter()
    {
        Active = true;
        if (panel == null) BuildPanel();
        panel.SetActive(true);
        ArcadeHUD.Instance.modeMenuPanel.SetActive(false);
        CameraDirector.Instance.StartOrbit();
        GameManager.Instance.RequestTutorial();
    }

    private void Exit()
    {
        Active = false;
        idleTime = 0f;
        panel.SetActive(false);
        ArcadeHUD.Instance.modeMenuPanel.SetActive(true);
        CameraDirector.Instance.ToMenu();
    }

    private void BuildPanel()
    {
        panel = new GameObject("AttractPanel", typeof(RectTransform));
        var rt = panel.GetComponent<RectTransform>();
        rt.SetParent(ArcadeHUD.Instance.hudCanvas.transform, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;

        AddBand(1f, 200f);
        AddBand(0f, 270f);
        AddText("SIMON ARCADE", 92f, new Vector2(0f, 440f), NeonTheme.Cyan);
        recordText = AddText("", 46f, new Vector2(0f, -330f), NeonTheme.Gold);
        AddText("APPUIE SUR UN BOUTON POUR JOUER", 40f, new Vector2(0f, -440f), new Color(0.2f, 1f, 0.45f));

        if (qrBlock != null) Instantiate(qrBlock, rt, false);
    }

    // Bandeau sombre : le texte reste lisible quel que soit l'objet qui passe derrière
    private void AddBand(float edge, float height)
    {
        var band = new GameObject("Bandeau", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        band.transform.SetParent(panel.transform, false);
        band.rectTransform.anchorMin = new Vector2(0f, edge);
        band.rectTransform.anchorMax = new Vector2(1f, edge);
        band.rectTransform.pivot = new Vector2(0.5f, edge);
        band.rectTransform.sizeDelta = new Vector2(0f, height);
        band.color = new Color(0.01f, 0.015f, 0.04f, 0.85f);
        band.raycastTarget = false;
    }

    private TMP_Text AddText(string content, float size, Vector2 position, Color color)
    {
        var text = new GameObject("Texte", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
        text.transform.SetParent(panel.transform, false);
        text.rectTransform.sizeDelta = new Vector2(1500f, 120f);
        text.rectTransform.anchoredPosition = position;
        text.fontSize = size;
        text.alignment = TextAlignmentOptions.Center;
        text.color = color;
        text.text = content;
        NeonTheme.StyleText(text, true);
        return text;
    }

    private void UpdateRecord()
    {
        int count = System.Enum.GetValues(typeof(GameMode)).Length;
        var mode = (GameMode)(Mathf.FloorToInt(Time.unscaledTime / secondsPerRecord) % count);
        ScoreBoard.Record record = ScoreBoard.Instance != null ? ScoreBoard.Instance.GetRecord(mode) : default;

        var line = new StringBuilder(GameModeInfo.GetTitle(mode)).Append("   ");
        if (record.score > 0)
        {
            line.Append(record.score.ToString("D6"));
            if (!string.IsNullOrEmpty(record.holder)) line.Append("  ").Append(record.holder);
        }
        else line.Append("À TOI DE JOUER !");

        recordText.text = line.ToString();
        recordText.color = GameModeInfo.GetColor(mode);
    }
}
