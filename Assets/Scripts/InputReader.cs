using UnityEngine;

/// <summary>
/// Gestionnaire d'entrées pour la borne d'arcade Anatidae et pour les tests PC.
/// - Supporte les axes de la borne (P1_Horizontal, P1_Vertical, P1_Start, P1_B1, Coin)
/// - Supporte le clavier PC (Flèches directionnelles, ZQSD/WASD, Espace, Entrée)
/// - Deadzone calibrée pour éliminer les micro-contacts parasites du joystick arcade
/// - Système anti-rebond (debouncing) empêchant les doubles saisies involontaires
/// </summary>
public class InputReader : MonoBehaviour
{
    public static InputReader Instance { get; private set; }

    /// <summary>Pilote automatique de la vidéo attract (DemoPilot) : remplace le joystick quand il est défini</summary>
    public static System.Func<int> Pilot;

    [Header("Paramètres du Joystick")]
    [SerializeField] private float stickThreshold = 0.55f;
    [SerializeField] private float releaseThreshold = 0.30f;

    // Un état d'engagement par joueur (index 0 = J1, 1 = J2)
    private readonly bool[] stickEngaged = new bool[2];

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else if (Instance != this) Destroy(this);
    }

    /// <summary>
    /// Renvoie l'indice de la direction pressée (0=Up, 1=Right, 2=Down, 3=Left) ou -1 si au repos.
    /// player = 1 : joystick P1, ZQSD / WASD, flèches (hors Duo) et souris.
    /// player = 2 : joystick P2, flèches et IJKL.
    /// duoKeyboard : en Duo, les flèches sont réservées au joueur 2, comme dans l'InputManager Anatidae.
    /// </summary>
    public int ReadStickDirection(int player = 1, bool duoKeyboard = false)
    {
        if (Pilot != null) return Pilot();
        int p = player == 2 ? 1 : 0;

        try
        {
            // 1. Détection clavier directe prioritaire pour une réactivité chirurgicale en test
            int keyDir = ReadKeyboardDirection(p, duoKeyboard);
            if (keyDir != -1)
            {
                // Les touches WASD / flèches émulent aussi les axes de l'InputManager :
                // on marque le stick engagé pour ne pas compter l'appui deux fois
                stickEngaged[p] = true;
                return keyDir;
            }

            // 2. Détection par clic de souris / écran tactile (joueur 1 uniquement)
            if (p == 0 && Input.GetMouseButtonDown(0))
            {
                Vector2 center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
                Vector2 diff = (Vector2)Input.mousePosition - center;
                if (diff.magnitude > 30f) // En dehors de la zone neutre centrale
                {
                    float angle = Mathf.Atan2(diff.y, diff.x) * Mathf.Rad2Deg;
                    if (angle >= 45f && angle < 135f) return (int)DirectionIndex.Up;
                    if (angle >= -45f && angle < 45f) return (int)DirectionIndex.Right;
                    if (angle >= -135f && angle < -45f) return (int)DirectionIndex.Down;
                    return (int)DirectionIndex.Left;
                }
            }

            // 3. Lecture des axes du joystick (Borne Arcade Anatidae + Standalone)
            string prefix = p == 0 ? "P1" : "P2";
            float x = SafeGetAxis(prefix + "_Horizontal");
            float y = SafeGetAxis(prefix + "_Vertical");

            // Si P1 n'est pas actif, essai sur les axes génériques
            if (p == 0 && Mathf.Abs(x) < 0.05f && Mathf.Abs(y) < 0.05f)
            {
                x = SafeGetAxis("Horizontal");
                y = SafeGetAxis("Vertical");
            }

            float magSq = x * x + y * y;

            // Deadzone de relâchement : le joueur doit relâcher le stick avant d'enregistrer un nouveau coup
            if (magSq < releaseThreshold * releaseThreshold)
            {
                stickEngaged[p] = false;
                return -1;
            }

            // Si le stick est déjà engagé et n'a pas été relâché, on bloque
            if (stickEngaged[p]) return -1;

            // Détection de frappe ferme
            if (magSq >= stickThreshold * stickThreshold)
            {
                stickEngaged[p] = true;

                // Axe dominant
                if (Mathf.Abs(x) > Mathf.Abs(y))
                {
                    return x > 0 ? (int)DirectionIndex.Right : (int)DirectionIndex.Left;
                }
                else
                {
                    return y > 0 ? (int)DirectionIndex.Up : (int)DirectionIndex.Down;
                }
            }
        }
        catch (System.InvalidOperationException)
        {
            // Se produit si Unity n'a pas encore redémarré après le changement d'Active Input Handling
            return -1;
        }

        return -1;
    }

    private int ReadKeyboardDirection(int p, bool duoKeyboard)
    {
        bool arrows = p == 1 || !duoKeyboard;

        if (p == 0)
        {
            if (Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.Z)) return (int)DirectionIndex.Up;
            if (Input.GetKeyDown(KeyCode.D)) return (int)DirectionIndex.Right;
            if (Input.GetKeyDown(KeyCode.S)) return (int)DirectionIndex.Down;
            if (Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.Q)) return (int)DirectionIndex.Left;
        }
        else
        {
            if (Input.GetKeyDown(KeyCode.I)) return (int)DirectionIndex.Up;
            if (Input.GetKeyDown(KeyCode.L)) return (int)DirectionIndex.Right;
            if (Input.GetKeyDown(KeyCode.K)) return (int)DirectionIndex.Down;
            if (Input.GetKeyDown(KeyCode.J)) return (int)DirectionIndex.Left;
        }

        if (arrows)
        {
            if (Input.GetKeyDown(KeyCode.UpArrow)) return (int)DirectionIndex.Up;
            if (Input.GetKeyDown(KeyCode.RightArrow)) return (int)DirectionIndex.Right;
            if (Input.GetKeyDown(KeyCode.DownArrow)) return (int)DirectionIndex.Down;
            if (Input.GetKeyDown(KeyCode.LeftArrow)) return (int)DirectionIndex.Left;
        }

        return -1;
    }

    /// <summary>
    /// Bouton Start joueur. Le bouton blanc ("Coin") est volontairement exclu :
    /// il est réservé au retour au menu de la borne (géré par MenuManager).
    /// </summary>
    public bool IsStartButtonPressed()
    {
        try
        {
            return Input.GetKeyDown(KeyCode.Return) ||
                   Input.GetKeyDown(KeyCode.Space) ||
                   SafeGetButtonDown("P1_Start") ||
                   SafeGetButtonDown("P2_Start");
        }
        catch (System.InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// Bouton d'action principal (Bouton 1 joueur)
    /// </summary>
    public bool IsActionButtonPressed()
    {
        try
        {
            return Input.GetKeyDown(KeyCode.Space) ||
                   Input.GetKeyDown(KeyCode.KeypadEnter) ||
                   SafeGetButtonDown("P1_B1") ||
                   SafeGetButtonDown("Fire1");
        }
        catch (System.InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// Vrai si une commande quelconque est active (touche, bouton ou joystick des deux joueurs)
    /// </summary>
    public bool AnyInput()
    {
        if (Input.anyKey) return true;
        foreach (string axis in new[] { "P1_Horizontal", "P1_Vertical", "P2_Horizontal", "P2_Vertical" })
            if (Mathf.Abs(SafeGetAxis(axis)) > releaseThreshold) return true;
        return false;
    }

    private bool menuStickEngaged = false;

    /// <summary>
    /// Lecture de la navigation de menu (1 = Précédent, -1 = Suivant, 0 = Neutre).
    /// Haut ou gauche = précédent, bas ou droite = suivant.
    /// Supporte le joystick de la borne (2 axes), le clavier de test et la molette de souris.
    /// </summary>
    public int ReadMenuVertical()
    {
        try
        {
            // Ces touches émulent aussi les axes de l'InputManager : on bloque l'axe jusqu'au relâchement
            if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.Z) ||
                Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.Q))
            {
                menuStickEngaged = true;
                return 1;
            }
            if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S) ||
                Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D))
            {
                menuStickEngaged = true;
                return -1;
            }

            if (Input.mouseScrollDelta.y > 0.2f) return 1;
            if (Input.mouseScrollDelta.y < -0.2f) return -1;

            float x = SafeGetAxis("P1_Horizontal");
            float y = SafeGetAxis("P1_Vertical");
            if (Mathf.Abs(x) < 0.05f && Mathf.Abs(y) < 0.05f)
            {
                x = SafeGetAxis("Horizontal");
                y = SafeGetAxis("Vertical");
            }

            // Axe dominant ramené à une seule valeur : haut / gauche = +1, bas / droite = -1
            float v = Mathf.Abs(x) > Mathf.Abs(y) ? -x : y;

            if (Mathf.Abs(v) < releaseThreshold)
            {
                menuStickEngaged = false;
                return 0;
            }

            if (menuStickEngaged) return 0;

            if (v > stickThreshold)
            {
                menuStickEngaged = true;
                return 1;
            }
            if (v < -stickThreshold)
            {
                menuStickEngaged = true;
                return -1;
            }
        }
        catch (System.InvalidOperationException)
        {
            return 0;
        }

        return 0;
    }

    /// <summary>
    /// Bouton Retour / Échap (pour revenir au menu des modes)
    /// </summary>
    public bool IsBackButtonPressed()
    {
        try
        {
            return Input.GetKeyDown(KeyCode.Escape) ||
                   SafeGetButtonDown("P1_B2") ||
                   SafeGetButtonDown("Cancel");
        }
        catch (System.InvalidOperationException)
        {
            return false;
        }
    }

    private float SafeGetAxis(string axisName)
    {
        try { return Input.GetAxisRaw(axisName); }
        catch { return 0f; }
    }

    private bool SafeGetButtonDown(string buttonName)
    {
        try { return Input.GetButtonDown(buttonName); }
        catch { return false; }
    }
}