using System;
using System.Collections.Generic;

namespace ShapeOfDreamsDreamSight.Core
{
    public enum CrisisAudioCue
    {
        OspTriggered = 0,
        OspBlocked = 1,
        FatalCurse = 2,
        HardCc = 3,
        LowHp = 4,
        PillarSpawn = 5
    }

    /// <summary>
    /// Anti-spam global and per-cue cooldown gate for Audio Coach alerts.
    /// </summary>
    public sealed class AudioCooldownGate
    {
        public const float GlobalMinGapSeconds = 0.18f;

        private readonly Dictionary<CrisisAudioCue, float> _lastPlayed = new Dictionary<CrisisAudioCue, float>();
        private float _lastAnyPlayed = -100f;

        public void Reset()
        {
            _lastPlayed.Clear();
            _lastAnyPlayed = -100f;
        }

        public static float GetDefaultCooldown(CrisisAudioCue cue)
        {
            switch (cue)
            {
                case CrisisAudioCue.OspTriggered: return 1.5f;
                case CrisisAudioCue.OspBlocked: return 6.0f;
                case CrisisAudioCue.FatalCurse: return 3.0f;
                case CrisisAudioCue.HardCc: return 2.5f;
                case CrisisAudioCue.LowHp: return 5.0f;
                case CrisisAudioCue.PillarSpawn: return 4.0f;
                default: return 2.0f;
            }
        }

        public bool TryAcquire(CrisisAudioCue cue, float unscaledTime, bool bypassCooldown)
        {
            if (bypassCooldown)
            {
                _lastPlayed[cue] = unscaledTime;
                _lastAnyPlayed = unscaledTime;
                return true;
            }

            if (unscaledTime - _lastAnyPlayed < GlobalMinGapSeconds)
            {
                return false;
            }

            float prev;
            if (_lastPlayed.TryGetValue(cue, out prev))
            {
                if (unscaledTime - prev < GetDefaultCooldown(cue))
                {
                    return false;
                }
            }

            _lastPlayed[cue] = unscaledTime;
            _lastAnyPlayed = unscaledTime;
            return true;
        }
    }

    /// <summary>
    /// Pure-C# 44.1kHz mono PCM ADSR waveform synthesizer for DreamSight's zero-AssetBundle Audio Coach.
    /// Produces clean, zero-DC, peak-limited (<= 0.90) tactical tones.
    /// </summary>
    public static class AudioSynthCore
    {
        public const int SampleRate = 44100;
        public const float MaxSafePeak = 0.90f;

        public static string GetCueBasename(CrisisAudioCue cue)
        {
            switch (cue)
            {
                case CrisisAudioCue.OspTriggered: return "osp-triggered";
                case CrisisAudioCue.OspBlocked: return "osp-blocked";
                case CrisisAudioCue.FatalCurse: return "fatal-curse";
                case CrisisAudioCue.HardCc: return "hard-cc";
                case CrisisAudioCue.LowHp: return "low-hp";
                case CrisisAudioCue.PillarSpawn: return "pillar-spawn";
                default: return "alert";
            }
        }

        public static float[] Synthesize(CrisisAudioCue cue)
        {
            float[] raw;
            switch (cue)
            {
                case CrisisAudioCue.OspTriggered:
                    // Crystalline ascending protective chime (A5 -> E6 -> A6)
                    raw = BuildMultiNote(0.28f, new NoteSpec[]
                    {
                        new NoteSpec(0.00f, 0.14f, 880.0f, 0.50f, 0.25f),
                        new NoteSpec(0.05f, 0.16f, 1318.5f, 0.45f, 0.20f),
                        new NoteSpec(0.11f, 0.17f, 1760.0f, 0.40f, 0.15f)
                    });
                    break;

                case CrisisAudioCue.OspBlocked:
                    // Urgent low brass-like double pulse (D3 -> C3)
                    raw = BuildMultiNote(0.32f, new NoteSpec[]
                    {
                        new NoteSpec(0.00f, 0.13f, 293.66f, 0.55f, 0.35f),
                        new NoteSpec(0.16f, 0.15f, 261.63f, 0.60f, 0.35f)
                    });
                    break;

                case CrisisAudioCue.FatalCurse:
                    // Distinct descending minor-second warning chime (F5 -> E5 -> B4)
                    raw = BuildMultiNote(0.38f, new NoteSpec[]
                    {
                        new NoteSpec(0.00f, 0.14f, 698.46f, 0.48f, 0.28f),
                        new NoteSpec(0.10f, 0.15f, 659.25f, 0.48f, 0.25f),
                        new NoteSpec(0.20f, 0.18f, 493.88f, 0.52f, 0.22f)
                    });
                    break;

                case CrisisAudioCue.HardCc:
                    // Crisp short metallic ping (C6)
                    raw = BuildMultiNote(0.16f, new NoteSpec[]
                    {
                        new NoteSpec(0.00f, 0.15f, 1046.50f, 0.55f, 0.32f),
                        new NoteSpec(0.00f, 0.08f, 1567.98f, 0.30f, 0.10f)
                    });
                    break;

                case CrisisAudioCue.LowHp:
                    // Soft double heartbeat thump (110Hz -> 92Hz)
                    raw = BuildMultiNote(0.26f, new NoteSpec[]
                    {
                        new NoteSpec(0.00f, 0.09f, 118.0f, 0.65f, 0.18f),
                        new NoteSpec(0.13f, 0.11f, 96.0f, 0.70f, 0.18f)
                    });
                    break;

                case CrisisAudioCue.PillarSpawn:
                    // Bright sonar harmonic ping (G5 -> D6)
                    raw = BuildMultiNote(0.26f, new NoteSpec[]
                    {
                        new NoteSpec(0.00f, 0.12f, 783.99f, 0.48f, 0.20f),
                        new NoteSpec(0.09f, 0.17f, 1174.66f, 0.45f, 0.16f)
                    });
                    break;

                default:
                    raw = BuildMultiNote(0.18f, new NoteSpec[]
                    {
                        new NoteSpec(0.00f, 0.18f, 660.0f, 0.50f, 0.15f)
                    });
                    break;
            }

            NormalizeAndRemoveDc(raw, 0.80f);
            return raw;
        }

        private struct NoteSpec
        {
            public float StartSec;
            public float DurationSec;
            public float FreqHz;
            public float Gain;
            public float Harmonic2Ratio;

            public NoteSpec(float startSec, float durationSec, float freqHz, float gain, float harmonic2Ratio)
            {
                StartSec = startSec;
                DurationSec = durationSec;
                FreqHz = freqHz;
                Gain = gain;
                Harmonic2Ratio = harmonic2Ratio;
            }
        }

        private static float[] BuildMultiNote(float totalDurationSec, NoteSpec[] notes)
        {
            int count = Math.Max(64, (int)Math.Round(totalDurationSec * SampleRate));
            float[] buf = new float[count];
            const double TwoPi = Math.PI * 2.0;

            for (int n = 0; n < notes.Length; n++)
            {
                NoteSpec spec = notes[n];
                int startIdx = Math.Max(0, (int)Math.Round(spec.StartSec * SampleRate));
                int len = Math.Max(1, (int)Math.Round(spec.DurationSec * SampleRate));
                int endIdx = Math.Min(count, startIdx + len);
                float attackSamples = Math.Max(16f, len * 0.08f);
                float releaseSamples = Math.Max(32f, len * 0.45f);

                for (int i = startIdx; i < endIdx; i++)
                {
                    int local = i - startIdx;
                    float env = 1f;
                    if (local < attackSamples)
                    {
                        env = local / attackSamples;
                    }
                    else
                    {
                        int rem = len - local;
                        if (rem < releaseSamples)
                        {
                            float r = rem / releaseSamples;
                            env = r * r;
                        }
                    }

                    double t = (double)local / SampleRate;
                    double s1 = Math.Sin(TwoPi * spec.FreqHz * t);
                    double s2 = spec.Harmonic2Ratio > 0f ? Math.Sin(TwoPi * (spec.FreqHz * 2.0) * t) * spec.Harmonic2Ratio : 0.0;
                    buf[i] += (float)((s1 + s2) * spec.Gain * env);
                }
            }

            return buf;
        }

        private static void NormalizeAndRemoveDc(float[] samples, float targetPeak)
        {
            if (samples == null || samples.Length == 0) return;

            double sum = 0.0;
            for (int i = 0; i < samples.Length; i++) sum += samples[i];
            float mean = (float)(sum / samples.Length);

            float peak = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float v = samples[i] - mean;
                samples[i] = v;
                float av = Math.Abs(v);
                if (av > peak) peak = av;
            }

            float cap = Math.Min(MaxSafePeak, targetPeak);
            if (peak > 0.0001f)
            {
                float scale = cap / peak;
                for (int i = 0; i < samples.Length; i++)
                {
                    float v = samples[i] * scale;
                    // Soft-clip safety
                    if (v > MaxSafePeak) v = MaxSafePeak;
                    else if (v < -MaxSafePeak) v = -MaxSafePeak;
                    samples[i] = v;
                }
            }
        }
    }
}
