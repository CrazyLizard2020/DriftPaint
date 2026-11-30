using System.Text;
using DriftPaint.Save;
using UnityEngine;

namespace DriftPaint.Profile
{
    /// <summary>
    /// Identidad y nickname locales del jugador, guardados en <see cref="SaveSystem"/>.
    /// </summary>
    public static class PlayerProfile
    {
        public const int MaxNicknameLength = 16;

        /// <summary>Identidad de red estable aunque cambie el nickname. Cada copia del juego tiene su propio perfil.</summary>
        public static string LoadNetworkId()
        {
            SaveData data = SaveSystem.Data;
            if (!string.IsNullOrEmpty(data.NetworkId)) return data.NetworkId;

            data.NetworkId = System.Guid.NewGuid().ToString("N");
            SaveSystem.Save();
            return data.NetworkId;
        }

        public static string LoadNickname()
        {
            string saved = Sanitize(SaveSystem.Data.Nickname);
            if (saved.Length > 0) return saved;

            return SaveNickname("Piloto" + Random.Range(1000, 10000));
        }

        /// <summary>Guarda el nickname limpio y lo devuelve. Si queda vacío, conserva el anterior.</summary>
        public static string SaveNickname(string nickname)
        {
            string clean = Sanitize(nickname);
            if (clean.Length == 0) return LoadNickname();

            SaveSystem.Data.Nickname = clean;
            SaveSystem.Save();
            return clean;
        }

        /// <summary>Saca saltos de línea, caracteres de control y etiquetas de texto enriquecido, y corta el largo.</summary>
        public static string Sanitize(string nickname)
        {
            if (string.IsNullOrEmpty(nickname)) return "";

            var builder = new StringBuilder(nickname.Length);
            foreach (char c in nickname)
            {
                if (char.IsControl(c) || c == '<' || c == '>') continue;
                builder.Append(c);
            }

            string clean = builder.ToString().Trim();
            return clean.Length > MaxNicknameLength ? clean.Substring(0, MaxNicknameLength) : clean;
        }
    }
}
