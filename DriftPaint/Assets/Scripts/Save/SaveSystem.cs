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

        /// <summary>Ruta del archivo. Cambiarla (por ejemplo en las pruebas) descarta los datos cargados.</summary>
        public static string FilePath
        {
            get => _filePath ??= Path.Combine(Application.persistentDataPath, "Save",
                $"driftpaint_{Hash128.Compute(Application.dataPath)}.sav");
            set
            {
                _filePath = value;
                _data = null;
            }
        }

        /// <summary>Escribe los datos actuales en disco. Si falla, avisa en la consola y el juego sigue.</summary>
        public static void Save()
        {
            string path = FilePath;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                // Se escribe aparte y después se reemplaza, así un corte a mitad de camino no rompe el archivo.
                string temp = path + ".tmp";
                File.WriteAllBytes(temp, Encrypt(JsonUtility.ToJson(Data)));
                if (File.Exists(path)) File.Delete(path);
                File.Move(temp, path);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                Debug.LogWarning($"[Save] No se pudo guardar en {path}: {exception.Message}");
            }
        }

        /// <summary>Borra el archivo y vuelve a los valores por defecto.</summary>
        public static void Delete()
        {
            if (File.Exists(FilePath)) File.Delete(FilePath);
            _data = null;
        }

        static SaveData Load()
        {
            string path = FilePath;
            if (!File.Exists(path)) return new SaveData();
            try
            {
                return JsonUtility.FromJson<SaveData>(Decrypt(File.ReadAllBytes(path))) ?? new SaveData();
            }
            catch (Exception exception) when (exception is CryptographicException || exception is ArgumentException ||
                                              exception is IOException)
            {
                Debug.LogWarning($"[Save] El archivo {path} está dañado o fue modificado. Se usan los valores por defecto.");
                return new SaveData();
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
