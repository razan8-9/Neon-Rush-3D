using UnityEngine;

namespace NeonRush.Gameplay
{
    /// <summary>
    /// Tiny procedural sound effects: sine sweeps generated into AudioClips
    /// at startup, so the project needs no imported audio assets.
    /// </summary>
    public sealed class SoundSynth : MonoBehaviour
    {
        private AudioSource _source;
        private AudioClip _coin;
        private AudioClip _jump;
        private AudioClip _slide;
        private AudioClip _nearMiss;
        private AudioClip _crash;
        private AudioClip _click;

        public bool Muted { get; private set; }

        private void Awake()
        {
            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _coin = Sweep(1180f, 1760f, 0.14f, 0.35f);
            _jump = Sweep(420f, 840f, 0.18f, 0.25f);
            _slide = Sweep(600f, 240f, 0.2f, 0.2f);
            _nearMiss = Sweep(880f, 1320f, 0.12f, 0.3f);
            _crash = Sweep(220f, 55f, 0.45f, 0.5f);
            _click = Sweep(700f, 700f, 0.06f, 0.25f);
        }

        public void ToggleMute()
        {
            Muted = !Muted;
            if (_source != null) _source.mute = Muted;
        }

        public void Coin() { Play(_coin); }
        public void Jump() { Play(_jump); }
        public void Slide() { Play(_slide); }
        public void NearMiss() { Play(_nearMiss); }
        public void Crash() { Play(_crash); }
        public void Click() { Play(_click); }

        private void Play(AudioClip clip)
        {
            if (!Muted && _source != null && clip != null)
                _source.PlayOneShot(clip);
        }

        private static AudioClip Sweep(float fromHz, float toHz, float seconds, float volume)
        {
            const int sampleRate = 44100;
            int count = Mathf.Max(1, (int)(sampleRate * seconds));
            var samples = new float[count];
            float phase = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / count;
                float frequency = Mathf.Lerp(fromHz, toHz, t);
                phase += 2f * Mathf.PI * frequency / sampleRate;
                float envelope = 1f - t * t; // smooth decay, no clicks
                samples[i] = Mathf.Sin(phase) * volume * envelope;
            }
            AudioClip clip = AudioClip.Create("synth", count, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
