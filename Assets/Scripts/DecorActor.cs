using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Objets de la table (version 3D) : le code s'écrit à l'écran, le casque pulse au tempo,
/// la lampe s'éteint pendant un blackout et le clap claque au « GO ! ».
/// </summary>
public class DecorActor : MonoBehaviour
{
    [SerializeField] private Transform codeCover;
    [SerializeField] private Transform clapArm;
    [SerializeField] private Light lampLight;
    [SerializeField] private Renderer lampRenderer;
    [SerializeField] private Renderer headphonesRenderer;
    [SerializeField] private int codeLines = 15;
    [SerializeField] private float secondsPerLine = 0.8f;

    private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

    private MaterialPropertyBlock block;
    private Vector3 coverScale;
    private Quaternion clapRotation;
    private float lampIntensity;
    private Color bulbColor;
    private Color ledColor;
    private int bulbIndex;
    private int ledIndex;
    private Coroutine clapCoroutine;
    private Coroutine lampCoroutine;

    private void Awake()
    {
        block = new MaterialPropertyBlock();
        coverScale = codeCover.localScale;
        clapRotation = clapArm.localRotation;
        lampIntensity = lampLight.intensity;
        bulbIndex = FindMaterial(lampRenderer, "Ampoule", out bulbColor);
        ledIndex = FindMaterial(headphonesRenderer, "CasqueLed", out ledColor);

        GameManager.OnGo += Clap;
        GameManager.OnBlackout += BlackoutLamp;
    }

    private void OnDestroy()
    {
        GameManager.OnGo -= Clap;
        GameManager.OnBlackout -= BlackoutLamp;
    }

    private static int FindMaterial(Renderer renderer, string materialName, out Color emission)
    {
        var materials = new List<Material>();
        renderer.GetSharedMaterials(materials);
        int index = Mathf.Max(0, materials.FindIndex(m => m.name == materialName));
        emission = materials[index].GetColor(EmissionId);
        return index;
    }

    private void Update()
    {
        // Une ligne de plus à chaque pas, puis une pause sur le code complet
        int step = Mathf.FloorToInt(Time.time / secondsPerLine) % (codeLines + 4);
        float hidden = Mathf.Clamp01(1f - (float)step / codeLines);
        // À zéro, la matrice du modèle serait dégénérée
        codeCover.localScale = new Vector3(coverScale.x, coverScale.y * Mathf.Max(hidden, 0.0001f), coverScale.z);

        // Tempo calculé : l'analyse du son n'existe pas en WebGL
        float bpm = ArcadeMusicPlayer.Instance != null ? ArcadeMusicPlayer.Instance.CurrentBpm : 0f;
        float beat = bpm > 0f ? Mathf.Pow(1f - Mathf.Repeat(Time.time * bpm / 60f, 1f), 2f) : 0f;
        SetEmission(headphonesRenderer, ledIndex, ledColor * (0.25f + 1.6f * beat));
    }

    private void SetEmission(Renderer renderer, int index, Color color)
    {
        block.SetColor(EmissionId, color);
        renderer.SetPropertyBlock(block, index);
    }

    private void Clap()
    {
        if (clapCoroutine != null) StopCoroutine(clapCoroutine);
        clapCoroutine = StartCoroutine(ClapRoutine());
    }

    private IEnumerator ClapRoutine()
    {
        // Le bras s'ouvre, claque sur le bras fixe (0°), puis reprend sa place
        Quaternion open = clapRotation * Quaternion.Euler(0f, -16f, 0f);
        yield return Turn(clapRotation, open, 0.12f);
        yield return Turn(open, Quaternion.identity, 0.07f);
        yield return new WaitForSeconds(0.35f);
        yield return Turn(Quaternion.identity, clapRotation, 0.25f);
    }

    private IEnumerator Turn(Quaternion from, Quaternion to, float duration)
    {
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            clapArm.localRotation = Quaternion.Slerp(from, to, t / duration);
            yield return null;
        }
        clapArm.localRotation = to;
    }

    private void BlackoutLamp(float duration)
    {
        if (lampCoroutine != null) StopCoroutine(lampCoroutine);
        lampCoroutine = StartCoroutine(LampRoutine(duration));
    }

    private IEnumerator LampRoutine(float duration)
    {
        SetLamp(0f);
        yield return new WaitForSeconds(duration);
        // Deux hésitations avant de se rallumer
        for (int i = 0; i < 2; i++)
        {
            SetLamp(0.7f);
            yield return new WaitForSeconds(0.06f);
            SetLamp(0f);
            yield return new WaitForSeconds(0.09f);
        }
        SetLamp(1f);
    }

    private void SetLamp(float level)
    {
        lampLight.intensity = lampIntensity * level;
        SetEmission(lampRenderer, bulbIndex, bulbColor * level);
        StaticDecorCache.MarkDirty();
    }
}
