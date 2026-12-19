using System.Collections.Generic;
using UnityEngine;

/// <summary>Mixes deaths across the horde, including kills spread over several physics steps.</summary>
[System.Serializable]
public sealed class HordeDeathAudio
{
    [Tooltip("Deaths within this many seconds share one burst, even across frames.")]
    [SerializeField, Range(.1f, .3f)] private float burstWindow = .15f;
    [Tooltip("Spacing between the three layers. The first plays immediately.")]
    [SerializeField, Range(.02f, .05f)] private float layerSpacing = .045f;
    [Tooltip("Isolated kills always use the prefab volume.")]
    [SerializeField, Range(0f, 1f)] private float burstLeadVolume = .78f;
    [SerializeField, Range(0f, 1f)] private float secondKillVolume = .52f;
    [SerializeField, Range(0f, 1f)] private float fifthKillVolume = .37f;

    private struct Death
    {
        public AudioClip clip;
        public Vector3 position;
        public float volume, range, audibility;
        public int priority;
    }

    private readonly AudioSource[] voices = new AudioSource[9];
    private readonly List<Death> pending = new List<Death>(256);
    private double burstStart;
    private int kills, layers;
    private float burstGain;
    private AudioClip lead;

    public void Initialize(Transform parent)
    {
        for (int i = 0; i < voices.Length; i++)
        {
            var speaker = new GameObject("Enemy Death " + i);
            speaker.transform.SetParent(parent, false);
            var voice = speaker.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.spatialBlend = 1f;
            voice.dopplerLevel = 0f;
            voice.rolloffMode = AudioRolloffMode.Linear;
            voice.minDistance = 1f;
            voices[i] = voice;
        }
    }

    public void Queue(AudioClip clip, Vector3 position, float volume, float range = 50f, int priority = 100)
    {
        if (clip == null || volume <= 0f) return;
        pending.Add(new Death { clip = clip, position = position, volume = volume, range = range, priority = priority });
    }

    public void Flush(Transform player)
    {
        if (pending.Count == 0) return;
        double now = AudioSettings.dspTime;
        if (layers == 3 && now - burstStart < burstWindow)
        {
            pending.Clear();
            return;
        }

        // Match the source's linear falloff. Distant kills must not consume nearby voices.
        Camera camera = Camera.main;
        Vector3 listener = camera != null ? camera.transform.position :
            player != null ? player.position : pending[0].position;
        int audible = 0;
        for (int i = 0; i < pending.Count; i++)
        {
            Death death = pending[i];
            float distance = Vector3.Distance(listener, death.position);
            if (distance >= death.range) continue;
            death.audibility = death.volume * Mathf.InverseLerp(death.range, 1f, distance);
            pending[audible++] = death;
        }

        if (audible > 0)
        {
            if (kills == 0 || now - burstStart >= burstWindow)
            {
                burstStart = now;
                kills = layers = 0;
                lead = null;
                // Leave headroom for tails from earlier blasts without cutting them off.
                int active = 0;
                foreach (var voice in voices)
                    if (voice.isPlaying) active++;
                burstGain = 1f / Mathf.Sqrt(1f + active * .5f);
            }

            kills += audible;
            int wanted = kills >= 5 ? 3 : kills >= 2 ? 2 : 1;
            foreach (var voice in voices)
            {
                if (layers >= wanted || audible == 0) break;
                if (voice.isPlaying) continue;

                // Prefer a different bot sound for the second layer if it is close enough.
                int best = 0;
                float bestScore = -1f;
                for (int i = 0; i < audible; i++)
                {
                    Death candidate = pending[i];
                    float score = candidate.audibility * (layers == 1 && candidate.clip != lead ? 1.5f : 1f);
                    if (score <= bestScore) continue;
                    best = i;
                    bestScore = score;
                }
                Death selected = pending[best];
                pending[best] = pending[--audible];
                if (layers == 0) lead = selected.clip;
                voice.transform.position = selected.position;
                voice.clip = selected.clip;
                voice.maxDistance = selected.range;
                voice.priority = selected.priority;
                voice.pitch = layers == 0 ? 1f : layers == 1 ? 1.07f : .89f;
                float gain = kills == 1 ? 1f : layers == 0 ? burstLeadVolume :
                    layers == 1 ? secondKillVolume : fifthKillVolume;
                voice.volume = selected.volume * burstGain * gain;
                double start = burstStart + layers * layerSpacing;
                if (start > now) voice.PlayScheduled(start);
                else voice.Play();
                layers++;
            }
        }
        pending.Clear();
    }

    public void Stop()
    {
        pending.Clear();
        kills = layers = 0;
        foreach (var voice in voices)
            if (voice != null) voice.Stop();
    }
}
