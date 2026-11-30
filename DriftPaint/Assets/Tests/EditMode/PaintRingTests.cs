using System.Linq;
using DriftPaint.Paint;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DriftPaint.Tests
{
    public class PaintRingTests
    {
        [TestCase(1, 1, 2, 2)]
        [TestCase(1, 2, 1, 2)]
        [TestCase(2, 2, 2, 2)]
        [TestCase(2, 3, 2, 3)]
        [TestCase(3, 3, 3, 3)]
        [TestCase(4, 3, 4, 3)]
        [TestCase(4, 4, 4, 4)]
        public void CargasPorEquipo(int a, int b, int expectedA, int expectedB)
        {
            var config = AssetDatabase.LoadAssetAtPath<PaintRingSettings>("Assets/ScriptableObjects/Paint/PaintRingSettings.asset");
            Assert.AreEqual(expectedA, config.Required(a,b));
            Assert.AreEqual(expectedB, config.Required(b,a));
        }

        [TestCase("Assets/Scenes/Match_DriftArena.unity", 2)]
        [TestCase("Assets/Scenes/Match_RoyalDriftRoad.unity", 3)]
        public void LosArosCuentanElCruceDelMedioDesdeLosDosLados(string path, int expected)
        {
            var scene = SceneManager.GetSceneByPath(path);
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                var rings = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<PaintRing>(true)).ToArray();
                Assert.AreEqual(expected, rings.Length);
                var config = AssetDatabase.LoadAssetAtPath<PaintRingSettings>("Assets/ScriptableObjects/Paint/PaintRingSettings.asset");
                float aperture = config.diameter / 2 - config.edgeClearance;
                foreach (var ring in rings)
                {
                    var ahead = ring.transform.forward;
                    var center = ring.transform.position;
                    // Por el medio cuenta en los dos sentidos, sin importar de dónde venga el auto.
                    Assert.IsTrue(ring.Crosses(center - ahead, center + ahead, aperture));
                    Assert.IsTrue(ring.Crosses(center + ahead, center - ahead, aperture));
                    Assert.IsTrue(ring.Crosses(center - ahead + Vector3.up * .5f, center + ahead - Vector3.up * .5f, aperture),
                        "Un cruce en diagonal, como tras un choque, también cuenta.");
                    // Por debajo, por el borde o sin atravesar el plano no cuenta.
                    var below = center - ring.transform.up * (config.diameter * .5f + 1f);
                    Assert.IsFalse(ring.Crosses(below - ahead, below + ahead, aperture));
                    var rim = center + ring.transform.right * (aperture + .05f);
                    Assert.IsFalse(ring.Crosses(rim - ahead, rim + ahead, aperture));
                    Assert.IsFalse(ring.Crosses(center - ahead * 2, center - ahead * .5f, aperture));
                }
            }
            finally { if (opened) EditorSceneManager.CloseScene(scene,true); }
        }
    }
}
