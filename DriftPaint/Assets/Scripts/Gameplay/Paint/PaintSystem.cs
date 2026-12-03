using System;
using System.Collections.Generic;
using DriftPaint.Cars;
using DriftPaint.Match;
using DriftPaint.Net;
using DriftPaint.Teams;
using UnityEngine;

namespace DriftPaint.Paint
{
    /// <summary>
    /// Pintura de la partida. Lleva dos versiones de la grilla:
    /// <list type="bullet">
    /// <item>La confirmada: la oficial del Master. En el Master se escribe al rasterizar los tramos de todos
    /// los autos; en los demás clientes solo con lo que manda el Master.</item>
    /// <item>La que se ve: la confirmada más la pintura que el jugador local predice con su propio auto,
    /// para verla sin demora. Lo confirmado siempre pisa lo predicho, y lo predicho que el Master no
    /// confirma vuelve a lo confirmado pasado un rato.</item>
    /// </list>
    /// El Master junta los cambios y los manda cada 100 ms agrupados por jugador. Quien entra a una partida
    /// empezada pide la grilla completa. Los puntajes solo se cuentan sobre la grilla confirmada.
    /// </summary>
    public class PaintSystem : MonoBehaviour, IPaintSurfaceQuery
    {
        [Header("Grilla")]
        [Tooltip("Celdas de 1 x 1 m en X (ancho) y en Z (largo). Entre los dos no pueden pasar de 65536 celdas " +
                 "(por ejemplo 256 x 256), porque cada celda viaja por red como un ushort. Se lee al empezar la " +
                 "partida: cambiarlo en Play no tiene efecto hasta la próxima.")]
        [SerializeField] Vector2Int _gridSize = new Vector2Int(PaintGridLayout.DefaultSize, PaintGridLayout.DefaultSize);
        [Tooltip("Centro de la grilla en el mundo (X, Z). La pintura cubre de centro - tamaño / 2 a centro + tamaño / 2.")]
        [SerializeField] Vector2 _gridCenter = Vector2.zero;

        [Header("Partida")]
        [SerializeField] MatchController _match;
        [SerializeField] PaintRingSystem _rings;
        [Tooltip("Cada cuántos segundos el Master manda los cambios de la grilla.")]
        [SerializeField, Min(0.02f)] float _deltaInterval = 0.1f;
        [Tooltip("Segundos que se muestra una celda predicha que el Master todavía no confirmó.")]
        [SerializeField, Min(0.2f)] float _predictionTimeout = 1.5f;
        [Tooltip("Distancia en un frame a partir de la cual se considera teletransporte y no se pinta el tramo.")]
        [SerializeField, Min(1f)] float _teleportDistance = 8f;
        [Tooltip("Margen sobre la velocidad máxima del auto para aceptar un tramo: más largo que eso en un frame es imposible y no se pinta.")]
        [SerializeField, Min(1f)] float _segmentSpeedMargin = 2f;
        [Tooltip("Capas que cuentan como piso para pintar.")]
        [SerializeField] LayerMask _groundMask = ~0;

        sealed class TrackedCar
        {
            public CarController Car;
            public CarTeamColor TeamColor;
            public int Owner;
            public bool IsLocal;
            public Transform[] Exhausts;
            public Vector3[] Last;
            public bool HasLast;
            public Action<Vector3, Quaternion> OnTeleported;
        }

        PaintGrid _confirmed;
        byte[] _display;
        readonly Dictionary<int, float> _predicted = new Dictionary<int, float>();
        readonly List<int> _expired = new List<int>();
        readonly List<TrackedCar> _cars = new List<TrackedCar>();
        readonly List<int> _cells = new List<int>(64);
        readonly Dictionary<int, PaintStroke> _pending = new Dictionary<int, PaintStroke>();
        readonly Dictionary<int, int> _pendingOwner = new Dictionary<int, int>();
        readonly RaycastHit[] _groundHits = new RaycastHit[8];
        // Hasta cuándo está aturdido cada auto ajeno, según los impactos que publica el Master.
        readonly Dictionary<int, float> _stunnedUntil = new Dictionary<int, float>();
        // Hasta cuándo cada celda ignora los rastros de los autos porque la pintó una explosión.
        float[] _protectedUntil;

        INetworkMediator _mediator;
        bool _online;
        ushort _sequence;
        float _sendTimer;
        float _expireTimer;

        /// <summary>
        /// Forma de la grilla de este mapa. Una vez creada la grilla queda fija; antes se arma con lo que
        /// dice el Inspector.
        /// </summary>
        public PaintGridLayout Layout => _confirmed != null ? _confirmed.Layout : LayoutFromInspector();

        public PaintGrid Confirmed
        {
            get
            {
                EnsureGrid();
                return _confirmed;
            }
        }
        /// <summary>El Master, o este cliente si se juega solo.</summary>
        public bool IsAuthority => !_online || _mediator.IsMaster;

        /// <summary>Celda que cambió en la grilla que se ve: índice y equipo.</summary>
        public event Action<int, byte> DisplayChanged;

        public byte GetTeamAt(Vector3 worldPosition)
        {
            EnsureGrid();
            return _confirmed.Layout.TryGetIndex(worldPosition, out int index) ? _display[index] : TeamId.None;
        }

        public byte GetDisplayTeam(int index)
        {
            EnsureGrid();
            return _display[index];
        }

        #region Tamaño de la grilla

        PaintGridLayout LayoutFromInspector()
        {
            if (PaintGridLayout.IsValidSize(_gridSize.x, _gridSize.y))
                return PaintGridLayout.Centered(_gridSize.x, _gridSize.y, _gridCenter);

            Debug.LogError($"[PaintSystem] La grilla de {_gridSize.x} x {_gridSize.y} pasa de {PaintGridLayout.MaxCells} celdas " +
                           $"o tiene un lado vacío. Se usa la de {PaintGridLayout.DefaultSize} x {PaintGridLayout.DefaultSize}.", this);
            return PaintGridLayout.Centered(PaintGridLayout.DefaultSize, PaintGridLayout.DefaultSize, _gridCenter);
        }

        /// <summary>
        /// Crea la grilla la primera vez que alguien la necesita: otro componente de la escena puede pedirla en
        /// su OnEnable antes de que corra el Awake de este.
        /// </summary>
        void EnsureGrid()
        {
            if (_confirmed != null) return;
            PaintGridLayout layout = LayoutFromInspector();
            _confirmed = new PaintGrid(layout);
            _display = new byte[layout.CellCount];
            _protectedUntil = new float[layout.CellCount];
        }

        /// <summary>
        /// Ajusta un tamaño para que entre en el máximo de celdas: si se pasa, achica el lado que se acaba de
        /// cambiar (o el más largo si cambiaron los dos). Devuelve true si tuvo que corregirlo.
        /// </summary>
        public static bool ClampGridSize(ref Vector2Int size, Vector2Int previous)
        {
            Vector2Int original = size;
            size.x = Mathf.Clamp(size.x, 1, PaintGridLayout.MaxCells);
            size.y = Mathf.Clamp(size.y, 1, PaintGridLayout.MaxCells);
            if ((long)size.x * size.y > PaintGridLayout.MaxCells)
            {
                bool xChanged = size.x != previous.x, yChanged = size.y != previous.y;
                bool shrinkX = xChanged != yChanged ? xChanged : size.x >= size.y;
                if (shrinkX) size.x = PaintGridLayout.MaxCells / size.y;
                else size.y = PaintGridLayout.MaxCells / size.x;
            }
            return size != original;
        }

#if UNITY_EDITOR
        Vector2Int _lastValidGridSize = new Vector2Int(PaintGridLayout.DefaultSize, PaintGridLayout.DefaultSize);

        /// <summary>Aviso del último tamaño rechazado, para mostrarlo en el Inspector. Vacío si no hubo.</summary>
        public string GridSizeWarning { get; private set; }

        void OnValidate()
        {
            Vector2Int requested = _gridSize;
            if (ClampGridSize(ref _gridSize, _lastValidGridSize))
            {
                GridSizeWarning = $"La grilla de {requested.x} x {requested.y} ({(long)requested.x * requested.y:N0} celdas) pasa del máximo de " +
                                  $"{PaintGridLayout.MaxCells:N0} celdas. Se ajustó a {_gridSize.x} x {_gridSize.y}.";
                Debug.LogWarning($"[PaintSystem] {GridSizeWarning}", this);
            }
            else if (_gridSize != _lastValidGridSize)
            {
                GridSizeWarning = null;
            }
            _lastValidGridSize = _gridSize;
        }

        void OnDrawGizmosSelected()
        {
            PaintGridLayout layout = Layout;
            Vector3 center = new Vector3(layout.Center.x, 0.05f, layout.Center.y);
            Gizmos.color = new Color(0.1f, 0.9f, 0.95f, 0.9f);
            Gizmos.DrawWireCube(center, new Vector3(layout.Width, 0f, layout.Height));
            Gizmos.color = new Color(0.1f, 0.9f, 0.95f, 0.08f);
            Gizmos.DrawCube(center, new Vector3(layout.Width, 0.01f, layout.Height));
        }
#endif

        #endregion

        void Awake() => EnsureGrid();

        void OnEnable()
        {
            EnsureGrid();
            _confirmed.CellChanged += OnConfirmedChanged;

            _mediator = NetworkServices.Mediator;
            _online = _mediator != null && _mediator.State == ConnectionState.InRoom;
            if (_mediator == null) return;

            _mediator.ObjectSpawned += Track;
            _mediator.ObjectDespawned += Untrack;
            _mediator.PaintDeltaReceived += OnPaintDelta;
            _mediator.PaintSnapshotRequested += OnSnapshotRequested;
            _mediator.PaintSnapshotReceived += OnSnapshotReceived;
            _mediator.Rejoined += OnRejoined;
        }

        void OnDisable()
        {
            _confirmed.CellChanged -= OnConfirmedChanged;
            if (_mediator == null) return;

            _mediator.ObjectSpawned -= Track;
            _mediator.ObjectDespawned -= Untrack;
            _mediator.PaintDeltaReceived -= OnPaintDelta;
            _mediator.PaintSnapshotRequested -= OnSnapshotRequested;
            _mediator.PaintSnapshotReceived -= OnSnapshotReceived;
            _mediator.Rejoined -= OnRejoined;
        }

        /// <summary>
        /// Volvió a la sala después de un corte: los cambios de la grilla de ese rato se perdieron, así que
        /// se pide la grilla completa. Si ahora es el Master, la suya es la oficial.
        /// </summary>
        void OnRejoined()
        {
            if (!_mediator.IsMaster) _mediator.RequestPaintSnapshot();
        }

        bool IsStunned(TrackedCar car)
        {
            if (car.IsLocal) return car.Car.StatusEffects.IsStunned;
            return _stunnedUntil.TryGetValue(car.Owner, out float until) && Time.time < until;
        }

        /// <summary>
        /// Solo la autoridad: pinta un cuadrado de la grilla oficial, como la explosión de un proyectil o
        /// de un barril, y lo protege de los rastros de los autos durante protectSeconds. Pisa cualquier
        /// pintura, también la de otra explosión. Los demás clientes lo reciben con el próximo envío.
        /// </summary>
        public void PaintArea(Vector3 center, int size, byte team, int ownerActorId, float protectSeconds)
        {
            if (!IsAuthority || team == TeamId.None) return;

            _cells.Clear();
            PaintRasterizer.RasterizeSquare(_confirmed.Layout, center, size, _cells);
            float until = Time.time + protectSeconds;
            foreach (int cell in _cells)
            {
                if (_rings != null && _rings.Blocks(cell, 2)) continue;
                PaintConfirmed(cell, team, ownerActorId);
                if (_protectedUntil[cell] < until) _protectedUntil[cell] = until;
            }
        }

        /// <summary>
        /// En todos los clientes, al anunciarse un impacto: protege la zona de la explosión de los rastros
        /// (así la predicción local tampoco la tapa) y anota el stun del auto alcanzado, que deja de pintar.
        /// </summary>
        public void RegisterImpact(Vector3 center, int size, float protectSeconds, int stunnedActorId, float stunSeconds)
        {
            if (protectSeconds > 0f)
            {
                _cells.Clear();
                PaintRasterizer.RasterizeSquare(_confirmed.Layout, center, size, _cells);
                float until = Time.time + protectSeconds;
                foreach (int cell in _cells)
                {
                    if (_rings != null && _rings.Blocks(cell, 2)) continue;
                    if (_protectedUntil[cell] < until) _protectedUntil[cell] = until;
                    // Lo predicho dentro de la zona se descarta: se ve lo que confirmó el Master.
                    if (_predicted.Remove(cell)) SetDisplay(cell, _confirmed.GetTeam(cell));
                }
            }

            if (stunnedActorId >= 0 && stunSeconds > 0f)
            {
                float until = Time.time + stunSeconds;
                if (!_stunnedUntil.TryGetValue(stunnedActorId, out float current) || current < until)
                    _stunnedUntil[stunnedActorId] = until;
            }
        }

        bool IsProtected(int cell) => Time.time < _protectedUntil[cell];

        void Start()
        {
            if (_mediator == null) return;

            foreach (NetworkObjectInfo info in _mediator.Objects)
                Track(info);

            // Si la partida ya venía pintada, el Master manda la grilla completa.
            if (_online && !_mediator.IsMaster) _mediator.RequestPaintSnapshot();
        }

        #region Autos

        void Track(NetworkObjectInfo info)
        {
            if (info.Instance == null || !info.Instance.TryGetComponent(out CarController car)) return;
            foreach (TrackedCar existing in _cars)
                if (existing.Car == car) return;

            Transform[] exhausts = FindExhausts(car.transform);
            var tracked = new TrackedCar
            {
                Car = car,
                TeamColor = car.GetComponent<CarTeamColor>(),
                Owner = info.OwnerActorId,
                IsLocal = info.IsLocal,
                Exhausts = exhausts,
                Last = new Vector3[exhausts.Length]
            };
            // Tras un salto (reubicación, reaparición o corte de red) no se une la posición vieja con la nueva.
            tracked.OnTeleported = (position, rotation) => tracked.HasLast = false;
            car.Teleported += tracked.OnTeleported;
            _cars.Add(tracked);
        }

        void Untrack(GameObject instance)
        {
            for (int i = _cars.Count - 1; i >= 0; i--)
            {
                TrackedCar tracked = _cars[i];
                if (tracked.Car != null && tracked.Car.gameObject != instance) continue;
                if (tracked.Car != null) tracked.Car.Teleported -= tracked.OnTeleported;
                _cars.RemoveAt(i);
            }
        }

        static Transform[] FindExhausts(Transform root)
        {
            var found = new List<Transform>(2);
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
                if (child.name == "Exhaust_L" || child.name == "Exhaust_R") found.Add(child);
            if (found.Count == 0) found.Add(root);
            return found.ToArray();
        }

        #endregion

        void Update()
        {
            bool painting = _match == null || _match.AllowsDriving;

            for (int i = _cars.Count - 1; i >= 0; i--)
            {
                TrackedCar car = _cars[i];
                if (car.Car == null)
                {
                    _cars.RemoveAt(i);
                    continue;
                }

                // El boost consulta la grilla que se ve, con el equipo actual del auto.
                if (car.IsLocal && car.TeamColor != null) car.Car.GroundSensor.SetPaintQuery(this, car.TeamColor.Team);

                if (painting) Sample(car);
                else car.HasLast = false;
            }

            if (IsAuthority)
            {
                _sendTimer += Time.deltaTime;
                if (_sendTimer >= _deltaInterval)
                {
                    _sendTimer = 0f;
                    FlushDelta();
                }
            }

            _expireTimer += Time.deltaTime;
            if (_expireTimer >= 0.25f)
            {
                _expireTimer = 0f;
                ExpirePredictions();
            }
        }

        /// <summary>
        /// Pinta el tramo que recorrió cada caño de escape desde el frame anterior. El Master pinta todos
        /// los autos; los demás clientes solo predicen el propio.
        /// </summary>
        void Sample(TrackedCar tracked)
        {
            if (!IsAuthority && !tracked.IsLocal) return;

            byte team = tracked.TeamColor != null ? tracked.TeamColor.Team : TeamId.None;
            CarController car = tracked.Car;
            float width = 0f;
            if (team != TeamId.None && car.Stats != null)
            {
                bool drifting = tracked.IsLocal
                    ? car.StatusEffects.IsDrifting
                    : PaintRules.LooksLikeDrift(car.Velocity, car.transform.forward, car.Stats.DriftMinSpeed);
                bool stunned = IsStunned(tracked);
                width = PaintRules.WidthFor(car.Speed * 3.6f, drifting, stunned);
            }

            float maxStep = MaxSegmentLength(car);
            _cells.Clear();
            for (int i = 0; i < tracked.Exhausts.Length; i++)
            {
                Vector3 position = tracked.Exhausts[i].position;
                if (tracked.HasLast && width > 0f
                    && (position - tracked.Last[i]).sqrMagnitude < maxStep * maxStep
                    && IsNearGround(position))
                {
                    PaintRasterizer.Rasterize(_confirmed.Layout, tracked.Last[i], position, width, _cells);
                }
                tracked.Last[i] = position;
            }
            tracked.HasLast = true;

            foreach (int cell in _cells)
            {
                // Lo que acaba de pintar una explosión tiene prioridad sobre los rastros por un rato.
                if (IsProtected(cell) || (_rings != null && _rings.Blocks(cell, 1))) continue;
                if (IsAuthority) PaintConfirmed(cell, team, tracked.Owner);
                else Predict(cell, team);
            }
        }

        /// <summary>
        /// Largo máximo de un tramo en este frame: lo que puede recorrer el auto a su velocidad máxima, con
        /// margen. Un tramo más largo viene de un salto o de datos falsos y se descarta sin pintar.
        /// </summary>
        float MaxSegmentLength(CarController car)
        {
            if (car.Stats == null) return _teleportDistance;
            float bySpeed = car.Stats.MaxSpeed * _segmentSpeedMargin * Time.deltaTime + 0.5f;
            return Mathf.Clamp(bySpeed, 1.5f, _teleportDistance);
        }

        /// <summary>
        /// Al agotarse el tiempo, la autoridad pinta el último tramo de cada auto y manda los cambios
        /// pendientes sin esperar al próximo envío, así el puntaje final incluye todo lo pintado.
        /// </summary>
        public void CompleteRound()
        {
            if (!IsAuthority) return;

            foreach (TrackedCar car in _cars)
                if (car.Car != null) Sample(car);
            FlushDelta();
            _sendTimer = 0f;
        }

        bool IsNearGround(Vector3 position)
        {
            const float lift = 0.2f;
            int hits = Physics.RaycastNonAlloc(position + Vector3.up * lift, Vector3.down, _groundHits,
                PaintRules.MaxGroundDistance + lift, _groundMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++)
                if (_groundHits[i].collider.attachedRigidbody == null) return true; // Los autos tienen Rigidbody; el escenario no.
            return false;
        }

        #region Grilla confirmada

        void PaintConfirmed(int cell, byte team, int owner)
        {
            if (!_confirmed.Paint(cell, team, owner)) return;

            // Si otro jugador ya había pintado la celda en este envío, gana la última escritura.
            if (_pendingOwner.TryGetValue(cell, out int previous))
            {
                if (previous == owner) return;
                _pending[previous].Cells.Remove((ushort)cell);
            }
            _pendingOwner[cell] = owner;

            if (!_pending.TryGetValue(owner, out PaintStroke stroke))
            {
                stroke = new PaintStroke { ActorId = owner };
                _pending[owner] = stroke;
            }
            stroke.Team = team;
            stroke.Cells.Add((ushort)cell);
        }

        internal void PaintRingCell(int cell, byte team, int priority)
        {
            if (priority < 2 && IsProtected(cell)) return;
            if (priority > 2) _protectedUntil[cell] = 0;
            if (IsAuthority) PaintConfirmed(cell, team, PaintGrid.RingOwner(team));
            else if (_predicted.Remove(cell)) SetDisplay(cell, _confirmed.GetTeam(cell));
        }

        void FlushDelta()
        {
            if (_pending.Count == 0) return;

            if (_online)
            {
                var delta = new PaintDelta { Sequence = _sequence++ };
                delta.Strokes.AddRange(_pending.Values);
                _mediator.SendPaintDelta(delta);
            }

            // Se crean listas nuevas en el próximo envío: las de este ya quedaron en el mensaje.
            _pending.Clear();
            _pendingOwner.Clear();
        }

        void OnConfirmedChanged(int cell, byte team)
        {
            _predicted.Remove(cell);
            SetDisplay(cell, team);
        }

        void OnPaintDelta(PaintDelta delta)
        {
            if (IsAuthority) return;

            foreach (PaintStroke stroke in delta.Strokes)
            {
                foreach (ushort cell in stroke.Cells)
                {
                    if (cell >= _confirmed.CellCount) continue;
                    _confirmed.Paint(cell, stroke.Team, stroke.ActorId);
                    // También cuando no cambió: lo predicho queda confirmado.
                    _predicted.Remove(cell);
                    SetDisplay(cell, _confirmed.GetTeam(cell));
                }
            }
        }

        void OnSnapshotRequested(int actorId)
        {
            var snapshot = new PaintSnapshot(_confirmed.Layout);
            _confirmed.CopyTo(snapshot.Teams, snapshot.Owners);
            snapshot.Players.AddRange(_confirmed.Players);
            _mediator.SendPaintSnapshot(actorId, snapshot);
        }

        void OnSnapshotReceived(PaintSnapshot snapshot)
        {
            if (IsAuthority) return;
            if (snapshot.Width != _confirmed.Layout.Width || snapshot.Height != _confirmed.Layout.Height)
            {
                Debug.LogError($"[PaintSystem] El Master mandó una grilla de {snapshot.Width} x {snapshot.Height} y la de este mapa es " +
                               $"{_confirmed.Layout.Width} x {_confirmed.Layout.Height}. Se ignora: revisar que todos tengan la misma versión de la escena.", this);
                return;
            }

            _confirmed.Load(snapshot.Teams, snapshot.Owners, snapshot.Players);
            _predicted.Clear();
            for (int i = 0; i < _confirmed.CellCount; i++)
                SetDisplay(i, _confirmed.GetTeam(i));
        }

        #endregion

        #region Predicción local

        void Predict(int cell, byte team)
        {
            if (_display[cell] == team) return;

            _predicted[cell] = Time.time;
            SetDisplay(cell, team);
        }

        void ExpirePredictions()
        {
            if (_predicted.Count == 0) return;

            float limit = Time.time - _predictionTimeout;
            _expired.Clear();
            foreach (KeyValuePair<int, float> pair in _predicted)
                if (pair.Value < limit) _expired.Add(pair.Key);

            foreach (int cell in _expired)
            {
                _predicted.Remove(cell);
                SetDisplay(cell, _confirmed.GetTeam(cell));
            }
        }

        #endregion

        void SetDisplay(int cell, byte team)
        {
            if (_display[cell] == team) return;
            _display[cell] = team;
            DisplayChanged?.Invoke(cell, team);
        }
    }
}
