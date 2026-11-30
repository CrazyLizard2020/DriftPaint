using System;

namespace DriftPaint.Save
{
    /// <summary>
    /// Todo lo que el juego guarda entre sesiones. Para guardar un dato nuevo alcanza con sumar un campo
    /// público con su valor por defecto: el archivo viejo lo carga con ese valor.
    /// </summary>
    [Serializable]
    public sealed class SaveData
    {
        /// <summary>
        /// Formato con el que se escribió el archivo. Un archivo sin este campo es de la versión 1. Ver
        /// <see cref="SaveMigrations"/>.
        /// </summary>
        public int Version = 1;

        // Perfil
        /// <summary>Identidad de red estable aunque cambie el nickname (UserId de Photon).</summary>
        public string NetworkId = "";
        public string Nickname = "";
        /// <summary>Último auto confirmado en el lobby.</summary>
        public string CarId = "";

        // Opciones
        /// <summary>Código del idioma elegido. Vacío sigue al idioma del sistema.</summary>
        public string Language = "";
        public float MasterVolume = 1f;
        public float MusicVolume = 0.7f;
        public float EffectsVolume = 0.8f;
        /// <summary>Resolución elegida. En 0 usa la del monitor.</summary>
        public int ScreenWidth;
        public int ScreenHeight;
        public bool Fullscreen = true;

        public PlayerStats Stats = new PlayerStats();

        /// <summary>Reserva de la última partida en curso (JSON de NetworkManager) para volver a ella.</summary>
        public string LastMatch = "";

        /// <summary>
        /// Corrige valores imposibles que pueden venir de un archivo editado a mano: textos nulos,
        /// volúmenes fuera de 0 a 1, resoluciones o estadísticas negativas.
        /// </summary>
        public void Normalize()
        {
            NetworkId ??= "";
            Nickname ??= "";
            CarId ??= "";
            Language ??= "";
            LastMatch ??= "";
            MasterVolume = Clamp01(MasterVolume);
            MusicVolume = Clamp01(MusicVolume);
            EffectsVolume = Clamp01(EffectsVolume);
            ScreenWidth = Math.Max(0, ScreenWidth);
            ScreenHeight = Math.Max(0, ScreenHeight);
            Stats ??= new PlayerStats();
            Stats.Normalize();
        }

        static float Clamp01(float value) => float.IsNaN(value) ? 1f : Math.Max(0f, Math.Min(1f, value));
    }

    /// <summary>Progreso del jugador en partidas online.</summary>
    [Serializable]
    public sealed class PlayerStats
    {
        public int Matches;
        public int Wins;
        /// <summary>Mejor porcentaje del mapa pintado por el equipo del jugador.</summary>
        public int BestPaintPercent;
        public int TotalPaintPercent;
        /// <summary>Id de la última partida contada, para no sumarla dos veces si se vuelve a abrir el resultado.</summary>
        public string LastMatchId = "";

        public int Losses => Matches - Wins;
        public int AveragePaintPercent => Matches == 0 ? 0 : TotalPaintPercent / Matches;

        /// <summary>Suma una partida terminada. Devuelve false si esa partida ya estaba contada.</summary>
        public bool RecordMatch(string matchId, bool victory, int paintPercent)
        {
            if (!string.IsNullOrEmpty(matchId) && matchId == LastMatchId) return false;
            LastMatchId = matchId ?? "";
            paintPercent = Math.Max(0, Math.Min(100, paintPercent));
            Matches++;
            if (victory) Wins++;
            TotalPaintPercent += paintPercent;
            BestPaintPercent = Math.Max(BestPaintPercent, paintPercent);
            return true;
        }

        internal void Normalize()
        {
            Matches = Math.Max(0, Matches);
            Wins = Math.Max(0, Math.Min(Wins, Matches));
            BestPaintPercent = Math.Max(0, Math.Min(100, BestPaintPercent));
            TotalPaintPercent = (int)Math.Max(0L, Math.Min(Matches * 100L, TotalPaintPercent));
            LastMatchId ??= "";
        }
    }
}
