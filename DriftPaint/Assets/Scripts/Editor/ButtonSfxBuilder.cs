using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using DriftPaint.Audio;
using DriftPaint.UI.Menu;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DriftPaint.EditorTools
{
    /// <summary>
    /// Le agrega <see cref="ButtonSfx"/> a cada botón de las escenas y los prefabs, así todos suenan al
    /// apretarlos. Un botón que ya lo tiene no se toca: si se destildó o se le dio otro sonido, se conserva.
    /// </summary>
    public static class ButtonSfxBuilder
    {
        const string ButtonScriptGuid = "4e29b1a8efbd4b44bb3f3716e73f07ff";
        const string SfxScriptGuid = "756fc17fdb804c5b8fac6ffe0946acf1";
        const string MenuFlowScriptGuid = "89a22927c620fe047be208ce1d9a4ad3";
        // SfxLibrary.asset, en ScriptableObjectPaths.SfxLibrary.
        const string LibraryGuid = "97f4dbee613c817449e9fb8142735de4";
        const string PrefabsFolder = "Assets/Prefabs";

        /// <summary>Hay más botones que componentes de sonido en el archivo de la escena o del prefab.</summary>
        public static bool Pending(string assetText) =>
            Count(assetText, ButtonScriptGuid) > Count(assetText, SfxScriptGuid);

        static int Count(string text, string guid) => Regex.Matches(text, "guid: " + guid).Count;

        public static void Install(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
                Install(root);
        }

        public static bool PrefabsOutdated() => PendingPrefabs().Any();

        public static void UpdatePrefabs()
        {
            foreach (string path in PendingPrefabs().ToList())
            {
                GameObject contents = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    if (Install(contents) > 0) PrefabUtility.SaveAsPrefabAsset(contents, path);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(contents);
                }
            }
        }

        static IEnumerable<string> PendingPrefabs()
        {
            if (!Directory.Exists(PrefabsFolder)) yield break;
            foreach (string file in Directory.GetFiles(PrefabsFolder, "*.prefab", SearchOption.AllDirectories))
                if (Pending(File.ReadAllText(file))) yield return file.Replace('\\', '/');
        }

        /// <summary>Agrega el sonido a los botones que no lo tienen. Devuelve cuántos agregó.</summary>
        public static int Install(GameObject root)
        {
            SfxLibrarySO library = Library();
            int added = 0;
            foreach (Button button in root.GetComponentsInChildren<Button>(true))
            {
                if (button.GetComponent<ButtonSfx>() != null) continue;
                var sfx = button.gameObject.AddComponent<ButtonSfx>();
                var data = new SerializedObject(sfx);
                data.FindProperty("_library").objectReferenceValue = library;
                data.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(button.gameObject);
                added++;
            }
            return added;
        }

        /// <summary>El MenuFlow del menú todavía no apunta a la biblioteca de efectos para el sonido de arranque.</summary>
        public static bool MenuPending(string sceneText) =>
            sceneText.Contains("guid: " + MenuFlowScriptGuid) && !sceneText.Contains("_uiSfx: {fileID: 11400000, guid: " + LibraryGuid);

        /// <summary>Conecta el MenuFlow con la biblioteca de efectos, para el sonido de arranque de la partida.</summary>
        public static void InstallMenu(Scene scene)
        {
            SfxLibrarySO library = Library();
            foreach (GameObject root in scene.GetRootGameObjects())
            foreach (MenuFlow flow in root.GetComponentsInChildren<MenuFlow>(true))
            {
                var data = new SerializedObject(flow);
                data.FindProperty("_uiSfx").objectReferenceValue = library;
                data.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(flow);
            }
        }

        static SfxLibrarySO Library() => AssetDatabase.LoadAssetAtPath<SfxLibrarySO>(ScriptableObjectPaths.SfxLibrary);
    }
}
