using System.Collections;
using DriftPaint.Audio;
using DriftPaint.Match;
using DriftPaint.Net;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DriftPaint.UI.Menu
{
    /// <summary>
    /// Elige qué pantalla del menú se ve según el estado de la conexión, muestra los avisos de espera
    /// y de error, y carga la escena de partida cuando la sala arranca.
    /// </summary>
    public class MenuFlow : MonoBehaviour
    {
        [Header("Pantallas")]
        [SerializeField] GameObject _mainMenu;
        [SerializeField] GameObject _rooms;
        [SerializeField] GameObject _lobby;

        [Header("Aviso de espera")]
        [SerializeField] GameObject _busyRoot;
        [SerializeField] TMP_Text _busyText;

        [Header("Aviso de error")]
        [SerializeField] GameObject _errorRoot;
        [SerializeField] TMP_Text _errorText;
        [SerializeField] Button _errorCloseButton;

        [Header("Sonido")]
        [Tooltip("Biblioteca de efectos: su sonido de arranque (Interfaz) suena cuando el host empieza la partida.")]
        [SerializeField] SfxLibrarySO _uiSfx;

        INetworkMediator _mediator;
        bool _loadingMatch;
        // El host empezó la partida desde el lobby: suena el arranque cuando empiece la carga.
        bool _matchStartSfxPending;
        Coroutine _waitingForMenu;

        void Awake()
        {
            if (_errorCloseButton != null) _errorCloseButton.onClick.AddListener(HideError);
            if (_errorRoot != null) _errorRoot.SetActive(false);
        }

        void OnEnable()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            _mediator = NetworkServices.Mediator;
            if (_mediator == null)
            {
                ShowOnly(_mainMenu);
                SetBusy(null);
                ShowError("La red no está inicializada. Revisá que el ensamblado DriftPaint.App esté en el proyecto.");
                return;
            }

            _mediator.StateChanged += Refresh;
            _mediator.ErrorRaised += ShowError;
            _mediator.PhaseChanged += OnPhaseChanged;
            Refresh();
        }

        void OnDisable()
        {
            if (_waitingForMenu != null)
            {
                StopCoroutine(_waitingForMenu);
                _waitingForMenu = null;
            }
            if (_mediator == null) return;
            _mediator.StateChanged -= Refresh;
            _mediator.ErrorRaised -= ShowError;
            _mediator.PhaseChanged -= OnPhaseChanged;
        }

        void Refresh()
        {
            switch (_mediator.State)
            {
                case ConnectionState.Disconnected:
                    ShowOnly(_mainMenu);
                    SetBusy(null);
                    break;
                case ConnectionState.Connecting:
                    SetBusy("CONECTANDO...");
                    break;
                case ConnectionState.InLobby:
                    ShowOnly(_rooms);
                    SetBusy(null);
                    break;
                case ConnectionState.JoiningRoom:
                    SetBusy("ENTRANDO A LA SALA...");
                    break;
                case ConnectionState.InRoom:
                    ShowOnly(_lobby);
                    SetBusy(_loadingMatch ? "CARGANDO PARTIDA..." : null);
                    TryLoadMatch(_mediator.Phase);
                    break;
                case ConnectionState.LeavingRoom:
                    SetBusy("SALIENDO DE LA SALA...");
                    break;
                case ConnectionState.Reconnecting:
                    SetBusy("RECONECTANDO...");
                    break;
            }
        }

        void OnPhaseChanged(MatchPhase phase)
        {
            // La sala pasa a jugar mientras estamos en el lobby: el host la empezó. Al entrar o volver
            // a una partida ya empezada la carga llega por el cambio de estado y no suena.
            if (!phase.IsBetweenMatches() && _lobby != null && _lobby.activeInHierarchy) _matchStartSfxPending = true;
            TryLoadMatch(phase);
        }

        void TryLoadMatch(MatchPhase phase)
        {
            if (phase.IsBetweenMatches()) _matchStartSfxPending = false;
            if (_loadingMatch || _mediator.State != ConnectionState.InRoom || phase.IsBetweenMatches()) return;
            // OnEnable del menú puede ocurrir antes de que termine la vuelta desde resultados.
            if (SceneLoader.IsLoading)
            {
                if (_waitingForMenu == null)
                    _waitingForMenu = StartCoroutine(WaitForMenu());
                return;
            }

            string mapId = _mediator.CurrentRoom.MapId;
            string scene = MapCatalog.SceneFor(mapId);
            if (!SceneLoader.CanLoad(scene))
            {
                Loading.LoadingScreen.Hide();
                ShowError(string.Format(GameLanguage.Text("La escena \"{0}\" no está en la lista de escenas del build. Generala con DriftPaint > Generar escena de partida."), scene));
                return;
            }

            _loadingMatch = SceneLoader.Load(scene, keepReceivedObjects: true);
            if (!_loadingMatch) return;
            if (_matchStartSfxPending && _uiSfx != null) UiSfx.PlaySting(_uiSfx.MatchStart);
            _matchStartSfxPending = false;
            SetBusy("CARGANDO PARTIDA...");
            // También al volver a una partida empezada: ahí se cierra apenas termina de cargar la escena.
            Loading.LoadingScreen.Show(mapId);
        }

        IEnumerator WaitForMenu()
        {
            while (SceneLoader.IsLoading) yield return null;
            _waitingForMenu = null;
            TryLoadMatch(_mediator.Phase);
        }

        void ShowOnly(GameObject screen)
        {
            if (_mainMenu != null) _mainMenu.SetActive(screen == _mainMenu);
            if (_rooms != null) _rooms.SetActive(screen == _rooms);
            if (_lobby != null) _lobby.SetActive(screen == _lobby);
        }

        void SetBusy(string message)
        {
            if (_busyRoot == null) return;
            bool show = !string.IsNullOrEmpty(message);
            _busyRoot.SetActive(show);
            if (show && _busyText != null) _busyText.text = GameLanguage.Text(message);
        }

        void ShowError(string message)
        {
            if (_errorRoot == null) return;
            _errorRoot.SetActive(true);
            if (_errorText != null) _errorText.text = GameLanguage.Text(message);
        }

        void HideError()
        {
            if (_errorRoot != null) _errorRoot.SetActive(false);
        }
    }
}
