using System;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

namespace DriftPaint.Audio
{
    /// <summary>
    /// Un efecto con una versión por idioma, como las voces de la largada. El clip sale de una entrada de una
    /// Asset Table de Localization: se carga solo el del idioma de este cliente y se recarga al cambiar de idioma.
    /// Si el idioma no tiene versión no suena nada.
    /// </summary>
    [Serializable]
    public class LocalizedSfxClip
    {
        [Tooltip("Entrada de la Asset Table con un clip por idioma.")]
        [SerializeField] LocalizedAudioClip _clip = new LocalizedAudioClip();
        [SerializeField, Range(0f, 1.5f)] float _volume = 1f;

        // Clip cargado y el idioma para el que se cargó: no se guardan en el asset.
        [NonSerialized] SfxClip _current;
        [NonSerialized] Locale _currentLocale;
        [NonSerialized] bool _loading;

        public bool HasClips => _clip != null && !_clip.IsEmpty;

        /// <summary>
        /// El efecto del idioma actual, o null si no hay o todavía no cargó. Mientras carga el de un idioma nuevo,
        /// o si esa carga falla, no devuelve el del idioma anterior.
        /// </summary>
        public SfxClip Current => _current != null && _currentLocale == LocalizationSettings.SelectedLocale ? _current : null;

        public LocalizedSfxClip() { }

        public LocalizedSfxClip(LocalizedAudioClip clip, float volume)
        {
            _clip = clip;
            _volume = volume;
        }

        /// <summary>Empieza a cargar el clip del idioma actual y sigue los cambios de idioma hasta <see cref="Release"/>.</summary>
        public void Load()
        {
            if (_loading || !HasClips) return;
            _loading = true;
            _clip.AssetChanged += OnClipChanged;
        }

        public void Release()
        {
            if (!_loading) return;
            _loading = false;
            _clip.AssetChanged -= OnClipChanged;
            _current = null;
            _currentLocale = null;
        }

        void OnClipChanged(AudioClip clip)
        {
            _current = clip != null ? new SfxClip(new[] { clip }, _volume, 0f) : null;
            _currentLocale = LocalizationSettings.SelectedLocale;
        }
    }
}
