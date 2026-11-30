using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace DriftPaint.Save
{
    /// <summary>
    /// Guardado local en un solo archivo JSON encriptado con AES-256 en persistentDataPath.
    /// <para>
    /// Leer: <c>SaveSystem.Data.Nickname</c>. Escribir: cambiar el campo y llamar a <c>SaveSystem.Save()</c>.
    /// Los datos se cargan solos la primera vez que se piden.
    /// </para>
    /// <para>
    /// Cada copia del juego (build, editor o clon para probar en red) tiene su propio archivo, así dos
    /// clientes en la misma máquina no comparten identidad ni se pisan al guardar.
    /// </para>
    /// La clave está en el código: protege contra leer o editar el archivo a mano, no contra alguien que
    /// desarme el juego.
    /// </summary>
    public static class SaveSystem
    {
        const string Passphrase = "DriftPaint.Save.v1";
        const int IvSize = 16;

        static SaveData _data;
        static string _filePath;

        /// <summary>Datos guardados. Si no hay archivo o no se puede leer, arranca con los valores por defecto.</summary>
        public static SaveData Data => _data ??= Load();

        /// <summary>Carpeta donde se guardan los archivos de todas las copias del juego.</summary>
        public static string Folder => Path.Combine(Application.persistentDataPath, "Save");

        public const string Extension = ".sav";

        /// <summary>Ruta del archivo de esta copia. Cambiarla (por ejemplo en las pruebas) descarta los datos cargados.</summary>
        public static string FilePath
        {
            get => _filePath ??= Path.Combine(Folder, $"driftpaint_{Hash128.Compute(Application.dataPath)}{Extension}");
            set
            {
                _filePath = value;
                _data = null;
            }
        }

        /// <summary>Escribe los datos actuales en disco. Si falla, avisa en la consola y el juego sigue.</summary>
        public static void Save()
        {
            Data.Version = SaveMigrations.CurrentVersion;
            try
            {
                WriteJson(FilePath, JsonUtility.ToJson(Data));
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                Debug.LogWarning($"[Save] No se pudo guardar en {FilePath}: {exception.Message}");
            }
        }

        /// <summary>Descarta los datos en memoria para leerlos otra vez del archivo (por ejemplo, después de editarlo a mano).</summary>
        public static void Reload() => _data = null;

        /// <summary>Borra el archivo y vuelve a los valores por defecto.</summary>
        public static void Delete()
        {
            if (File.Exists(FilePath)) File.Delete(FilePath);
            _data = null;
        }

        /// <summary>Desencripta un archivo de guardado y devuelve su JSON. Lanza CryptographicException si está dañado.</summary>
        public static string ReadJson(string path) => Decrypt(File.ReadAllBytes(path));

        /// <summary>Encripta el JSON y lo escribe. Pasa por un archivo temporal, así un corte a mitad de camino no rompe el anterior.</summary>
        public static void WriteJson(string path, string json)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".tmp";
            File.WriteAllBytes(temp, Encrypt(json));
            if (File.Exists(path)) File.Delete(path);
            File.Move(temp, path);
        }

        static SaveData Load()
        {
            string path = FilePath;
            if (!File.Exists(path)) return new SaveData { Version = SaveMigrations.CurrentVersion };

            string json;
            SaveData data;
            try
            {
                json = ReadJson(path);
                data = JsonUtility.FromJson<SaveData>(json) ?? throw new ArgumentException("Archivo vacío.");
            }
            catch (Exception exception) when (exception is CryptographicException || exception is ArgumentException ||
                                              exception is IOException)
            {
                // Se conserva una copia para poder revisarla. El próximo guardado escribe un archivo nuevo.
                Backup(path, ".bad");
                Debug.LogWarning($"[Save] El archivo {path} está dañado o fue modificado ({exception.Message}). " +
                                 "Se guardó una copia .bad y se usan los valores por defecto.");
                return new SaveData { Version = SaveMigrations.CurrentVersion };
            }

            if (data.Version > SaveMigrations.CurrentVersion)
                Debug.LogWarning($"[Save] El archivo es de la versión {data.Version} y este build usa la " +
                                 $"{SaveMigrations.CurrentVersion}. Se ignoran los datos que no conoce.");

            int fileVersion = data.Version;
            bool migrated = SaveMigrations.Migrate(data, json);
            data.Normalize();
            if (migrated)
            {
                Backup(path, $".v{fileVersion}.bak");
                _data = data;
                Save();
                Debug.Log($"[Save] Archivo migrado de la versión {fileVersion} a la {data.Version}.");
            }
            return data;
        }

        static void Backup(string path, string suffix)
        {
            try
            {
                File.Copy(path, path + suffix, true);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                Debug.LogWarning($"[Save] No se pudo copiar {path}: {exception.Message}");
            }
        }

        // AES en modo CBC con un IV aleatorio por guardado, escrito al principio del archivo.
        static byte[] Encrypt(string json)
        {
            using Aes aes = CreateAes();
            aes.GenerateIV();
            byte[] plain = Encoding.UTF8.GetBytes(json);
            byte[] cipher;
            using (ICryptoTransform encryptor = aes.CreateEncryptor())
                cipher = encryptor.TransformFinalBlock(plain, 0, plain.Length);

            var file = new byte[IvSize + cipher.Length];
            Buffer.BlockCopy(aes.IV, 0, file, 0, IvSize);
            Buffer.BlockCopy(cipher, 0, file, IvSize, cipher.Length);
            return file;
        }

        static string Decrypt(byte[] file)
        {
            if (file.Length <= IvSize) throw new CryptographicException("Archivo incompleto.");
            using Aes aes = CreateAes();
            var iv = new byte[IvSize];
            Buffer.BlockCopy(file, 0, iv, 0, IvSize);
            aes.IV = iv;
            using ICryptoTransform decryptor = aes.CreateDecryptor();
            byte[] plain = decryptor.TransformFinalBlock(file, IvSize, file.Length - IvSize);
            return Encoding.UTF8.GetString(plain);
        }

        static Aes CreateAes()
        {
            Aes aes = Aes.Create();
            using (SHA256 sha = SHA256.Create())
                aes.Key = sha.ComputeHash(Encoding.UTF8.GetBytes(Passphrase));
            return aes;
        }

        // Con la recarga de dominio apagada, los valores estáticos sobreviven entre ejecuciones del editor.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            _data = null;
            _filePath = null;
        }
    }
}
