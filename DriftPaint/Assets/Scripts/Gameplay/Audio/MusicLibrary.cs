using System;
using System.Collections.Generic;
using UnityEngine;

namespace DriftPaint.Audio
{
    /// <summary>
    /// Qué música suena en cada pantalla o mapa. Es el único lugar que hay que tocar para cambiar la
    /// música del juego: cambiar las pistas de una fila alcanza, sin abrir escenas ni tocar código.
    /// <para>
    /// Cada fila tiene una lista de temas posibles. Con uno solo suena siempre ese; con varios, cada vez
    /// que se entra al contexto (por ejemplo, al arrancar una partida en un mapa) se sortea uno de la lista.
    /// </para>
    /// </summary>
    [CreateAssetMenu(menuName = "DriftPaint/Audio/Biblioteca de música", fileName = "MusicLibrary")]
    public class MusicLibrary : ScriptableObject
    {
        [Serializable]
        public struct Route
        {
            [Tooltip("Pantalla o mapa: \"menu\" o el identificador del mapa, por ejemplo \"graffithasia\".")]
            public string Context;
            [Tooltip("Temas posibles. Con uno solo suena siempre ese; con varios se sortea uno cada vez que se entra al contexto. Los vacíos se ignoran.")]
            public List<MusicTrack> Tracks;
        }

        [Tooltip("Temas de cada pantalla o mapa.")]
        [SerializeField] List<Route> _routes = new List<Route>();
        [Tooltip("Pista para un contexto que no está en la lista o que tiene la lista vacía. Vacío: silencio.")]
        [SerializeField] MusicTrack _fallback;
        [Tooltip("Pistas que no están asignadas a ningún contexto pero se pueden pedir por id, por ejemplo una música de desempate o un cambio remoto.")]
        [SerializeField] List<MusicTrack> _extraTracks = new List<MusicTrack>();
        [Tooltip("Con varios temas en la lista, el sorteo no repite el que sonó la vez anterior en el mismo contexto.")]
        [SerializeField] bool _avoidRepeat = true;
        [Tooltip("Forma de los fundidos entre pistas: de 0 a 1 en ambos ejes. Por defecto entra y sale suave.")]
        [SerializeField] AnimationCurve _fadeCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        // Lista de trabajo del sorteo, para no reservar memoria cada vez.
        readonly List<MusicTrack> _candidates = new List<MusicTrack>();

        public AnimationCurve FadeCurve => _fadeCurve;
        public IReadOnlyList<Route> Routes => _routes;
        public bool AvoidRepeat => _avoidRepeat;

        /// <summary>Temas posibles del contexto, tal como están en el inspector (puede tener vacíos), o null si no tiene fila.</summary>
        public IReadOnlyList<MusicTrack> TracksFor(string context)
        {
            foreach (Route route in _routes)
                if (string.Equals(route.Context, context, StringComparison.OrdinalIgnoreCase))
                    return route.Tracks;
            return null;
        }

        /// <summary>
        /// Sortea un tema de la lista del contexto. <paramref name="avoid"/> queda afuera del sorteo si hay
        /// otros temas para elegir. Sin fila o con la lista vacía devuelve la pista de reserva.
        /// </summary>
        public MusicTrack ForContext(string context, MusicTrack avoid = null)
        {
            _candidates.Clear();
            IReadOnlyList<MusicTrack> tracks = TracksFor(context);
            if (tracks != null)
                foreach (MusicTrack track in tracks)
                    if (track != null && track.Clip != null && !_candidates.Contains(track))
                        _candidates.Add(track);

            if (_candidates.Count == 0) return _fallback;
            if (avoid != null && _candidates.Count > 1) _candidates.Remove(avoid);
            MusicTrack picked = _candidates[UnityEngine.Random.Range(0, _candidates.Count)];
            _candidates.Clear();
            return picked;
        }

        /// <summary>Busca una pista por id entre todas las que conoce la biblioteca.</summary>
        public MusicTrack Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (Route route in _routes)
                if (route.Tracks != null)
                    foreach (MusicTrack track in route.Tracks)
                        if (Matches(track, id)) return track;
            foreach (MusicTrack track in _extraTracks)
                if (Matches(track, id)) return track;
            return Matches(_fallback, id) ? _fallback : null;
        }

        static bool Matches(MusicTrack track, string id) =>
            track != null && string.Equals(track.Id, id, StringComparison.OrdinalIgnoreCase);
    }
}
