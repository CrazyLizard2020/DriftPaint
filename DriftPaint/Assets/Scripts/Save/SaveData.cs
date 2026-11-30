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
        /// <summary>Formato del archivo, por si algún día hace falta convertir datos viejos.</summary>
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
    }
}
