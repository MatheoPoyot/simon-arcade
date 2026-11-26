using System.Collections;
using UnityEngine;

/// <summary>
/// Canard de la table (version 3D) : regarde la couleur allumée, sursaute sur une erreur,
/// saute de joie sur une manche réussie et traverse la roue quand un spectateur le demande.
/// </summary>
public class DuckActor : MonoBehaviour
{
    public static DuckActor Instance { get; private set; }

    [SerializeField] private Transform head;
    [SerializeField] private float maxHeadAngle = 80f;
    [SerializeField] private float lookDuration = 0.7f;

    private Vector3 basePosition;
    private Quaternion baseRotation;
    private Vector3 baseScale;
    private float baseAngle;
    private float headAngle;
    private float lookAngle;
    private float lookUntil;
    private Coroutine act;

    private void Awake()
    {
        Instance = this;
        basePosition = transform.position;
        baseRotation = transform.rotation;
        baseScale = transform.localScale;

        // Le bec pointe vers le X de Blender, soit -X dans le repère du modèle
        Vector3 beak = transform.rotation * Vector3.left;
        baseAngle = Mathf.Atan2(beak.y, beak.x) * Mathf.Rad2Deg;

        GameManager.OnNote += LookAtNote;
        GameManager.OnRoundSuccess += Celebrate;
        GameManager.OnError += Startle;
    }

    private void OnDestroy()
    {
        GameManager.OnNote -= LookAtNote;
        GameManager.OnRoundSuccess -= Celebrate;
        GameManager.OnError -= Startle;
    }

    private void Update()
    {
        float idle = Mathf.Sin(Time.time * 1.3f) * 10f;
        float target = Time.time < lookUntil ? lookAngle : idle;
        headAngle = Mathf.Lerp(headAngle, target, 1f - Mathf.Exp(-10f * Time.deltaTime));
        if (head != null) head.localRotation = Quaternion.Euler(0f, -headAngle, 0f);
    }

    private void LookAtNote(int slot)
    {
        WheelController wheel = GameManager.Instance != null ? GameManager.Instance.wheel : null;
        if (wheel == null) return;

        Vector3 to = wheel.GetSlotWorldCenter(slot) - transform.position;
        float angle = Mathf.Atan2(to.y, to.x) * Mathf.Rad2Deg;
        lookAngle = Mathf.Clamp(Mathf.DeltaAngle(baseAngle, angle), -maxHeadAngle, maxHeadAngle);
        lookUntil = Time.time + lookDuration;
    }

    private void Celebrate() => Play(JumpRoutine());
    private void Startle() => Play(StartleRoutine());
    public void Cross(float duration, float strength = 1f) => Play(CrossRoutine(duration, strength));

    private void Play(IEnumerator routine)
    {
        if (act != null) StopCoroutine(act);
        ResetPose();
        act = StartCoroutine(routine);
    }

    private void ResetPose()
    {
        transform.SetPositionAndRotation(basePosition, baseRotation);
        transform.localScale = baseScale;
    }

    private IEnumerator JumpRoutine()
    {
        const float duration = 0.8f;
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            float hop = Mathf.Abs(Mathf.Sin(t / duration * Mathf.PI * 2f));
            // Le dessus de la table regarde vers -Z
            transform.position = basePosition + Vector3.back * (hop * 0.9f);
            transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 16f) * 10f) * baseRotation;
            yield return null;
        }
        ResetPose();
    }

    private IEnumerator StartleRoutine()
    {
        const float duration = 0.6f;
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            float k = 1f - t / duration;
            transform.position = basePosition + Vector3.back * (Mathf.Sin(t / duration * Mathf.PI) * 0.5f);
            transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 55f) * 14f * k) * baseRotation;
            // Écrasé puis étiré : l'axe vertical du modèle est Y
            float squash = 1f + Mathf.Sin(t * 30f) * 0.14f * k;
            transform.localScale = Vector3.Scale(baseScale, new Vector3(1f / squash, squash, 1f / squash));
            yield return null;
        }
        ResetPose();
    }

    private IEnumerator CrossRoutine(float duration, float strength)
    {
        // Gros et proche de la caméra, il s'arrête sur la roue pour la cacher, puis sort de l'écran.
        // strength (coût du malus sur le site) règle sa taille
        const float arrive = 0.25f, leave = 0.72f;
        float front = 3f * strength, scale = 2.6f * strength;
        Vector3 start = basePosition + Vector3.back * front;
        Vector3 center = GameManager.Instance != null && GameManager.Instance.wheel != null
            ? GameManager.Instance.wheel.transform.position + Vector3.back * front : start;
        Vector3 end = new Vector3(11.5f, -2f, center.z);
        Quaternion facing = Quaternion.Euler(0f, 0f, -baseAngle) * baseRotation;

        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            float k = t / duration;
            Vector3 path = k < arrive ? Vector3.Lerp(start, center, Mathf.SmoothStep(0f, 1f, k / arrive))
                : k < leave ? center
                : Vector3.Lerp(center, end, Mathf.SmoothStep(0f, 1f, (k - leave) / (1f - leave)));
            float bob = Mathf.Abs(Mathf.Sin(t * 9f)) * 0.35f;
            transform.position = path + Vector3.back * bob;
            transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 9f) * 10f) * facing;
            transform.localScale = baseScale * scale;
            yield return null;
        }

        ResetPose();
        for (float t = 0f; t < 0.25f; t += Time.deltaTime)
        {
            transform.localScale = baseScale * Mathf.SmoothStep(0f, 1f, t / 0.25f);
            yield return null;
        }
        ResetPose();
    }
}
