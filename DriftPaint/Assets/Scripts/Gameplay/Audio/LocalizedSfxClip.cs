using System;
using UnityEngine;

namespace DriftPaint.Audio
{
    /// <summary>
    /// Un efecto con una versión por idioma, como las voces de la largada. Suena la del idioma de este cliente;
    /// si el idioma no tiene versión no suena nada.
    /// </summary>
    [Serializable]
    public class LocalizedSfxClip
    {
        [Serializable]
        public class Entry
        {
            [Tooltip("Código del idioma en Localization, como \"es\" o \"ja\".")]
            [SerializeField] string _language;
            [SerializeField] SfxClip _clip = new SfxClip();

            public string Language => _language;
            public SfxClip Clip => _clip;

            public Entry() { }

            public Entry(string language, SfxClip clip)
            {
                _language = language;
                _clip = clip;
            }
        }

        [SerializeField] Entry[] _languages = new Entry[0];

        public bool HasClips => _languages != null && _languages.Length > 0;

        public LocalizedSfxClip() { }

        public LocalizedSfxClip(Entry[] languages) => _languages = languages;

        /// <summary>La versión del idioma actual, o null si no hay.</summary>
        public SfxClip Current => For(GameLanguage.Code);

        public SfxClip For(string language)
        {
            if (!HasClips || string.IsNullOrEmpty(language)) return null;
            foreach (Entry entry in _languages)
                if (entry != null && entry.Language == language) return entry.Clip;
            return null;
        }
    }
}
