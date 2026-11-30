using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DriftPaint.Save;
using UnityEditor;
using UnityEngine;

namespace DriftPaint.EditorTools
{
    /// <summary>
    /// Lista los archivos de guardado de todas las copias del juego, muestra el JSON desencriptado y
    /// permite editarlo y volver a encriptarlo. También muestra las copias .bad (archivos dañados) y
    /// .bak (versiones anteriores a una migración).
    /// </summary>
    public sealed class SaveFilesWindow : EditorWindow
    {
        sealed class Entry
        {
            public string Path;
            public string Title;
            public string Detail;
        }

        readonly List<Entry> _entries = new List<Entry>();
        string _selected;
        string _text = "";
        string _loadedText = "";
        DateTime _loadedWriteTime;
        string _error;
        string _message;
        bool _changedOutside;
        Vector2 _listScroll, _textScroll;
        GUIStyle _mono;

        bool Dirty => _text != _loadedText;
        bool IsThisCopy(string path) => string.Equals(System.IO.Path.GetFullPath(path),
            System.IO.Path.GetFullPath(SaveSystem.FilePath), StringComparison.OrdinalIgnoreCase);

        [MenuItem("DriftPaint/Guardado/Archivos de guardado")]
        public static void Open() => GetWindow<SaveFilesWindow>("Guardado");

        void OnEnable() => Refresh();
        void OnFocus() => Refresh();

        // Se revisa fuera de OnGUI si el juego volvió a escribir el archivo abierto.
        void OnInspectorUpdate()
        {
            if (_selected == null || _error != null || !File.Exists(_selected)) return;
            if (File.GetLastWriteTimeUtc(_selected) == _loadedWriteTime) return;
            if (Dirty) _changedOutside = true;
            else Select(_selected);
            Repaint();
        }

        void Refresh()
        {
            _entries.Clear();
            if (Directory.Exists(SaveSystem.Folder))
            {
                foreach (FileInfo file in new DirectoryInfo(SaveSystem.Folder).GetFiles()
                             .Where(f => !f.Name.EndsWith(".tmp"))
                             .OrderByDescending(f => f.LastWriteTimeUtc))
                    _entries.Add(Describe(file));
            }
            if (_selected != null && !File.Exists(_selected)) Select(null);
            Repaint();
        }

        Entry Describe(FileInfo file)
        {
            string detail;
            try
            {
                SaveData data = JsonUtility.FromJson<SaveData>(SaveSystem.ReadJson(file.FullName));
                string nickname = string.IsNullOrEmpty(data.Nickname) ? "sin nickname" : data.Nickname;
                detail = $"{nickname} · v{data.Version} · {file.LastWriteTime:dd/MM HH:mm}";
            }
            catch (Exception)
            {
                detail = $"No se puede leer · {file.LastWriteTime:dd/MM HH:mm}";
            }
            string title = file.Name + (IsThisCopy(file.FullName) ? "  (esta copia)" : "");
            return new Entry { Path = file.FullName, Title = title, Detail = detail };
        }

        void Select(string path)
        {
            _selected = path;
            _error = _message = null;
            _changedOutside = false;
            _text = _loadedText = "";
            if (path == null) return;
            try
            {
                _loadedText = _text = Indent(SaveSystem.ReadJson(path));
                _loadedWriteTime = File.GetLastWriteTimeUtc(path);
            }
            catch (Exception exception)
            {
                _error = $"No se pudo desencriptar el archivo: {exception.Message}";
            }
            GUI.FocusControl(null);
        }

        void OnGUI()
        {
            _mono ??= new GUIStyle(EditorStyles.textArea) { font = Font.CreateDynamicFontFromOSFont("Consolas", 12), wordWrap = false };

            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("Actualizar", EditorStyles.toolbarButton, GUILayout.Width(80))) Run(Refresh);
                if (GUILayout.Button("Abrir carpeta", EditorStyles.toolbarButton, GUILayout.Width(95)))
                {
                    Directory.CreateDirectory(SaveSystem.Folder);
                    EditorUtility.RevealInFinder(SaveSystem.Folder + System.IO.Path.DirectorySeparatorChar);
                }
                GUILayout.FlexibleSpace();
                GUILayout.Label($"Formato actual: v{SaveMigrations.CurrentVersion}", EditorStyles.miniLabel);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                DrawList();
                DrawFile();
            }
        }

        void DrawList()
        {
            using var scroll = new EditorGUILayout.ScrollViewScope(_listScroll, GUILayout.Width(280));
            _listScroll = scroll.scrollPosition;
            if (_entries.Count == 0)
            {
                EditorGUILayout.HelpBox("Todavía no hay archivos. Se crean al jugar.", MessageType.Info);
                return;
            }
            foreach (Entry entry in _entries)
            {
                bool selected = entry.Path == _selected;
                var style = new GUIStyle(EditorStyles.helpBox) { richText = true };
                string label = $"<b>{entry.Title}</b>\n{entry.Detail}";
                Color previous = GUI.backgroundColor;
                if (selected) GUI.backgroundColor = new Color(0.45f, 0.75f, 1f);
                if (GUILayout.Button(label, style) && !selected && ConfirmDiscard()) Run(() => Select(entry.Path));
                GUI.backgroundColor = previous;
            }
        }

        void DrawFile()
        {
            using var column = new EditorGUILayout.VerticalScope();
            if (_selected == null)
            {
                EditorGUILayout.HelpBox("Elegí un archivo de la lista para ver lo que tiene guardado.", MessageType.None);
                return;
            }

            EditorGUILayout.SelectableLabel(_selected, EditorStyles.miniLabel, GUILayout.Height(16));
            if (_error != null)
            {
                EditorGUILayout.HelpBox(_error, MessageType.Error);
                return;
            }

            if (_changedOutside &&
                HelpButton("El juego volvió a escribir este archivo. Tus cambios sin guardar quedarían viejos.", "Recargar"))
                Run(() => Select(_selected));
            if (_message != null) EditorGUILayout.HelpBox(_message, MessageType.Info);

            using (var scroll = new EditorGUILayout.ScrollViewScope(_textScroll))
            {
                _textScroll = scroll.scrollPosition;
                _text = EditorGUILayout.TextArea(_text, _mono, GUILayout.ExpandHeight(true));
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!Dirty))
                {
                    if (GUILayout.Button("Guardar cambios", GUILayout.Height(24))) Run(SaveEdits);
                    if (GUILayout.Button("Descartar", GUILayout.Height(24))) Run(() => Select(_selected));
                }
                if (GUILayout.Button("Borrar archivo", GUILayout.Height(24), GUILayout.Width(110))) Run(DeleteSelected);
            }
        }

        /// <summary>Ejecuta una acción que cambia la ventana y corta este OnGUI para que Unity lo vuelva a armar.</summary>
        static void Run(Action action)
        {
            action();
            GUIUtility.ExitGUI();
        }

        static bool HelpButton(string message, string button)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.HelpBox(message, MessageType.Warning);
                return GUILayout.Button(button, GUILayout.Width(80), GUILayout.Height(38));
            }
        }

        void SaveEdits()
        {
            try
            {
                if (JsonUtility.FromJson<SaveData>(_text) == null) throw new ArgumentException("El JSON está vacío.");
            }
            catch (ArgumentException exception)
            {
                EditorUtility.DisplayDialog("JSON inválido", $"No se guardó el archivo.\n\n{exception.Message}", "OK");
                return;
            }

            SaveSystem.WriteJson(_selected, _text);
            if (IsThisCopy(_selected))
            {
                // El juego (o el editor) relee el archivo la próxima vez que pida un dato.
                SaveSystem.Reload();
            }
            string selected = _selected;
            Refresh();
            Select(selected);
            _message = IsThisCopy(selected) && Application.isPlaying
                ? "Guardado. El juego ya lee los valores nuevos. Idioma y pantalla se aplican al reiniciar."
                : "Guardado y encriptado.";
        }

        void DeleteSelected()
        {
            string name = System.IO.Path.GetFileName(_selected);
            if (!EditorUtility.DisplayDialog("Borrar archivo", $"¿Borrar {name}? No se puede deshacer.", "Borrar", "Cancelar"))
                return;
            File.Delete(_selected);
            if (IsThisCopy(_selected)) SaveSystem.Reload();
            Select(null);
            Refresh();
        }

        bool ConfirmDiscard() =>
            !Dirty || EditorUtility.DisplayDialog("Cambios sin guardar", "¿Descartar los cambios del archivo actual?", "Descartar", "Cancelar");

        /// <summary>Indenta el JSON que escribe JsonUtility (todo en una línea) para leerlo y editarlo cómodo.</summary>
        static string Indent(string json)
        {
            var builder = new StringBuilder();
            int depth = 0;
            bool inString = false;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (inString)
                {
                    builder.Append(c);
                    if (c == '\\' && i + 1 < json.Length) builder.Append(json[++i]);
                    else if (c == '"') inString = false;
                    continue;
                }
                switch (c)
                {
                    case '"':
                        inString = true;
                        builder.Append(c);
                        break;
                    case '{':
                    case '[':
                        builder.Append(c).Append('\n').Append(' ', ++depth * 4);
                        break;
                    case '}':
                    case ']':
                        builder.Append('\n').Append(' ', --depth * 4).Append(c);
                        break;
                    case ',':
                        builder.Append(c).Append('\n').Append(' ', depth * 4);
                        break;
                    case ':':
                        builder.Append(": ");
                        break;
                    default:
                        if (!char.IsWhiteSpace(c)) builder.Append(c);
                        break;
                }
            }
            return builder.ToString();
        }
    }
}
