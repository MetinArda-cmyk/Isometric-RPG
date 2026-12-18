using UnityEngine;

namespace IsometricRPG.AI
{
    /// <summary>
    /// Generates and plays procedural alert/whistle sound cues without requiring external audio assets.
    /// </summary>
    public static class SoundCueUtility
    {
        private static AudioClip _alertClip;
        private static AudioClip _corpseAlarmClip;
        private static AudioClip _footstepClip;

        public static void PlayAlertWhistle(Vector3 position, float volume = 0.75f)
        {
            if (_alertClip == null)
            {
                _alertClip = CreateTwoToneClip("ProceduralAlertWhistle", 0.42f, 880f, 1174.66f);
            }

            AudioSource.PlayClipAtPoint(_alertClip, position, volume);
        }

        public static void PlayCorpseAlarm(Vector3 position, float volume = 0.7f)
        {
            if (_corpseAlarmClip == null)
            {
                _corpseAlarmClip = CreateTwoToneClip("ProceduralCorpseAlarm", 0.55f, 523.25f, 659.25f);
            }

            AudioSource.PlayClipAtPoint(_corpseAlarmClip, position, volume);
        }

        public static void PlaySprintFootstep(Vector3 position, float volume = 0.35f)
        {
            if (_footstepClip == null)
            {
                _footstepClip = CreateFootstepClip("ProceduralSprintFootstep", 0.08f);
            }

            AudioSource.PlayClipAtPoint(_footstepClip, position, volume);
        }

        private static AudioClip CreateFootstepClip(string clipName, float durationSeconds)
        {
            const int sampleRate = 44100;
            int sampleCount = Mathf.CeilToInt(sampleRate * durationSeconds);
            float[] samples = new float[sampleCount];

            for (int i = 0; i < sampleCount; i++)
            {
                float progress = i / (float)Mathf.Max(1, sampleCount);
                float env = Mathf.Pow(1f - progress, 2.5f);
                float t = i / (float)sampleRate;
                float thud = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(150f, 65f, progress) * t);
                samples[i] = thud * env * 0.55f;
            }

            AudioClip clip = AudioClip.Create(clipName, sampleCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioClip CreateTwoToneClip(string clipName, float durationSeconds, float freqA, float freqB)
        {
            const int sampleRate = 44100;
            int sampleCount = Mathf.CeilToInt(sampleRate * durationSeconds);
            float[] samples = new float[sampleCount];

            int halfPoint = sampleCount / 2;
            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)sampleRate;
                float freq = i < halfPoint ? freqA : freqB;

                // Smooth attack/release envelope to avoid clicks
                float env = 1f;
                float localProgress = i < halfPoint
                    ? i / (float)Mathf.Max(1, halfPoint)
                    : (i - halfPoint) / (float)Mathf.Max(1, sampleCount - halfPoint);

                if (localProgress < 0.08f) env = localProgress / 0.08f;
                else if (localProgress > 0.75f) env = Mathf.Clamp01((1f - localProgress) / 0.25f);

                float wave = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.75f
                           + Mathf.Sin(2f * Mathf.PI * (freq * 2f) * t) * 0.15f;
                samples[i] = wave * env * 0.45f;
            }

            AudioClip clip = AudioClip.Create(clipName, sampleCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
