using UnityEngine;

namespace DriftPaint.Audio
{
    /// <summary>
    /// Toca los efectos de la interfaz en esta máquina, sin pasar por la red. Usa un objeto que sobrevive a
    /// los cambios de escena, así un sonido no se corta cuando el botón que lo pidió cierra su pantalla o
    /// cuando el lobby carga la partida. Respeta el volumen de Efectos del menú de opciones.
    /// Los sonidos se configuran en la sección Interfaz de la biblioteca de efectos (<see cref="SfxLibrarySO"/>).
    /// </summary>
    public sealed class UiSfx : MonoBehaviour
    {
        static UiSfx _instance;

        // Fuentes separadas: un click no corta el sonido de arranque.
        AudioSource _clicks;
        AudioSource _stings;

        static UiSfx Instance
        {
            get
            {
                if (_instance == null)
                {
                    var host = new GameObject("UI Sfx");
                    DontDestroyOnLoad(host);
                    _instance = host.AddComponent<UiSfx>();
                }
                return _instance;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetState() => _instance = null;

        void Awake()
        {
            _clicks = CreateSource("Clicks");
            _stings = CreateSource("Avisos");
        }

        void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        AudioSource CreateSource(string sourceName)
        {
            var child = new GameObject(sourceName);
            child.transform.SetParent(transform, false);
            var source = child.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 0f;
            source.bypassReverbZones = true;
            // Los menús pueden pausar el audio del juego; la interfaz tiene que seguir sonando.
            source.ignoreListenerPause = true;
            return source;
        }

        /// <summary>Un click o efecto corto. Los clicks seguidos se superponen en vez de cortarse.</summary>
        public static void PlayClick(SfxClip sfx)
        {
            if (sfx == null || !sfx.HasClips) return;
            AudioSource source = Instance._clicks;
            source.pitch = sfx.PickPitch();
            source.PlayOneShot(sfx.Pick(), sfx.PickVolume() * VolumeSettings.EffectsGain);
        }

        /// <summary>Un aviso más largo, como el arranque de la partida. Corta el aviso anterior, no los clicks.</summary>
        public static void PlaySting(SfxClip sfx)
        {
            if (sfx == null || !sfx.HasClips) return;
            sfx.Play(Instance._stings, VolumeSettings.EffectsGain);
        }
    }
}
