using System;
using System.Collections.Generic;
using DriftPaint.Cars;
using DriftPaint.Teams;
using UnityEngine;

namespace DriftPaint.Paint
{
    /// <summary>Celdas en pie y robos de un jugador.</summary>
    public struct PlayerPaintCount
    {
        public int ActorId;
        /// <summary>Celdas que hoy tienen la pintura de este jugador.</summary>
        public int Standing;
        /// <summary>Celdas que este jugador le pintó encima al otro equipo.</summary>
        public int Steals;
    }

    /// <summary>
    /// Forma de la grilla de pintura: cantidad de celdas de 1 x 1 m en X y en Z, y la esquina de la grilla en
    /// el mundo. Cada mapa define la suya en el PaintSystem de su escena.
    /// </summary>
    public readonly struct PaintGridLayout : IEquatable<PaintGridLayout>
    {
        /// <summary>Lado de la grilla de los mapas que no definen otro tamaño.</summary>
        public const int DefaultSize = 128;
        /// <summary>
        /// Celdas como máximo: los cambios viajan por red con el índice de celda en un ushort (0 a 65535),
        /// así que entran 256 x 256 o cualquier rectángulo de esa superficie.
        /// </summary>
        public const int MaxCells = ushort.MaxValue + 1;

        /// <summary>Grilla de 128 x 128 centrada en el origen: la arena va de -64 a 64 m.</summary>
        public static readonly PaintGridLayout Default = Centered(DefaultSize, DefaultSize, Vector2.zero);

        public readonly int Width;
        public readonly int Height;
        /// <summary>Coordenada de mundo (X, Z) de la esquina de la celda 0.</summary>
        public readonly Vector2 Origin;

        public PaintGridLayout(int width, int height, Vector2 origin)
        {
            if (!IsValidSize(width, height))
                throw new ArgumentOutOfRangeException(nameof(width),
                    $"La grilla de pintura de {width} x {height} no es válida: cada lado tiene que ser de al menos 1 celda y el total no puede pasar de {MaxCells} celdas.");
            Width = width;
            Height = height;
            Origin = origin;
        }

        /// <summary>Grilla de width x height celdas con su centro en center (X, Z del mundo).</summary>
        public static PaintGridLayout Centered(int width, int height, Vector2 center) =>
            new PaintGridLayout(width, height, center - new Vector2(width, height) * 0.5f);

        public static bool IsValidSize(int width, int height) => width >= 1 && height >= 1 && (long)width * height <= MaxCells;

        public int CellCount => Width * Height;
        public float OriginX => Origin.x;
        public float OriginZ => Origin.y;
        public Vector2 Size => new Vector2(Width, Height);
        public Vector2 Center => Origin + Size * 0.5f;

        public bool TryGetIndex(Vector3 worldPosition, out int index)
        {
            int x = Mathf.FloorToInt(worldPosition.x - Origin.x);
            int z = Mathf.FloorToInt(worldPosition.z - Origin.y);
            if (x < 0 || z < 0 || x >= Width || z >= Height)
            {
                index = -1;
                return false;
            }
            index = z * Width + x;
            return true;
        }

        public int IndexOf(int x, int z) => z * Width + x;

        /// <summary>Centro de la celda en el plano XZ.</summary>
        public Vector2 CellCenter(int index) => new Vector2(index % Width + Origin.x + 0.5f, index / Width + Origin.y + 0.5f);

        public bool Equals(PaintGridLayout other) => Width == other.Width && Height == other.Height && Origin == other.Origin;
        public override bool Equals(object obj) => obj is PaintGridLayout other && Equals(other);
        public override int GetHashCode() => (Width * 397) ^ Height ^ Origin.GetHashCode();
        public override string ToString() => $"{Width} x {Height} desde ({Origin.x}, {Origin.y})";
    }

    /// <summary>
    /// Territorio pintado: un byte por celda de 1 x 1 m (0 vacío, 1 Equipo A, 2 Equipo B) y el jugador
    /// que la pintó. Lleva los contadores por equipo y por jugador al aplicar cada cambio, así el puntaje
    /// nunca necesita recorrer la grilla.
    /// </summary>
    public sealed class PaintGrid : IPaintSurfaceQuery
    {
        public const int NoOwner = 0;

        readonly byte[] _teams;
        readonly int[] _owners;
        readonly Dictionary<int, PlayerPaintCount> _players = new Dictionary<int, PlayerPaintCount>();

        public PaintGrid() : this(PaintGridLayout.Default) { }

        public PaintGrid(PaintGridLayout layout)
        {
            Layout = layout;
            _teams = new byte[layout.CellCount];
            _owners = new int[layout.CellCount];
        }

        public PaintGridLayout Layout { get; }
        public int CellCount => _teams.Length;

        public int CountA { get; private set; }
        public int CountB { get; private set; }

        /// <summary>Celda que cambió de equipo: índice y equipo nuevo.</summary>
        public event Action<int, byte> CellChanged;

        public byte GetTeam(int index) => _teams[index];
        public int GetOwner(int index) => _owners[index];
        public int CountOf(byte team) => team == TeamId.A ? CountA : team == TeamId.B ? CountB : 0;

        public byte GetTeamAt(Vector3 worldPosition) => Layout.TryGetIndex(worldPosition, out int index) ? _teams[index] : TeamId.None;

        public PlayerPaintCount GetPlayer(int actorId) =>
            _players.TryGetValue(actorId, out PlayerPaintCount count) ? count : new PlayerPaintCount { ActorId = actorId };

        public IEnumerable<PlayerPaintCount> Players => _players.Values;

        /// <summary>
        /// Pinta una celda. Repintar el color del propio equipo no cambia nada, ni siquiera el dueño.
        /// Pintar encima del otro equipo cuenta como robo para quien pinta.
        /// </summary>
        public bool Paint(int index, byte team, int ownerActorId)
        {
            if ((uint)index >= CellCount || team == TeamId.None) return false;

            byte previousTeam = _teams[index];
            if (previousTeam == team) return false;

            int previousOwner = _owners[index];
            if (previousTeam != TeamId.None) AddStanding(previousOwner, -1, 0);
            AddStanding(ownerActorId, 1, previousTeam != TeamId.None ? 1 : 0);

            AddTeamCount(previousTeam, -1);
            AddTeamCount(team, 1);

            _teams[index] = team;
            _owners[index] = ownerActorId;
            CellChanged?.Invoke(index, team);
            return true;
        }

        /// <summary>Reemplaza todo el contenido, por ejemplo con lo que manda el Master a quien entra tarde.</summary>
        public void Load(byte[] teams, int[] owners, IEnumerable<PlayerPaintCount> players)
        {
            if (teams.Length != CellCount || owners.Length != CellCount)
                throw new ArgumentException($"La grilla recibida tiene {teams.Length} celdas y la de este mapa {CellCount}.");

            CountA = 0;
            CountB = 0;
            for (int i = 0; i < CellCount; i++)
            {
                byte team = teams[i];
                bool changed = _teams[i] != team;
                _teams[i] = team;
                _owners[i] = owners[i];
                AddTeamCount(team, 1);
                if (changed) CellChanged?.Invoke(i, team);
            }

            _players.Clear();
            foreach (PlayerPaintCount player in players)
                _players[player.ActorId] = player;
        }

        public void CopyTo(byte[] teams, int[] owners)
        {
            Array.Copy(_teams, teams, CellCount);
            Array.Copy(_owners, owners, CellCount);
        }

        internal static int RingOwner(byte team) => int.MinValue + team;

        void AddStanding(int actorId, int standing, int steals)
        {
            if (actorId == RingOwner(TeamId.A) || actorId == RingOwner(TeamId.B)) return;
            PlayerPaintCount count = GetPlayer(actorId);
            count.Standing += standing;
            count.Steals += steals;
            _players[actorId] = count;
        }

        void AddTeamCount(byte team, int delta)
        {
            if (team == TeamId.A) CountA += delta;
            else if (team == TeamId.B) CountB += delta;
        }
    }
}
