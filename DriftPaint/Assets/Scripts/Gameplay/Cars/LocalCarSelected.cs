using System.Collections.Generic;
using DriftPaint.Cars;
using DriftPaint.LiveOperations;
using DriftPaint.Net;
using DriftPaint.Teams;
using DriftPaint.Save;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DriftPaint.UI.Menu
{
    public class LocalCarSelected : MonoBehaviour
    {
        [SerializeField] CarCatalogSO _catalog;
        [SerializeField] CarUnlockRulesSO _unlockRules;

        INetworkMediator _mediator;

        void Start()
        {
            _mediator = NetworkServices.Mediator;
            if (_mediator == null)
            {
                Debug.LogWarning("[Cars] LocalCarGuard no encontró el mediador de red.");
                return;
            }

            _mediator.PlayersChanged += Validate;
            _mediator.RoomChanged += Validate;
            LiveOps.Changed += Validate;
            Validate();
        }

        void OnDestroy()
        {
            if (_mediator == null) return;
            _mediator.PlayersChanged -= Validate;
            _mediator.RoomChanged -= Validate;
            LiveOps.Changed -= Validate;
        }

        void Validate()
        {
            if (_catalog == null || _catalog.Count == 0 || _unlockRules == null) return;

            foreach (PlayerSummary player in _mediator.Players)
            {
                if (!player.IsLocal) continue;

                var ids = new List<string>(_catalog.Count);
                for (int i = 0; i < _catalog.Count; i++) ids.Add(_catalog.Get(i).Id);

                string carId = _unlockRules.ResolveLocal(player.CarId, player.ActorId, LiveOps.Room.EnabledCars(ids));
                if (carId != null && carId != player.CarId) _mediator.SetLocalCar(carId);
                return;
            }
        }
    }
}
