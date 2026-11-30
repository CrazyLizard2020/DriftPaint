using System;
using System.IO;
using System.Text;
using DriftPaint.Audio;
using DriftPaint.Profile;
using DriftPaint.Save;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace DriftPaint.Tests
{
    public class SaveSystemTests
    {
        string _previousPath, _path;

        [SetUp]
        public void UseTemporarySave()
        {
            _previousPath = SaveSystem.FilePath;
            _path = Path.Combine(Path.GetTempPath(), $"driftpaint_test_{Guid.NewGuid():N}.sav");
            SaveSystem.FilePath = _path;
        }

        [TearDown]
        public void RestoreSave()
        {
            SaveSystem.Delete();
            foreach (string extra in Directory.GetFiles(Path.GetDirectoryName(_path), Path.GetFileName(_path) + ".*"))
                File.Delete(extra);
            SaveSystem.FilePath = _previousPath;
        }

        // Vuelve a leer el archivo desde disco, como al abrir el juego otra vez.
        void Reopen() => SaveSystem.FilePath = _path;

        [Test]
        public void SinArchivoArrancaConLosValoresPorDefecto()
        {
            Assert.IsFalse(File.Exists(_path));
            Assert.AreEqual("", SaveSystem.Data.Nickname);
            Assert.AreEqual(0.7f, SaveSystem.Data.MusicVolume);
            Assert.IsTrue(SaveSystem.Data.Fullscreen);
            Assert.AreEqual(0, SaveSystem.Data.Stats.Matches);
        }

        [Test]
        public void LosDatosSeRecuperanAlReabrir()
        {
            SaveSystem.Data.Nickname = "Drifter";
            SaveSystem.Data.CarId = "Car_RX7";
            SaveSystem.Data.Language = "ja";
            SaveSystem.Data.EffectsVolume = 0.25f;
            SaveSystem.Data.Stats.RecordMatch("m1", true, 61);
            SaveSystem.Save();

            Reopen();
            Assert.AreEqual("Drifter", SaveSystem.Data.Nickname);
            Assert.AreEqual("Car_RX7", SaveSystem.Data.CarId);
            Assert.AreEqual("ja", SaveSystem.Data.Language);
            Assert.AreEqual(0.25f, SaveSystem.Data.EffectsVolume);
            Assert.AreEqual(1, SaveSystem.Data.Stats.Wins);
            Assert.AreEqual(61, SaveSystem.Data.Stats.BestPaintPercent);
        }

        [Test]
        public void ElArchivoNoSeLeeEnTextoPlanoYCadaGuardadoCambiaLosBytes()
        {
            SaveSystem.Data.Nickname = "NicknameSecreto";
            SaveSystem.Save();
            byte[] first = File.ReadAllBytes(_path);
            SaveSystem.Save();
            byte[] second = File.ReadAllBytes(_path);

            string asText = Encoding.UTF8.GetString(first);
            StringAssert.DoesNotContain("NicknameSecreto", asText);
            StringAssert.DoesNotContain("Nickname", asText);
            CollectionAssert.AreNotEqual(first, second, "El IV aleatorio hace que el mismo contenido se vea distinto.");
        }

        [Test]
        public void UnArchivoDanadoOModificadoVuelveALosValoresPorDefecto()
        {
            SaveSystem.Data.Nickname = "Drifter";
            SaveSystem.Save();
            byte[] bytes = File.ReadAllBytes(_path);
            bytes[bytes.Length - 1] ^= 0xFF;
            File.WriteAllBytes(_path, bytes);

            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex(@"\[Save\].*dañado"));
            Reopen();
            Assert.AreEqual("", SaveSystem.Data.Nickname);
            Assert.IsTrue(File.Exists(_path + ".bad"), "Se conserva una copia del archivo dañado.");
        }

        [Test]
        public void ElJsonEditadoAManoSeLeeYSeCorrigenLosValoresImposibles()
        {
            SaveSystem.WriteJson(_path, "{\"Version\":1,\"Nickname\":\"Editado\",\"MusicVolume\":5," +
                                        "\"ScreenWidth\":-20,\"Stats\":{\"Matches\":2,\"Wins\":9,\"BestPaintPercent\":300}}");
            StringAssert.Contains("\"Nickname\":\"Editado\"", SaveSystem.ReadJson(_path));

            Reopen();
            Assert.AreEqual("Editado", SaveSystem.Data.Nickname);
            Assert.AreEqual(1f, SaveSystem.Data.MusicVolume);
            Assert.AreEqual(0.8f, SaveSystem.Data.EffectsVolume, "Un campo que falta toma su valor por defecto.");
            Assert.AreEqual(0, SaveSystem.Data.ScreenWidth);
            Assert.AreEqual(2, SaveSystem.Data.Stats.Wins);
            Assert.AreEqual(100, SaveSystem.Data.Stats.BestPaintPercent);
        }

        [Test]
        public void LasMigracionesCorrenEnOrdenYLeenCamposQueYaNoExisten()
        {
            // Simula un formato 1 con un campo "Piloto" que en la versión 2 pasó a ser Nickname.
            const string json = "{\"Version\":1,\"Piloto\":\"Viejo\"}";
            var data = JsonUtility.FromJson<SaveData>(json);
            var order = "";
            var steps = new SaveMigrations.Step[]
            {
                (d, original) => { d.Nickname = JsonUtility.FromJson<FormatoV1>(original).Piloto; order += "1>2 "; },
                (d, original) => { d.Nickname = d.Nickname.ToUpperInvariant(); order += "2>3"; }
            };

            Assert.IsTrue(SaveMigrations.Migrate(data, json, steps, 3));
            Assert.AreEqual(3, data.Version);
            Assert.AreEqual("VIEJO", data.Nickname);
            Assert.AreEqual("1>2 2>3", order);
            Assert.IsFalse(SaveMigrations.Migrate(data, json, steps, 3), "Un archivo al día no se vuelve a migrar.");
        }

        [Test]
        public void UnArchivoSinVersionSeTrataComoLaPrimera()
        {
            var data = JsonUtility.FromJson<SaveData>("{\"Version\":0}");
            int calls = 0;
            SaveMigrations.Migrate(data, "{}", new SaveMigrations.Step[] { (d, j) => calls++ }, 2);
            Assert.AreEqual(2, data.Version);
            Assert.AreEqual(1, calls);
        }

        [Test]
        public void SeGuardaConLaVersionActualYUnArchivoMasNuevoAvisa()
        {
            SaveSystem.Save();
            StringAssert.Contains($"\"Version\":{SaveMigrations.CurrentVersion}", SaveSystem.ReadJson(_path));

            SaveSystem.WriteJson(_path, $"{{\"Version\":{SaveMigrations.CurrentVersion + 1},\"Nickname\":\"Futuro\"}}");
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex(@"\[Save\].*versión"));
            Reopen();
            Assert.AreEqual("Futuro", SaveSystem.Data.Nickname);
        }

        [Serializable]
        class FormatoV1
        {
            public string Piloto;
        }

        [Test]
        public void LaMismaPartidaNoSeCuentaDosVeces()
        {
            var stats = new PlayerStats();
            Assert.IsTrue(stats.RecordMatch("m1", true, 60));
            Assert.IsFalse(stats.RecordMatch("m1", true, 60));
            Assert.IsTrue(stats.RecordMatch("m2", false, 30));
            Assert.IsTrue(stats.RecordMatch("m3", false, 140));

            Assert.AreEqual(3, stats.Matches);
            Assert.AreEqual(1, stats.Wins);
            Assert.AreEqual(2, stats.Losses);
            Assert.AreEqual(100, stats.BestPaintPercent);
            Assert.AreEqual(63, stats.AveragePaintPercent);
        }

        [Test]
        public void PerfilYVolumenesUsanElGuardado()
        {
            string id = PlayerProfile.LoadNetworkId();
            PlayerProfile.SaveNickname("  Piloto <b>X</b> ");
            VolumeSettings.Set(VolumeChannel.Music, 0.4f);
            VolumeSettings.Save();

            Reopen();
            Assert.AreEqual(id, PlayerProfile.LoadNetworkId());
            Assert.AreEqual("Piloto bX/b", PlayerProfile.LoadNickname());
            Assert.AreEqual(0.4f, VolumeSettings.Get(VolumeChannel.Music), 1e-5f);

            VolumeSettings.RestoreDefaults();
            Reopen();
            Assert.AreEqual(new SaveData().MusicVolume, VolumeSettings.Get(VolumeChannel.Music), 1e-5f);
        }
    }
}
