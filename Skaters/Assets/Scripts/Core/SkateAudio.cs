using UnityEngine;

namespace Skaters
{
    /// <summary>
    /// Звуки скейта без звуковых файлов: шум колёс, ветер в полёте, скрежет на перилах, щелчок и удар
    /// собираются кодом при запуске. Настоящие записи можно подставить позже вместо этих клипов.
    /// </summary>
    public class SkateAudio : MonoBehaviour
    {
        private const int Rate = 22050;

        /// <summary>За какой доской следим. Меняется при каждом новом заезде.</summary>
        public SkateboardController Board;

        private AudioSource roll, wind, grind, shots;
        private AudioClip pop, land, crash;

        private void Awake()
        {
            roll = Loop(Noise("Roll", 1.5f, 0.12f, 0.35f));
            wind = Loop(Noise("Wind", 2f, 0.03f, 0f));
            grind = Loop(Noise("Grind", 1f, 0.7f, 0.5f));
            shots = gameObject.AddComponent<AudioSource>();
            shots.playOnAwake = false;
            pop = Hit("Pop", 0.12f, 900f, 45f, 0.6f);
            land = Hit("Land", 0.22f, 160f, 22f, 0.7f);
            crash = Hit("Crash", 0.5f, 90f, 9f, 0.9f);
        }

        public void PlayPop() => shots.PlayOneShot(pop, 0.6f);
        public void PlayLand(float impact) => shots.PlayOneShot(land, Mathf.Clamp(impact / 12f, 0.15f, 1f));
        public void PlayCrash() => shots.PlayOneShot(crash, 0.9f);

        private void Update()
        {
            bool alive = Board != null && !Board.Cinematic && Board.Current != SkateboardController.State.Bailed;
            float speed = alive ? Board.Speed : 0f;
            bool ground = alive && Board.Current == SkateboardController.State.Grounded;
            bool rail = alive && Board.Current == SkateboardController.State.Grind;
            bool air = alive && Board.Current == SkateboardController.State.Air;

            Fade(roll, ground ? Mathf.Clamp01(speed / 18f) * 0.45f : 0f, 0.6f + speed / 22f);
            Fade(wind, Mathf.Clamp01((speed - 8f) / 22f) * (air ? 0.7f : 0.25f), 0.7f + speed / 40f);
            Fade(grind, rail ? 0.3f : 0f, 0.8f + speed / 30f);
        }

        private static void Fade(AudioSource source, float volume, float pitch)
        {
            source.volume = Mathf.MoveTowards(source.volume, volume, Time.deltaTime * 4f);
            source.pitch = Mathf.Lerp(source.pitch, pitch, Time.deltaTime * 6f);
        }

        private AudioSource Loop(AudioClip clip)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.volume = 0f;
            source.Play();
            return source;
        }

        /// <summary>Зацикленный шум. smooth — яркость (меньше — глуше), rattle — доля стука.</summary>
        private static AudioClip Noise(string name, float seconds, float smooth, float rattle)
        {
            int count = Mathf.RoundToInt(seconds * Rate);
            int fade = Rate / 10;
            var raw = new float[count + fade];
            float value = 0f;
            float knock = 0f;
            float peak = 0.001f;
            for (int i = 0; i < raw.Length; i++)
            {
                value += (Random.Range(-1f, 1f) - value) * smooth;
                if (rattle > 0f && Random.value < 0.0015f) knock = Random.Range(-1f, 1f) * rattle;
                knock *= 0.985f;
                raw[i] = value + knock * Random.Range(0.2f, 1f) * smooth;
                peak = Mathf.Max(peak, Mathf.Abs(raw[i]));
            }

            // Конец плавно переходит в начало, чтобы стык цикла не щёлкал.
            var data = new float[count];
            for (int i = 0; i < count; i++)
            {
                float sample = raw[i];
                if (i < fade) sample = Mathf.Lerp(raw[count + i], raw[i], i / (float)fade);
                data[i] = sample / peak * 0.8f;
            }
            return Clip(name, data);
        }

        /// <summary>Короткий удар: затухающий тон с шумом.</summary>
        private static AudioClip Hit(string name, float seconds, float frequency, float decay, float noise)
        {
            var data = new float[Mathf.RoundToInt(seconds * Rate)];
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)Rate;
                float tone = Mathf.Sin(2f * Mathf.PI * frequency * t) * (1f - noise);
                data[i] = (tone + Random.Range(-1f, 1f) * noise) * Mathf.Exp(-decay * t) * 0.9f;
            }
            return Clip(name, data);
        }

        private static AudioClip Clip(string name, float[] data)
        {
            AudioClip clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
