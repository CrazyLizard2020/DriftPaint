using System.Collections.Generic;

namespace DriftPaint.Save
{
    /// <summary>
    /// Lleva un archivo de una versión vieja a la actual, un paso por versión.
    /// <para>
    /// Para cambiar el formato de <see cref="SaveData"/>:
    /// 1. Subir <see cref="CurrentVersion"/> en uno.
    /// 2. Agregar al final de <see cref="Steps"/> el paso que lleva de la versión anterior a la nueva.
    /// Sumar un campo nuevo no necesita paso: el archivo viejo lo carga con su valor por defecto.
    /// Hace falta un paso para renombrar, mover o cambiar el significado de un dato.
    /// </para>
    /// <para>
    /// Cada paso recibe los datos ya cargados y el JSON original del archivo. Un campo que ya no existe en
    /// SaveData se lee del JSON con una clase chica que lo declare, por ejemplo:
    /// <code>
    /// [Serializable] class V1 { public string Nickname; }
    /// (data, json) => data.PlayerName = JsonUtility.FromJson&lt;V1&gt;(json).Nickname,
    /// </code>
    /// </para>
    /// </summary>
    public static class SaveMigrations
    {
        /// <summary>Lleva los datos de la versión N a la N + 1.</summary>
        public delegate void Step(SaveData data, string originalJson);

        /// <summary>Versión que escribe este build.</summary>
        public const int CurrentVersion = 1;

        /// <summary>Steps[0] lleva de la versión 1 a la 2, Steps[1] de la 2 a la 3, y así.</summary>
        static readonly Step[] Steps =
        {
        };

        /// <summary>Aplica los pasos que falten hasta la versión actual. Devuelve true si cambió algo.</summary>
        public static bool Migrate(SaveData data, string originalJson) =>
            Migrate(data, originalJson, Steps, CurrentVersion);

        /// <summary>Igual que <see cref="Migrate(SaveData, string)"/> con otra lista de pasos (para las pruebas).</summary>
        public static bool Migrate(SaveData data, string originalJson, IReadOnlyList<Step> steps, int targetVersion)
        {
            // Un archivo sin versión o con una inválida se trata como el primer formato.
            if (data.Version < 1) data.Version = 1;
            int start = data.Version;
            while (data.Version < targetVersion && data.Version - 1 < steps.Count)
            {
                steps[data.Version - 1](data, originalJson);
                data.Version++;
            }
            return data.Version != start;
        }
    }
}
