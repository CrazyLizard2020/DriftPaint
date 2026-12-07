
using System.Collections;
using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using Photon.Voice.PUN;
using Photon.Voice.Unity;
using DriftPaint.Net;

namespace DriftPaint.Transport
{
    public sealed class PhotonVoiceManager : MonoBehaviourPunCallbacks, IVoiceManager
    {
        readonly HashSet<GameObject> _registeredCars =
    new HashSet<GameObject>();

        [Header("Photon Voice")]
        [SerializeField] PunVoiceClient _voiceClient;
        [SerializeField] Recorder _primaryRecorder;
        [SerializeField] GameObject _speakerPrefab;
        [SerializeField] bool _usePunAuthValues = true;

        [Header("Micrófono")]
        [SerializeField] Key _toggleKey = Key.V;

        [Header("Volumen de voz")]
        [SerializeField, Range(0.5f, 3f)]
        float _voiceVolume = 1.5f;

        [Header("Audio 3D")]
        [SerializeField, Min(0.1f)] float _minDistance = 1f;
        [SerializeField, Min(1f)] float _maxDistance = 20f;

        readonly Dictionary<GameObject, Coroutine> _speakerRoutines =
            new Dictionary<GameObject, Coroutine>();

        public bool IsMicrophoneEnabled =>
            _primaryRecorder != null &&
            _primaryRecorder.RecordingEnabled;

        public float MaxDistance => _maxDistance;

        void Awake()
        {
            if (_voiceClient == null)
                _voiceClient = PunVoiceClient.Instance;

            if (_voiceClient == null)
            {
                Debug.LogError(
                    "PhotonVoiceManager: no se encontró PunVoiceClient.",
                    this);
                enabled = false;
                return;
            }

            if (_primaryRecorder == null || _speakerPrefab == null)
            {
                Debug.LogError(
                    "PhotonVoiceManager: asigná PrimaryRecorder y SpeakerPrefab.",
                    this);
                enabled = false;
                return;
            }

            if (!_speakerPrefab.TryGetComponent(out Speaker _))
            {
                Debug.LogError(
                    "PhotonVoiceManager: el prefab asignado no tiene Speaker.",
                    this);
                enabled = false;
                return;
            }

            // Photon Voice utiliza la misma configuración de aplicación que PUN.
            _voiceClient.UsePunAppSettings = true;
            _voiceClient.UsePunAuthValues = _usePunAuthValues;

            // La conexión de voz sigue el estado de la sala PUN.
            _voiceClient.AutoConnectAndJoin = true;

            // Un único Recorder para el jugador local.
            _voiceClient.PrimaryRecorder = _primaryRecorder;
            _voiceClient.SpeakerPrefab = _speakerPrefab;

            // El micrófono comienza apagado.
            _primaryRecorder.RecordingEnabled = false;

            ValidateDistances();
        }

        void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;

            KeyControl key = keyboard.FindKeyOnCurrentKeyboardLayout(
                _toggleKey.ToString());

            if (key != null && key.wasPressedThisFrame)
                ToggleMicrophone();
        }

        public void ToggleMicrophone()
        {
            if (_primaryRecorder == null) return;

            if (!PhotonNetwork.InRoom)
            {
                Debug.LogWarning(
                    "No podés activar el micrófono fuera de una sala.");
                return;
            }

            _primaryRecorder.RecordingEnabled =
                !_primaryRecorder.RecordingEnabled;

            Debug.Log(
                $"[Voice] Micrófono: " +
                $"{(_primaryRecorder.RecordingEnabled ? "ACTIVADO" : "DESACTIVADO")}");
        }

        public void SetMicrophoneEnabled(bool enabled)
        {
            if (_primaryRecorder == null) return;

            _primaryRecorder.RecordingEnabled =
                enabled && PhotonNetwork.InRoom;
        }

        /// <summary>
        /// Registra un auto remoto y configura su Speaker cuando Photon Voice
        /// termina de vincularlo con el stream correspondiente.
        /// </summary>
        public void RegisterRemoteCar(GameObject car)
        {
            if (car == null || _registeredCars.Contains(car))
                return;

            if (!car.TryGetComponent(out PhotonVoiceView voiceView))
            {
                Debug.LogWarning(
                    $"[Voice] {car.name} no tiene PhotonVoiceView.",
                    car);
                return;
            }

            _registeredCars.Add(car);

            _speakerRoutines[car] =
                StartCoroutine(ConfigureSpeaker(car, voiceView));
        }

        IEnumerator ConfigureSpeaker(
     GameObject car,
     PhotonVoiceView voiceView)
        {
            float timeout = 10f;
            float elapsed = 0f;

            while (car != null &&
                   voiceView != null &&
                   voiceView.SpeakerInUse == null &&
                   elapsed < timeout)
            {
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            if (car != null && voiceView != null)
            {
                Speaker speaker = voiceView.SpeakerInUse;

                if (speaker != null)
                    ConfigureSpatialAudio(speaker);
                else
                    Debug.LogWarning(
                        $"[Voice] No se recibió Speaker para {car.name}.",
                        car);
            }

            if (car != null)
                _speakerRoutines.Remove(car);
        }

        void ConfigureSpatialAudio(Speaker speaker)
        {
            AudioSource source = speaker.GetComponent<AudioSource>();

            if (source == null)
                source = speaker.GetComponentInChildren<AudioSource>(true);

            if (source == null)
            {
                Debug.LogWarning(
                    "[Voice] El Speaker no tiene AudioSource.",
                    speaker);
                return;
            }

            source.spatialBlend = 1f;
            source.minDistance = _minDistance;
            source.maxDistance = _maxDistance;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.dopplerLevel = 0f;

            source.volume = _voiceVolume;
        }

        public void UnregisterRemoteCar(GameObject car)
        {
            if (car == null) return;

            _registeredCars.Remove(car);

            if (_speakerRoutines.TryGetValue(car, out Coroutine routine))
            {
                if (routine != null)
                    StopCoroutine(routine);

                _speakerRoutines.Remove(car);
            }
        }

        void ValidateDistances()
        {
            _minDistance = Mathf.Max(0.1f, _minDistance);
            _maxDistance = Mathf.Max(_minDistance + 0.1f, _maxDistance);
        }

        void OnValidate()
        {
            ValidateDistances();
        }

        public override void OnLeftRoom()
        {
            SetMicrophoneEnabled(false);
        }

        public override void OnDisconnected(DisconnectCause cause)
        {
            SetMicrophoneEnabled(false);
        }

        void OnDestroy()
        {
            SetMicrophoneEnabled(false);

            foreach (Coroutine routine in _speakerRoutines.Values)
                if (routine != null)
                    StopCoroutine(routine);

            _speakerRoutines.Clear();
            _registeredCars.Clear();
        }

        void OnEnable()
        {
            VoiceServices.Manager = this;
        }

        void OnDisable()
        {
            if (VoiceServices.Manager == this)
                VoiceServices.Manager = null;
        }
    }
}
