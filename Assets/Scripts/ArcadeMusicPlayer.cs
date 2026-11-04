using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Musique synthwave générée par code, sans fichier audio :
/// - Une boucle pour le menu et trois paliers de partie, du plus posé au plus nerveux
/// - Tout est en la majeur, comme les notes de la roue : les tempos changent par palier,
///   jamais par le pitch, qui désaccorderait la musique par rapport aux notes jouées
/// - Génération répartie sur plusieurs images pour ne pas figer le chargement WebGL
/// - Fondu enchaîné entre les boucles, volume réduit pendant la démonstration de la séquence
/// </summary>
public class ArcadeMusicPlayer : MonoBehaviour
{
    public static ArcadeMusicPlayer Instance { get; private set; }

    [Header("Volumes")]
    [SerializeField] private float musicVolume = 0.32f;
    [Tooltip("Facteur de volume pendant la démonstration de la séquence")]
    [SerializeField] private float duckedFactor = 0.45f;
    [SerializeField] private float fadeDuration = 0.8f;

    [Header("Paliers de partie")]
    [SerializeField] private int secondTierRound = 5;
    [SerializeField] private int thirdTierRound = 9;

    private const int SampleRate = 22050;
    private const int StepsPerBar = 16;
    private const int BarCount = 8;
    private const int SamplesPerFrame = 40000;

    private const int MenuTrack = 0;
    private const int TrackCount = 4;
    private const int NoTrack = -1;

    private readonly AudioClip[] clips = new AudioClip[TrackCount];
    private readonly AudioSource[] sources = new AudioSource[2];
    private readonly float[] levels = new float[2];
    private readonly float[] targets = new float[2];

    private int activeSource;
    private int currentTrack = NoTrack;
    private int wantedTrack = NoTrack;
    private float duck = 1f;
    private float duckTarget = 1f;

    // Accords de la boucle : La, Fa# mineur, Ré, Mi (notes MIDI)
    private static readonly int[][] Chords =
    {
        new[] { 57, 61, 64 },
        new[] { 57, 61, 66 },
        new[] { 57, 62, 66 },
        new[] { 56, 59, 64 }
    };
    private static readonly int[] BassNotes = { 45, 42, 38, 40 };

    public bool IsReady => clips[TrackCount - 1] != null;
    public bool IsPlaying => sources[activeSource] != null && sources[activeSource].isPlaying;
    public int CurrentTrack => currentTrack;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else if (Instance != this) { Destroy(gameObject); return; }

        for (int i = 0; i < sources.Length; i++)
        {
            sources[i] = gameObject.AddComponent<AudioSource>();
            sources[i].playOnAwake = false;
            sources[i].loop = true;
            sources[i].volume = 0f;
        }

        StartCoroutine(GenerateTracks());
    }

    #region Pilotage

    public void PlayMenu()
    {
        wantedTrack = MenuTrack;
        duckTarget = 1f;
        SwitchTrack();
    }

    /// <summary>
    /// Musique de partie : le palier suit la manche, le mode Turbo démarre au dernier palier
    /// </summary>
    public void PlayGame(GameMode mode, int round)
    {
        int tier = mode == GameMode.TurboBPM || round >= thirdTierRound ? 3 : round >= secondTierRound ? 2 : 1;
        wantedTrack = tier;
        SwitchTrack();
    }

    public void SetDucked(bool ducked)
    {
        duckTarget = ducked ? duckedFactor : 1f;
    }

    public void Stop()
    {
        wantedTrack = NoTrack;
        currentTrack = NoTrack;
        duckTarget = 1f;
        targets[0] = 0f;
        targets[1] = 0f;
    }

    private void SwitchTrack()
    {
        if (wantedTrack == currentTrack || wantedTrack == NoTrack) return;
        AudioClip clip = clips[wantedTrack];
        if (clip == null) return;

        // L'autre source prend la nouvelle boucle pendant que l'actuelle s'efface
        targets[activeSource] = 0f;
        activeSource = 1 - activeSource;
        sources[activeSource].clip = clip;
        sources[activeSource].Play();
        targets[activeSource] = 1f;
        currentTrack = wantedTrack;
    }

    private void Update()
    {
        float step = Time.unscaledDeltaTime / Mathf.Max(0.01f, fadeDuration);
        duck = Mathf.MoveTowards(duck, duckTarget, step * 3f);

        for (int i = 0; i < sources.Length; i++)
        {
            levels[i] = Mathf.MoveTowards(levels[i], targets[i], step);
            sources[i].volume = levels[i] * duck * musicVolume;
            if (levels[i] <= 0f && targets[i] <= 0f && sources[i].isPlaying) sources[i].Stop();
        }
    }

    #endregion

    #region Composition

    private struct Note
    {
        public int step;
        public int length;
        public float frequency;
        public float gain;
        public int voice;
    }

    private const int VoicePad = 0;
    private const int VoiceBass = 1;
    private const int VoiceArp = 2;
    private const int VoiceKick = 3;
    private const int VoiceSnare = 4;
    private const int VoiceHat = 5;

    private IEnumerator GenerateTracks()
    {
        yield return Render(MenuTrack, "MusicMenu", 92f, ComposeMenu());
        SwitchTrack();
        yield return Render(1, "MusicGame1", 112f, ComposeGame(1));
        SwitchTrack();
        yield return Render(2, "MusicGame2", 126f, ComposeGame(2));
        SwitchTrack();
        yield return Render(3, "MusicGame3", 140f, ComposeGame(3));
        SwitchTrack();
    }

    private static float MidiToFrequency(int midi) => 440f * Mathf.Pow(2f, (midi - 69) / 12f);

    private static void AddNote(List<Note> notes, int voice, int step, int length, int midi, float gain)
    {
        notes.Add(new Note { voice = voice, step = step, length = length, frequency = MidiToFrequency(midi), gain = gain });
    }

    private static List<Note> ComposeMenu()
    {
        var notes = new List<Note>();
        int chordSteps = StepsPerBar * 2;

        for (int c = 0; c < Chords.Length; c++)
        {
            int start = c * chordSteps;
            foreach (int midi in Chords[c])
                AddNote(notes, VoicePad, start, chordSteps, midi, 0.2f);

            AddNote(notes, VoiceBass, start, StepsPerBar, BassNotes[c], 0.55f);
            AddNote(notes, VoiceBass, start + StepsPerBar, StepsPerBar, BassNotes[c], 0.45f);

            // Arpège clairsemé, avec un écho
            int[] chord = Chords[c];
            for (int s = 0; s < chordSteps; s += 4)
            {
                int midi = chord[(s / 4) % chord.Length] + 12;
                AddNote(notes, VoiceArp, start + s, 4, midi, 0.22f);
                AddNote(notes, VoiceArp, start + s + 3, 4, midi, 0.08f);
            }
        }

        return notes;
    }

    /// <summary>
    /// Chaque palier ajoute des couches : batterie et basse, puis charleston et caisse claire, puis arpège aigu
    /// </summary>
    private static List<Note> ComposeGame(int tier)
    {
        var notes = new List<Note>();
        int chordSteps = StepsPerBar * 2;
        int total = chordSteps * Chords.Length;

        for (int c = 0; c < Chords.Length; c++)
        {
            int start = c * chordSteps;
            int[] chord = Chords[c];

            foreach (int midi in chord)
                AddNote(notes, VoicePad, start, chordSteps, midi, 0.1f);

            // Basse pulsée à la croche
            for (int s = 0; s < chordSteps; s += 2)
                AddNote(notes, VoiceBass, start + s, 2, BassNotes[c], s % 4 == 0 ? 0.6f : 0.42f);

            // Arpège à la double croche, plus dense à chaque palier
            int arpStep = tier == 1 ? 4 : 2;
            for (int s = 0; s < chordSteps; s += arpStep)
            {
                int index = s / arpStep;
                int midi = chord[index % chord.Length] + (index % 6 >= 3 ? 12 : 0);
                AddNote(notes, VoiceArp, start + s, 3, midi, 0.2f);
            }

            if (tier == 3)
            {
                for (int s = 1; s < chordSteps; s += 2)
                    AddNote(notes, VoiceArp, start + s, 2, chord[2] + 12 + (s % 8 == 7 ? 2 : 0), 0.1f);
            }
        }

        for (int s = 0; s < total; s += 4)
        {
            AddNote(notes, VoiceKick, s, 3, 0, 0.8f);
            if (tier >= 2 && s % 8 == 4) AddNote(notes, VoiceSnare, s, 3, 0, 0.42f);
        }

        if (tier >= 2)
        {
            for (int s = 2; s < total; s += 4)
                AddNote(notes, VoiceHat, s, 1, 0, 0.2f);
        }

        if (tier == 3)
        {
            for (int s = 0; s < total; s++)
                AddNote(notes, VoiceHat, s, 1, 0, s % 2 == 0 ? 0.1f : 0.06f);
        }

        return notes;
    }

    private IEnumerator Render(int track, string clipName, float bpm, List<Note> notes)
    {
        int samplesPerStep = Mathf.RoundToInt(SampleRate * 60f / bpm / 4f);
        int total = samplesPerStep * StepsPerBar * BarCount;
        var buffer = new float[total];
        var random = new System.Random(track + 11);

        int budget = SamplesPerFrame;
        foreach (Note note in notes)
        {
            int length = note.length * samplesPerStep + TailSamples(note.voice);
            RenderNote(buffer, note, note.step * samplesPerStep, length, random);

            budget -= length;
            if (budget <= 0)
            {
                budget = SamplesPerFrame;
                yield return null;
            }
        }

        // Le niveau final dépend de l'empilement des notes : on le ramène à une crête fixe
        float peak = 0.01f;
        for (int i = 0; i < total; i++) peak = Mathf.Max(peak, Mathf.Abs(buffer[i]));
        float gain = 0.9f / peak;
        for (int i = 0; i < total; i++) buffer[i] *= gain;

        AudioClip clip = AudioClip.Create(clipName, total, 1, SampleRate, false);
        clip.SetData(buffer, 0);
        clips[track] = clip;
    }

    private static int TailSamples(int voice) => voice == VoicePad ? SampleRate / 3 : SampleRate / 8;

    /// <summary>
    /// Ajoute une note au tampon. L'index boucle sur la fin : les queues de notes retombent au début, sans clic à la reprise.
    /// </summary>
    private static void RenderNote(float[] buffer, Note note, int start, int length, System.Random random)
    {
        float omega = 2f * Mathf.PI * note.frequency / SampleRate;
        float lowPass = 0f;
        float previous = 0f;

        for (int i = 0; i < length; i++)
        {
            float t = (float)i / SampleRate;
            float progress = (float)i / length;
            float sample;

            switch (note.voice)
            {
                case VoicePad:
                    // Deux oscillateurs légèrement désaccordés, attaque et relâche lentes
                    float padEnvelope = Mathf.Min(1f, t * 3f) * Mathf.Min(1f, (1f - progress) * 5f);
                    float pad = Mathf.Sin(omega * i) + Mathf.Sin(omega * 1.004f * i) + 0.3f * Mathf.Sin(omega * 2f * i);
                    sample = pad * 0.4f * padEnvelope;
                    break;

                case VoiceBass:
                    float bassPhase = omega * i;
                    sample = (Mathf.Sin(bassPhase) + 0.45f * Mathf.Sin(bassPhase * 2f) + 0.2f * Mathf.Sin(bassPhase * 3f))
                             * Mathf.Exp(-5f * progress) * Mathf.Min(1f, i / 60f);
                    break;

                case VoiceArp:
                    float arpPhase = omega * i;
                    sample = (Mathf.Sin(arpPhase) > 0f ? 0.5f : -0.5f) + 0.5f * Mathf.Sin(arpPhase);
                    sample *= Mathf.Exp(-9f * progress) * Mathf.Min(1f, i / 40f);
                    break;

                case VoiceKick:
                    float kickFrequency = 45f + 90f * Mathf.Exp(-t * 28f);
                    sample = Mathf.Sin(2f * Mathf.PI * kickFrequency * t) * Mathf.Exp(-t * 14f);
                    break;

                case VoiceSnare:
                    float snareNoise = (float)random.NextDouble() * 2f - 1f;
                    sample = (snareNoise * 0.8f + 0.4f * Mathf.Sin(2f * Mathf.PI * 190f * t)) * Mathf.Exp(-t * 20f);
                    break;

                default:
                    // Charleston : bruit dont on ne garde que les aigus
                    float hatNoise = (float)random.NextDouble() * 2f - 1f;
                    lowPass += (hatNoise - lowPass) * 0.4f;
                    sample = (hatNoise - lowPass - previous * 0.1f) * Mathf.Exp(-t * 90f);
                    previous = sample;
                    break;
            }

            buffer[(start + i) % buffer.Length] += sample * note.gain;
        }
    }

    #endregion
}
