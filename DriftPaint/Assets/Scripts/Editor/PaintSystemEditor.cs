using DriftPaint.Paint;
using UnityEditor;
using UnityEngine;

namespace DriftPaint.EditorTools
{
    /// <summary>
    /// Inspector del PaintSystem: muestra cuántas celdas tiene la grilla contra el máximo que admite la red y
    /// avisa cuando un tamaño se rechazó por pasarse.
    /// </summary>
    [CustomEditor(typeof(PaintSystem))]
    public sealed class PaintSystemEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var paint = (PaintSystem)target;
            Vector2Int size = serializedObject.FindProperty("_gridSize").vector2IntValue;
            long cells = (long)size.x * size.y;
            float usage = cells / (float)PaintGridLayout.MaxCells;

            EditorGUILayout.Space();
            Rect bar = EditorGUILayout.GetControlRect(false, EditorGUIUtility.singleLineHeight);
            EditorGUI.ProgressBar(bar, Mathf.Clamp01(usage),
                $"{size.x} x {size.y} = {cells:N0} de {PaintGridLayout.MaxCells:N0} celdas ({usage:P0})");

            if (!string.IsNullOrEmpty(paint.GridSizeWarning))
                EditorGUILayout.HelpBox(paint.GridSizeWarning, MessageType.Warning);
            else if (usage > 0.75f)
                EditorGUILayout.HelpBox("La grilla está cerca del máximo. El snapshot para quien entra tarde pesa hasta " +
                                        $"{(cells + 3) / 4 / 1024f:0.#} KB de equipos más los dueños.", MessageType.Info);

            EditorGUILayout.HelpBox("El piso, las paredes y los spawns no se mueven solos: el recuadro celeste en la " +
                                    "Scene view (con este objeto seleccionado) marca dónde se puede pintar. El quad de " +
                                    "la pintura se acomoda solo al empezar la partida.", MessageType.None);
        }
    }
}
