using System;
using System.Collections.Generic;
using PhysioVR.Contracts;
using UnityEngine;

namespace PhysioVR.Core
{
    /// <summary>
    /// The patient's sounds: short tones made in code, one for each <see cref="Cue"/>.
    /// Rising means right, falling means missed or stopped. Over Meta Link, Unity plays them on the
    /// headset's own audio device, whatever the Windows default speaker is.
    /// </summary>
    public sealed class Sounds
    {
        const int Rate = 48000;
        const float FadeS = 0.005f; // without it a tone starts and ends with a click

        readonly AudioSource source;
        readonly Dictionary<Cue, AudioClip> clips = new Dictionary<Cue, AudioClip>();

        /// <summary>0 to 1.</summary>
        public float Volume = 0.7f;

        public Sounds(GameObject host)
        {
            source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0; // the same in both ears wherever the head points
            foreach (Cue cue in Enum.GetValues(typeof(Cue)))
            {
                var samples = Samples(cue);
                var clip = AudioClip.Create(cue.ToString(), samples.Length, 1, Rate, false);
                clip.SetData(samples, 0);
                clips[cue] = clip;
            }
        }

        public void Play(Cue cue)
        {
            if (Volume > 0) source.PlayOneShot(clips[cue], Volume);
        }

        // Pitch in hertz (0 = silence), length in seconds.
        static (float hz, float seconds)[] Notes(Cue cue)
        {
            switch (cue)
            {
                case Cue.Tick: return new[] { (520f, 0.08f) };
                case Cue.Go: return new[] { (784f, 0.22f) };
                case Cue.NewTarget: return new[] { (660f, 0.11f) };
                case Cue.OnTarget: return new[] { (1320f, 0.07f) };
                case Cue.Success: return new[] { (784f, 0.09f), (1175f, 0.17f) };
                case Cue.Miss: return new[] { (294f, 0.16f), (220f, 0.22f) };
                case Cue.Warning: return new[] { (440f, 0.13f), (0f, 0.08f), (440f, 0.13f) };
                case Cue.Paused: return new[] { (494f, 0.15f), (370f, 0.22f) };
                default: return new[] { (523f, 0.12f), (659f, 0.12f), (784f, 0.12f), (1047f, 0.24f) }; // Done
            }
        }

        public static float[] Samples(Cue cue)
        {
            float level = cue == Cue.OnTarget ? 0.3f : cue == Cue.NewTarget || cue == Cue.Tick ? 0.45f : 0.6f;
            var samples = new List<float>();
            foreach (var (hz, seconds) in Notes(cue))
            {
                int count = (int)(Rate * seconds), fade = (int)(Rate * FadeS);
                for (int i = 0; i < count; i++)
                {
                    float envelope = Mathf.Min(1, Mathf.Min(i, count - 1 - i) / (float)fade);
                    samples.Add(level * envelope * Mathf.Sin(2 * Mathf.PI * hz * i / Rate));
                }
            }
            return samples.ToArray();
        }
    }
}
