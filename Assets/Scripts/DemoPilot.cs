#if UNITY_EDITOR
using UnityEngine;

/// <summary>
/// Vidéo attract (AttractVideoRecorder) : laisse le menu tourner quelques secondes, lance Tournis Non-Stop
/// puis rejoue chaque séquence sans faute, avec un temps de réaction humain. Éditeur seulement.
/// </summary>
[DefaultExecutionOrder(-100)] // voit le changement de phase avant que GameManager lise la manette
public class DemoPilot : MonoBehaviour
{
    public float menuSeconds = 3f;
    public GameMode mode = GameMode.ContinuousRotate;

    private GameState lastState;
    private float nextPress;

    private void Start()
    {
        // Pas de sabotage venu du vrai site, pas de baisse de qualité pendant l'enregistrement
        foreach (var link in FindObjectsByType<ArcadeLink>(FindObjectsSortMode.None)) Destroy(link);
        foreach (var quality in FindObjectsByType<AdaptiveQuality>(FindObjectsSortMode.None)) Destroy(quality);
        InputReader.Pilot = Press;
        Invoke(nameof(Launch), menuSeconds);
    }

    private void Launch() => GameManager.Instance.LaunchMode(mode);

    private void Update()
    {
        GameState state = GameManager.Instance.State;
        if (state != lastState && state == GameState.PlayerTurn) nextPress = Time.time + 0.45f; // le temps de « voir »
        lastState = state;
    }

    // Lu par GameManager une fois par image pendant le tour du joueur
    private int Press()
    {
        GameManager game = GameManager.Instance;
        if (game.State != GameState.PlayerTurn || Time.time < nextPress || game.ExpectedSlot < 0) return -1;

        nextPress = Time.time + Random.Range(0.25f, 0.4f);
        for (int direction = 0; direction < 4; direction++)
            if (game.wheel.GetSlotIndexAtPhysicalDirection(direction) == game.ExpectedSlot) return direction;
        return -1;
    }

    private void OnDestroy() => InputReader.Pilot = null;
}
#endif
