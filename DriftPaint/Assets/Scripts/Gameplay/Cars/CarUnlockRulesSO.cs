using System;
using System.Collections.Generic;
using UnityEngine;
using DriftPaint.Save;
using System.Linq;


namespace DriftPaint.Cars
{
    [Serializable]
    public class UnlockCondition
    {
        public StatId Stat;
        [Min(0)] public float Required;
        [Tooltip("Texto para la UI. Ejemplo: Ganá 5 partidas")]
        public string Description;

        public bool IsMet(PlayerStats stats) => stats.Get(Stat) >= Required;

        /// <summary>Avance entre 0 y 1, para una barra de progreso.</summary>
        public float Progress(PlayerStats stats) =>
            Required <= 0f ? 1f : Mathf.Clamp01((float)(stats.Get(Stat) / Required));
    }

    [Serializable]
    public class CarUnlockRule
    {
        [Tooltip("Mismo identificador que usa el catálogo (nombre del prefab).")]
        public string CarId;
        [Tooltip("Se tienen que cumplir todas.")]
        public List<UnlockCondition> Conditions = new List<UnlockCondition>();
    }

    /// <summary>Condiciones para desbloquear autos. Un auto sin regla está siempre desbloqueado.</summary>
    [CreateAssetMenu(menuName = "DriftPaint/Car Unlock Rules")]
    public class CarUnlockRulesSO : ScriptableObject
    {
        [SerializeField] List<CarUnlockRule> rules = new List<CarUnlockRule>();
        [SerializeField] string defaultCarId;

        public CarUnlockRule Find(string carId) => rules.Find(rule => rule.CarId == carId);

        public bool IsUnlocked(string carId, PlayerStats stats)
        {
            CarUnlockRule rule = Find(carId);
            return rule == null || rule.Conditions.TrueForAll(condition => condition.IsMet(stats));
        }

        /// <summary>
        /// Los autos habilitados que el jugador local tiene desbloqueados. Si no tiene ninguno, devuelve
        /// todos los habilitados para que nunca se quede sin auto.
        /// </summary>
        public IReadOnlyList<string> Available(IReadOnlyList<string> enabledIds, PlayerStats stats)
        {
            var available = new List<string>();
            if (enabledIds == null) return available;
            foreach (string id in enabledIds)
                if (IsUnlocked(id, stats)) available.Add(id);
            return available.Count > 0 ? available : enabledIds;
        }

        /// <summary>Como CarChoice.Resolve, pero respetando los bloqueos. Usar SOLO para el jugador local.</summary>
        public string ResolveLocal(string chosenId, int actorId, IReadOnlyList<string> enabledIds)
        {
            IReadOnlyList<string> available = Available(enabledIds, SaveSystem.Data.Stats);
            string wanted = available.Contains(chosenId) ? chosenId : defaultCarId;
            return CarChoice.Resolve(wanted, actorId, available);
        }
    }
}