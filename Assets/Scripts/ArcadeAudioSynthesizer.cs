using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Synthétiseur audio rétro procédural 8-bit / Arcade pour SimonArcade.
/// Génère des bruitages et notes musicales pures sans dépendre de fichiers audio externes.
/// Compatible 100% WebGL et standalone.
/// </summary>
public class ArcadeAudioSynthesizer : MonoBehaviour
{
    public static ArcadeAudioSynthesizer Instance { get; private set; }

    [Header("Audio Sources")]
    [SerializeField] private AudioSource sfxSource;
    [SerializeField] private AudioSource toneSource;
    [SerializeField] private AudioSource voiceSource;

    [Header("Optionnel : Clips externes personnalisés")]
    public AudioClip[] customSlotTones; // Si assigné, remplace les sons procéduraux
    public AudioClip customErrorClip;
    public AudioClip customSuccessClip;
    public AudioClip customTwistClip;

    private const int SampleRate = 44100;
    private AudioClip[] proceduralSlotClips = new AudioClip[4];
    private AudioClip[] playerNoteClips = new AudioClip[4];
    private AudioClip twistRotateClip;
    private AudioClip twistSwapClip;
    private AudioClip tickClip;
    private AudioClip roundClearClip;
    private AudioClip comboClip;
    private AudioClip errorBuzzerClip;
    private AudioClip gameOverClip;
    private AudioClip countdownBeepClip;
    private AudioClip countdownGoClip;
    private AudioClip whooshClip;
    private AudioClip sabotageAlarmClip;
    private AudioClip blackoutClip;
    private AudioClip turboSabotageClip;
    private AudioClip splashClip;
    private AudioClip quackClip;
    private AudioClip duoSwitchClip;
    private AudioClip newRecordClip;
    private AudioClip letterMoveClip;
    private AudioClip letterConfirmClip;
    private AudioClip nameSubmitClip;

    // Le son suit le pitch de sa source en direct : chaque son à hauteur variable a besoin de sa propre source
    private const int PitchedSourceCount = 4;
    private readonly AudioSource[] pitchedSources = new AudioSource[PitchedSourceCount];
    private int nextPitchedSource;

    // Fréquences classiques d'arcade (Harmonie Simon / A Major: E4, A4, C#5, E5)
    private readonly float[] slotFrequencies = { 329.63f, 440.00f, 554.37f, 659.25f };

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

        // Création automatique des AudioSources si manquantes
        if (sfxSource == null)
        {
            sfxSource = gameObject.AddComponent<AudioSource>();
            sfxSource.playOnAwake = false;
        }
        if (toneSource == null)
        {
            toneSource = gameObject.AddComponent<AudioSource>();
            toneSource.playOnAwake = false;
        }
        if (voiceSource == null)
        {
            voiceSource = gameObject.AddComponent<AudioSource>();
            voiceSource.playOnAwake = false;
        }
        for (int i = 0; i < PitchedSourceCount; i++)
        {
            pitchedSources[i] = gameObject.AddComponent<AudioSource>();
            pitchedSources[i].playOnAwake = false;
        }

        GenerateProceduralClips();
    }

    private void GenerateProceduralClips()
    {
        // 1. Les 4 tonalités rétro du Simon
        for (int i = 0; i < 4; i++)
        {
            proceduralSlotClips[i] = CreateArcadeToneClip($"SlotTone_{i}", slotFrequencies[i], 0.35f, WaveType.RetroSquare);
            playerNoteClips[i] = CreatePluckClip($"PlayerNote_{i}", slotFrequencies[i], 0.28f);
        }

        // 2. Twist Rotate (Sweep de fréquence montant)
        twistRotateClip = CreateFrequencySweepClip("TwistRotate", 220f, 660f, 0.38f);

        // 3. Twist Swap (Glitch bicolore rapide)
        twistSwapClip = CreateFrequencySweepClip("TwistSwap", 550f, 220f, 0.32f);

        // 4. Tick de chrono (Clic sec et percutant)
        tickClip = CreateTickClip("TimerTick", 1200f, 0.04f);

        // 5. Fanfare de manche réussie (Arpège ascendant 4 notes)
        roundClearClip = CreateArpeggioClip("RoundClear", new[] { 523.25f, 659.25f, 783.99f, 1046.50f }, 0.09f);

        // 6. Combo / Bravo
        comboClip = CreateArpeggioClip("ComboCheer", new[] { 587.33f, 880.00f, 1174.66f }, 0.07f);

        // 7. Buzzer d'erreur (Triton dissonant à ondes en dents de scie)
        errorBuzzerClip = CreateDissonantBuzzerClip("ErrorBuzzer", 110f, 155.56f, 0.55f);

        // 8. Game Over (Arpège descendant mélancolique)
        gameOverClip = CreateArpeggioClip("GameOver", new[] { 440f, 392f, 349.23f, 261.63f, 196f }, 0.16f);

        // 9. Countdown
        countdownBeepClip = CreateArcadeToneClip("CountdownBeep", 600f, 0.12f, WaveType.Sine);
        countdownGoClip = CreateArpeggioClip("CountdownGo", new[] { 523.25f, 1046.50f }, 0.15f);

        // 10. Souffle des twists (s'ajoute aux sweeps)
        whooshClip = CreateWhooshClip("Whoosh", 0.4f);

        // 11. Sabotages : sirène, montée turbo, coupure de courant
        sabotageAlarmClip = CreateSirenClip("SabotageAlarm", 660f, 880f, 0.7f);
        turboSabotageClip = CreateFrequencySweepClip("TurboSabotage", 200f, 1400f, 0.4f);
        blackoutClip = CreateFrequencySweepClip("Blackout", 420f, 40f, 0.65f);

        splashClip = CreateWhooshClip("Splash", 0.5f);
        quackClip = CreateSirenClip("Quack", 290f, 430f, 0.4f);

        // 12. Passage de relais en Duo et nouveau record
        duoSwitchClip = CreateArpeggioClip("DuoSwitch", new[] { 659.25f, 880f }, 0.1f);
        newRecordClip = CreateArpeggioClip("NewRecord", new[] { 523.25f, 659.25f, 783.99f, 1046.50f, 783.99f, 1046.50f, 1318.51f }, 0.12f);

        // 13. Saisie du nom
        letterMoveClip = CreateTickClip("LetterMove", 900f, 0.03f);
        letterConfirmClip = CreateArcadeToneClip("LetterConfirm", 880f, 0.1f, WaveType.RetroSquare);
        nameSubmitClip = CreateArpeggioClip("NameSubmit", new[] { 659.25f, 880f, 1108.73f, 1318.51f }, 0.08f);
    }

    /// <summary>
    /// Joue un son à une hauteur donnée sur une source libre, sans toucher aux autres sons en cours
    /// </summary>
    private void PlayPitched(AudioClip clip, float pitch, float volume)
    {
        AudioSource source = pitchedSources[nextPitchedSource];
        nextPitchedSource = (nextPitchedSource + 1) % PitchedSourceCount;
        source.clip = clip;
        source.pitch = pitch;
        source.volume = volume;
        source.Play();
    }

    #region Play Methods

    public void PlaySlotTone(int slotIndex, float duration = 0.3f)
    {
        if (slotIndex < 0 || slotIndex >= 4) return;

        if (customSlotTones != null && customSlotTones.Length > slotIndex && customSlotTones[slotIndex] != null)
        {
            toneSource.PlayOneShot(customSlotTones[slotIndex]);
            return;
        }

        if (proceduralSlotClips[slotIndex] != null)
        {
            toneSource.pitch = 1.0f;
            toneSource.PlayOneShot(proceduralSlotClips[slotIndex], 0.85f);
        }
    }

    /// <summary>
    /// Note jouée par le joueur : même hauteur que le quadrant, mais attaque plus franche que pendant la démonstration
    /// </summary>
    public void PlayPlayerNote(int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= 4) return;

        if (customSlotTones != null && customSlotTones.Length > slotIndex && customSlotTones[slotIndex] != null)
        {
            toneSource.PlayOneShot(customSlotTones[slotIndex]);
            return;
        }

        if (playerNoteClips[slotIndex] != null)
            toneSource.PlayOneShot(playerNoteClips[slotIndex], 0.9f);
    }

    public void PlayTwistSound(bool isSwap)
    {
        if (customTwistClip != null)
        {
            sfxSource.PlayOneShot(customTwistClip);
            return;
        }

        AudioClip clip = isSwap ? twistSwapClip : twistRotateClip;
        if (clip != null) sfxSource.PlayOneShot(clip, 0.8f);
        if (whooshClip != null) PlayPitched(whooshClip, isSwap ? 1.3f : 0.9f, 0.55f);
    }

    public void PlayTick(float pitch = 1.0f)
    {
        if (tickClip == null) return;
        PlayPitched(tickClip, Mathf.Clamp(pitch, 0.8f, 2.0f), 0.6f);
    }

    public void PlayRoundClear(int combo = 1)
    {
        if (customSuccessClip != null)
        {
            sfxSource.PlayOneShot(customSuccessClip);
            return;
        }

        if (roundClearClip != null)
            PlayPitched(roundClearClip, 1.0f + Mathf.Min(0.4f, combo * 0.05f), 0.9f);
    }

    public void PlayComboBonus(int comboCount)
    {
        if (comboClip != null)
            PlayPitched(comboClip, 1.0f + Mathf.Clamp((comboCount - 1) * 0.1f, 0f, 0.6f), 0.75f);
    }

    public void PlayErrorBuzzer()
    {
        if (customErrorClip != null)
        {
            sfxSource.PlayOneShot(customErrorClip);
            return;
        }

        if (errorBuzzerClip != null)
        {
            sfxSource.pitch = 1.0f;
            sfxSource.PlayOneShot(errorBuzzerClip, 1.0f);
        }
    }

    public void PlayGameOver()
    {
        if (gameOverClip != null)
        {
            sfxSource.pitch = 1.0f;
            sfxSource.PlayOneShot(gameOverClip, 0.9f);
        }
    }

    public void PlayCountdown(bool isGo)
    {
        AudioClip clip = isGo ? countdownGoClip : countdownBeepClip;
        if (clip != null) sfxSource.PlayOneShot(clip, 0.85f);
    }

    public void PlayMenuNavigate()
    {
        if (tickClip != null) PlayPitched(tickClip, 1.6f, 0.4f);
    }

    public void PlayMenuSelect()
    {
        if (countdownGoClip != null) PlayPitched(countdownGoClip, 1.2f, 0.7f);
    }

    public void PlaySabotageAlarm()
    {
        if (sabotageAlarmClip != null) sfxSource.PlayOneShot(sabotageAlarmClip, 0.75f);
    }

    public void PlayTurboSabotage()
    {
        if (turboSabotageClip != null) sfxSource.PlayOneShot(turboSabotageClip, 0.8f);
    }

    public void PlayBlackout()
    {
        if (blackoutClip != null) sfxSource.PlayOneShot(blackoutClip, 0.9f);
    }

    public void PlaySplash()
    {
        if (splashClip != null) PlayPitched(splashClip, 0.6f, 0.9f);
    }

    public void PlayQuack()
    {
        if (quackClip != null) PlayPitched(quackClip, 0.9f, 0.7f);
    }

    public void PlayDuoSwitch()
    {
        if (duoSwitchClip != null) sfxSource.PlayOneShot(duoSwitchClip, 0.75f);
    }

    public void PlayNewRecord()
    {
        if (newRecordClip != null) sfxSource.PlayOneShot(newRecordClip, 0.9f);
    }

    public void PlayLetterMove()
    {
        if (letterMoveClip != null) sfxSource.PlayOneShot(letterMoveClip, 0.45f);
    }

    public void PlayLetterConfirm()
    {
        if (letterConfirmClip != null) sfxSource.PlayOneShot(letterConfirmClip, 0.6f);
    }

    public void PlayNameSubmit()
    {
        if (nameSubmitClip != null) sfxSource.PlayOneShot(nameSubmitClip, 0.8f);
    }

    #endregion

    #region Procedural Audio Generators

    private enum WaveType { Sine, Square, RetroSquare, Sawtooth }

    private AudioClip CreateArcadeToneClip(string name, float freq, float duration, WaveType wave)
    {
        int sampleCount = (int)(SampleRate * duration);
        float[] samples = new float[sampleCount];

        for (int i = 0; i < sampleCount; i++)
        {
            float t = (float)i / SampleRate;
            float progress = (float)i / sampleCount;

            // Enveloppe ADSR simple : Attaque très rapide (5ms), decay exponentiel
            float envelope;
            float attackSamples = SampleRate * 0.006f;
            if (i < attackSamples)
                envelope = (float)i / attackSamples;
            else
                envelope = Mathf.Exp(-3.2f * progress);

            float rawSample = 0f;
            float phase = 2f * Mathf.PI * freq * t;

            switch (wave)
            {
                case WaveType.Sine:
                    rawSample = Mathf.Sin(phase);
                    break;
                case WaveType.RetroSquare:
                    // Carrée adoucie avec harmonique pour son d'arcade typique
                    rawSample = Mathf.Sin(phase) > 0 ? 0.65f : -0.65f;
                    rawSample += 0.25f * Mathf.Sin(phase * 2f);
                    break;
                case WaveType.Square:
                    rawSample = Mathf.Sign(Mathf.Sin(phase)) * 0.7f;
                    break;
                case WaveType.Sawtooth:
                    rawSample = (2f * ((freq * t) - Mathf.Floor(freq * t + 0.5f))) * 0.7f;
                    break;
            }

            samples[i] = rawSample * envelope * 0.8f;
        }

        AudioClip clip = AudioClip.Create(name, sampleCount, 1, SampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private AudioClip CreateFrequencySweepClip(string name, float startFreq, float endFreq, float duration)
    {
        int sampleCount = (int)(SampleRate * duration);
        float[] samples = new float[sampleCount];
        float phase = 0f;

        for (int i = 0; i < sampleCount; i++)
        {
            float progress = (float)i / sampleCount;
            float currentFreq = Mathf.Lerp(startFreq, endFreq, progress);
            phase += 2f * Mathf.PI * currentFreq / SampleRate;

            float envelope = Mathf.Sin(progress * Mathf.PI); // Enveloppe en cloche
            float sample = Mathf.Sin(phase) * 0.7f + (Mathf.Sin(phase * 2f) * 0.2f);

            samples[i] = sample * envelope * 0.75f;
        }

        AudioClip clip = AudioClip.Create(name, sampleCount, 1, SampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private AudioClip CreateTickClip(string name, float freq, float duration)
    {
        int sampleCount = (int)(SampleRate * duration);
        float[] samples = new float[sampleCount];

        for (int i = 0; i < sampleCount; i++)
        {
            float progress = (float)i / sampleCount;
            float envelope = Mathf.Exp(-18f * progress);
            float sample = Mathf.Sin(2f * Mathf.PI * freq * ((float)i / SampleRate));
            samples[i] = sample * envelope * 0.6f;
        }

        AudioClip clip = AudioClip.Create(name, sampleCount, 1, SampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private AudioClip CreateArpeggioClip(string name, float[] notes, float noteDuration)
    {
        int totalSamples = (int)(SampleRate * noteDuration * notes.Length);
        float[] samples = new float[totalSamples];
        int noteSamples = (int)(SampleRate * noteDuration);

        for (int n = 0; n < notes.Length; n++)
        {
            float freq = notes[n];
            int offset = n * noteSamples;

            for (int i = 0; i < noteSamples; i++)
            {
                float t = (float)i / SampleRate;
                float progress = (float)i / noteSamples;
                float envelope = (i < 0.005f * SampleRate) ? (i / (0.005f * SampleRate)) : Mathf.Exp(-4.0f * progress);
                float phase = 2f * Mathf.PI * freq * t;

                // Son arcade brillant : Fondamentale + 2e harmonique
                float sample = (Mathf.Sin(phase) * 0.6f + Mathf.Sin(phase * 2f) * 0.3f);
                samples[offset + i] = sample * envelope * 0.8f;
            }
        }

        AudioClip clip = AudioClip.Create(name, totalSamples, 1, SampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private AudioClip CreatePluckClip(string name, float freq, float duration)
    {
        int sampleCount = (int)(SampleRate * duration);
        float[] samples = new float[sampleCount];

        for (int i = 0; i < sampleCount; i++)
        {
            float t = (float)i / SampleRate;
            float progress = (float)i / sampleCount;
            float phase = 2f * Mathf.PI * freq * t;

            // Fondamentale, octave et quinte de l'octave : les aigus retombent plus vite que la note
            float body = Mathf.Sin(phase) * Mathf.Exp(-4f * progress);
            float octave = 0.55f * Mathf.Sin(phase * 2f) * Mathf.Exp(-7f * progress);
            float sparkle = 0.3f * Mathf.Sin(phase * 3f) * Mathf.Exp(-14f * progress);
            float attack = Mathf.Min(1f, i / (SampleRate * 0.002f));

            samples[i] = (body + octave + sparkle) * attack * 0.55f;
        }

        AudioClip clip = AudioClip.Create(name, sampleCount, 1, SampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private AudioClip CreateWhooshClip(string name, float duration)
    {
        int sampleCount = (int)(SampleRate * duration);
        float[] samples = new float[sampleCount];
        var random = new System.Random(7);
        float filtered = 0f;

        for (int i = 0; i < sampleCount; i++)
        {
            float progress = (float)i / sampleCount;

            // Bruit filtré dont le filtre s'ouvre puis se referme avec l'enveloppe
            float envelope = Mathf.Sin(progress * Mathf.PI);
            float noise = (float)random.NextDouble() * 2f - 1f;
            filtered += (noise - filtered) * (0.03f + 0.25f * envelope);
            samples[i] = filtered * envelope * 1.6f;
        }

        AudioClip clip = AudioClip.Create(name, sampleCount, 1, SampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private AudioClip CreateSirenClip(string name, float lowFreq, float highFreq, float duration)
    {
        int sampleCount = (int)(SampleRate * duration);
        float[] samples = new float[sampleCount];
        float phase = 0f;

        for (int i = 0; i < sampleCount; i++)
        {
            float t = (float)i / SampleRate;
            float progress = (float)i / sampleCount;

            // Alterne entre les deux notes 6 fois par seconde
            float freq = Mathf.Sin(2f * Mathf.PI * 6f * t) > 0f ? highFreq : lowFreq;
            phase += 2f * Mathf.PI * freq / SampleRate;

            float envelope = Mathf.Min(1f, progress * 40f) * Mathf.Min(1f, (1f - progress) * 8f);
            float sample = (Mathf.Sin(phase) > 0f ? 0.55f : -0.55f) + 0.25f * Mathf.Sin(phase * 2f);
            samples[i] = sample * envelope * 0.7f;
        }

        AudioClip clip = AudioClip.Create(name, sampleCount, 1, SampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private AudioClip CreateDissonantBuzzerClip(string name, float freq1, float freq2, float duration)
    {
        int sampleCount = (int)(SampleRate * duration);
        float[] samples = new float[sampleCount];

        for (int i = 0; i < sampleCount; i++)
        {
            float t = (float)i / SampleRate;
            float progress = (float)i / sampleCount;

            // Tremolo rapide à 25 Hz
            float tremolo = 0.8f + 0.2f * Mathf.Sin(2f * Mathf.PI * 25f * t);
            float envelope = Mathf.Exp(-1.8f * progress);

            // Combinaison de deux ondes en dents de scie dissonantes
            float saw1 = 2f * ((freq1 * t) - Mathf.Floor(freq1 * t + 0.5f));
            float saw2 = 2f * ((freq2 * t) - Mathf.Floor(freq2 * t + 0.5f));

            samples[i] = (saw1 + saw2) * 0.5f * tremolo * envelope * 0.9f;
        }

        AudioClip clip = AudioClip.Create(name, sampleCount, 1, SampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    #endregion
}
