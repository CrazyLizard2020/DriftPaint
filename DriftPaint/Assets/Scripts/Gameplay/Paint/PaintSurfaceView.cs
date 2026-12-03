using DriftPaint.Teams;
using UnityEngine;

namespace DriftPaint.Paint
{
    /// <summary>
    /// Muestra la grilla que se ve en una textura de un pixel por celda (128 x 128 px en una grilla de
    /// 128 x 128) sobre el piso. Solo se escriben los pixeles de las celdas que cambian y la textura se sube una
    /// vez por frame. Es solo visual: nunca se manda por red.
    /// Al empezar acomoda el quad sobre la grilla del PaintSystem y le pasa a los shaders dónde está y cuánto
    /// mide (_PaintGrid: esquina X, esquina Z, ancho, largo).
    /// </summary>
    [RequireComponent(typeof(MeshRenderer))]
    public class PaintSurfaceView : MonoBehaviour
    {
        [SerializeField] PaintSystem _paint;
        [SerializeField] TeamPaletteSO _palette;
        [SerializeField] MeshRenderer[] _ramps;
        [Tooltip("Mueve y escala este quad para que cubra justo la grilla del PaintSystem. Apagarlo solo si el " +
                 "piso pintado no es un quad acostado (rotación 90, 0, 0).")]
        [SerializeField] bool _fitToGrid = true;

        static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        /// <summary>Global que leen los shaders de pintura. Con ancho 0 usan la grilla de 128 x 128 centrada.</summary>
        static readonly int PaintGridId = Shader.PropertyToID("_PaintGrid");

        Texture2D _texture;
        Color32[] _pixels;
        Color32 _colorA;
        Color32 _colorB;
        bool _dirty;

        void Awake()
        {
            PaintGridLayout layout = _paint != null ? _paint.Layout : PaintGridLayout.Default;
            if (_fitToGrid)
            {
                transform.position = new Vector3(layout.Center.x, transform.position.y, layout.Center.y);
                transform.localScale = new Vector3(layout.Width, layout.Height, transform.localScale.z);
            }
            Shader.SetGlobalVector(PaintGridId, new Vector4(layout.OriginX, layout.OriginZ, layout.Width, layout.Height));

            _texture = new Texture2D(layout.Width, layout.Height, TextureFormat.RGBA32, false)
            {
                name = "PaintSurface",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            _pixels = new Color32[layout.CellCount];
            _texture.SetPixels32(_pixels);
            _texture.Apply(false);

            _colorA = _palette != null ? (Color32)_palette.Get(TeamId.A).Main : new Color32(24, 223, 240, 255);
            _colorB = _palette != null ? (Color32)_palette.Get(TeamId.B).Main : new Color32(255, 122, 26, 255);

            var block = new MaterialPropertyBlock();
            var meshRenderer = GetComponent<MeshRenderer>();
            meshRenderer.GetPropertyBlock(block);
            block.SetTexture(BaseMapId, _texture); // nombre de la textura principal en los shaders de URP.
            block.SetTexture(MainTexId, _texture); // nombre de la textura principal en los shaders viejos de Unity (Built-in) y en algunos shaders genéricos. El shader de la pintura no lo usa.
            meshRenderer.SetPropertyBlock(block);
            if (_ramps != null)
                foreach (var ramp in _ramps)
                    if (ramp != null) ramp.SetPropertyBlock(block);
        }

        void OnEnable()
        {
            if (_paint == null) return;
            _paint.DisplayChanged += OnDisplayChanged;

            for (int i = 0; i < _pixels.Length; i++)
                _pixels[i] = ColorOf(_paint.GetDisplayTeam(i));
            _dirty = true;
        }

        void OnDisable()
        {
            if (_paint != null) _paint.DisplayChanged -= OnDisplayChanged;
        }

        void OnDestroy()
        {
            if (_texture != null) Destroy(_texture);
            Shader.SetGlobalVector(PaintGridId, Vector4.zero);
        }

        void OnDisplayChanged(int cell, byte team)
        {
            _pixels[cell] = ColorOf(team);
            _dirty = true;
        }

        void LateUpdate()
        {
            if (!_dirty) return;
            _dirty = false;
            _texture.SetPixels32(_pixels);
            _texture.Apply(false);
        }

        Color32 ColorOf(byte team)
        {
            switch (team)
            {
                case TeamId.A: return _colorA;
                case TeamId.B: return _colorB;
                default: return new Color32(0, 0, 0, 0);
            }
        }
    }
}
