using System;
using DriftPaint.Save;
using UnityEngine;

namespace DriftPaint.Audio
{
    public enum VolumeChannel
    {
        Master,
        Music,
        Effects
    }

    /// <summary>
    /// Volúmenes que elige el jugador, de 0 a 1, guardados en <see cref="SaveSystem"/>. El general se aplica al
    /// AudioListener; la música y los efectos los aplica cada fuente de sonido multiplicando por su ganancia.
    /// </summary>
    public static class VolumeSettings
    {
        /// <summary>Se dispara cuando cambia cualquier volumen.</summary>
        public static event Action Changed;

        /// <summary>Valor del control deslizante, de 0 a 1.</summary>
        public static float Get(VolumeChannel channel) => Mathf.Clamp01(Read(SaveSystem.Data, channel));

        /// <summary>
        /// Ganancia a aplicar al sonido. El oído percibe el volumen en escala logarítmica: elevar al
        /// cuadrado hace que la mitad del control suene cerca de la mitad del volumen.
        /// </summary>
        public static float Gain(VolumeChannel channel)
        {
            float value = Get(channel);
            return value * value;
        }

        public static float MusicGain => Gain(VolumeChannel.Music);
        public static float EffectsGain => Gain(VolumeChannel.Effects);

        public static void Set(VolumeChannel channel, float value)
        {
            value = Mathf.Clamp01(value);
            if (Mathf.Approximately(Get(channel), value)) return;

            Write(SaveSystem.Data, channel, value);
            Apply();
            Changed?.Invoke();
        }

        /// <summary>Escribe los valores en disco. Se llama al cerrar las opciones, no en cada movimiento del control.</summary>
        public static void Save() => SaveSystem.Save();

        /// <summary>Recupera las ganancias originales y actualiza las fuentes que ya están sonando.</summary>
        public static void RestoreDefaults()
        {
            var defaults = new SaveData();
            foreach (VolumeChannel channel in Enum.GetValues(typeof(VolumeChannel)))
                Write(SaveSystem.Data, channel, Read(defaults, channel));
            Apply();
            Changed?.Invoke();
            Save();
        }

        static float Read(SaveData data, VolumeChannel channel) => channel switch
        {
            VolumeChannel.Master => data.MasterVolume,
            VolumeChannel.Music => data.MusicVolume,
            _ => data.EffectsVolume
        };

        static void Write(SaveData data, VolumeChannel channel, float value)
        {
            if (channel == VolumeChannel.Master) data.MasterVolume = value;
            else if (channel == VolumeChannel.Music) data.MusicVolume = value;
            else data.EffectsVolume = value;
        }

        static void Apply() => AudioListener.volume = Gain(VolumeChannel.Master);

        // Con la recarga de dominio apagada, los valores estáticos sobreviven entre ejecuciones del editor.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Changed = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ApplyOnStart() => Apply();
    }
}
