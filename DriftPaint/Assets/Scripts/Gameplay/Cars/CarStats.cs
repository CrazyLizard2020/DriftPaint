using System;
using DriftPaint.Save;

namespace DriftPaint.Cars
{
    // Los números quedan guardados en el asset: agregar al final y no reordenar.
    public enum StatId
    {
        Matches = 0,
        Wins = 1,
        BestPaintPercent = 2,
        TotalPaintPercent = 3,
        AveragePaintPercent = 4,
        Losses = 5
    }

    public static class CarStatistics
    {
        public static double Get(this PlayerStats stats, StatId stat)
        {
            switch (stat)
            {
                case StatId.Matches: return stats.Matches;
                case StatId.Wins: return stats.Wins;
                case StatId.BestPaintPercent: return stats.BestPaintPercent;
                case StatId.TotalPaintPercent: return stats.TotalPaintPercent;
                case StatId.AveragePaintPercent: return stats.AveragePaintPercent;
                case StatId.Losses: return stats.Losses;
                default: throw new ArgumentOutOfRangeException(nameof(stat), stat, null);
            }
        }
    }
}