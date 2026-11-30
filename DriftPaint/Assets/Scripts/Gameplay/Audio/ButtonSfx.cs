using UnityEngine;
using UnityEngine.UI;

namespace DriftPaint.Audio
{
    /// <summary>
    /// Hace sonar el botón cuando se aprieta, con el mouse, el teclado o el joystick. Solo suena si el
    /// botón de verdad responde: uno no interactuable queda en silencio.
    /// <para>
    /// La puesta al día de escenas lo agrega a todos los botones. Para silenciar uno, destildar el componente;
    /// para darle otro sonido, cargar clips en <c>Sonido propio</c>.
    /// </para>
    /// </summary>
    [RequireComponent(typeof(Button))]
    public sealed class ButtonSfx : MonoBehaviour
    {
        [Tooltip("Biblioteca de efectos: suena su click de Interfaz.")]
        [SerializeField] SfxLibrarySO _library;
        [Tooltip("Sonido propio de este botón. Vacío: el click de la biblioteca.")]
        [SerializeField] SfxClip _override = new SfxClip();

        void Awake()
        {
            GetComponent<Button>().onClick.AddListener(OnClick);
        }

        void OnClick()
        {
            // Solo mira el tilde del componente: si otro listener del botón ya cerró su panel, igual suena.
            if (!enabled) return;
            if (_override != null && _override.HasClips) UiSfx.PlayClick(_override);
            else if (_library != null) UiSfx.PlayClick(_library.ButtonPress);
        }
    }
}
