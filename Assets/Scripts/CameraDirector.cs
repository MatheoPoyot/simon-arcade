using System.Collections;
using UnityEngine;

/// <summary>
/// Caméra de la version 3D : vue en biais dans le menu, plongée pendant la partie.
/// Déplace le parent de la caméra entre deux repères de la scène : la caméra garde sa
/// position locale pour les secousses de JuiceController.
/// Sa présence dans la scène signale aux autres scripts qu'ils sont en 3D.
/// </summary>
public class CameraDirector : MonoBehaviour
{
    public static CameraDirector Instance { get; private set; }

    [Header("Repères")]
    [SerializeField] private Transform rig;
    [SerializeField] private Transform menuPose;
    [SerializeField] private Transform gamePose;

    [Header("Travelling")]
    [SerializeField] private float toGameDuration = 1.4f;
    [SerializeField] private float toMenuDuration = 0.9f;
    [Tooltip("Hauteur de l'arc au-dessus du trajet direct")]
    [SerializeField] private float arcHeight = 2.5f;

    [Header("Effets")]
    [Tooltip("Profondeur des étincelles et de l'onde de choc, juste au-dessus des boutons")]
    [SerializeField] private float effectDepth = -0.95f;

    private Coroutine moveCoroutine;
    private Transform currentPose;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else if (Instance != this) { Destroy(gameObject); return; }

        currentPose = menuPose;
        rig.SetPositionAndRotation(menuPose.position, menuPose.rotation);
    }

    private void Start()
    {
        if (JuiceController.Instance != null) JuiceController.Instance.EffectDepth = effectDepth;
    }

    public Coroutine ToGame() => MoveTo(gamePose, toGameDuration);

    public Coroutine ToMenu()
    {
        // Le statut de la partie n'a pas de sens dans le menu ; la manche suivante le réaffiche
        if (WheelChassis.Instance != null) WheelChassis.Instance.SetStatus("", NeonTheme.Cyan, false);
        return MoveTo(menuPose, toMenuDuration);
    }

    private Coroutine MoveTo(Transform pose, float duration)
    {
        // Déjà en place (rejouer après une défaite) : pas de travelling
        if (pose == currentPose && moveCoroutine == null) return null;

        currentPose = pose;
        if (moveCoroutine != null) StopCoroutine(moveCoroutine);
        return moveCoroutine = StartCoroutine(MoveRoutine(pose, duration));
    }

    private IEnumerator MoveRoutine(Transform pose, float duration)
    {
        Vector3 startPos = rig.position;
        Quaternion startRot = rig.rotation;

        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / duration);
            // Le haut de la table est l'axe -Z
            Vector3 lift = Vector3.back * (arcHeight * Mathf.Sin(k * Mathf.PI));
            rig.SetPositionAndRotation(Vector3.Lerp(startPos, pose.position, k) + lift, Quaternion.Slerp(startRot, pose.rotation, k));
            yield return null;
        }

        rig.SetPositionAndRotation(pose.position, pose.rotation);
        moveCoroutine = null;
    }
}
