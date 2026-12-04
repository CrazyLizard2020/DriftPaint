using System.Collections.Generic;
using DriftPaint.Save;

namespace DriftPaint.Cars
{
    public static class MatchStats
    {
        /// <summary>
        /// Cuenta una partida del jugador local, guarda y devuelve los autos que se desbloquearon con ella.
        /// Si la partida ya estaba contada, no guarda y devuelve una lista vacía.
        /// </summary>
        public static List<string> Record(string matchId, bool victory, int paintPercent,
                                          CarUnlockRulesSO rules, IReadOnlyList<string> allCarIds)
        {
            PlayerStats stats = SaveSystem.Data.Stats;

            var locked = new List<string>();
            foreach (string id in allCarIds)
                if (!rules.IsUnlocked(id, stats)) locked.Add(id);

            if (!stats.RecordMatch(matchId, victory, paintPercent)) return new List<string>();
            SaveSystem.Save();

            locked.RemoveAll(id => !rules.IsUnlocked(id, stats));
            return locked;
        }
    }
}