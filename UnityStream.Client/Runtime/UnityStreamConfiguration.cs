using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace UnityStream.Client
{
    /// <summary>
    /// Lee y guarda los parámetros locales de conexión de UnityStream.
    /// El archivo config.ini se almacena en Resources/Config dentro de la ruta de datos de Unity.
    /// </summary>
    internal static class UnityStreamConfiguration
    {
        private const string SectionName = "[UnityStream]";

        private static string ConfigDirectory =>
            Path.Combine(Application.dataPath, "Resources/Config");

        private static string ConfigPath =>
            Path.Combine(ConfigDirectory, "config.ini");

        /// <summary>Contiene los valores de conexión cargados para el cliente.</summary>
        internal sealed class Settings
        {
            public string ServerUrl;
            public string ClientName;
        }

        /// <summary>
        /// Carga la configuración desde config.ini. Si el archivo no existe, crea uno con los valores predeterminados.
        /// </summary>
        /// <param name="defaultServerUrl">URL del servidor utilizada cuando no hay un valor guardado.</param>
        /// <param name="defaultClientName">Nombre del cliente utilizado cuando no hay un valor guardado.</param>
        /// <returns>Configuración resultante, con la URL normalizada.</returns>
        public static Settings Load(string defaultServerUrl, string defaultClientName)
        {
            EnsureConfigFile(defaultServerUrl, defaultClientName);

            var settings = new Settings
            {
                ServerUrl = NormalizeUrl(defaultServerUrl),
                ClientName = defaultClientName ?? string.Empty
            };

            try
            {
                foreach (var rawLine in File.ReadAllLines(ConfigPath, Encoding.UTF8))
                {
                    var line = rawLine.Trim();
                    if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#") ||
                        line.StartsWith("["))
                        continue;

                    var separator = line.IndexOf('=');
                    if (separator <= 0)
                        continue;

                    var key = line.Substring(0, separator).Trim();
                    var value = line.Substring(separator + 1).Trim();

                    if (key.Equals("serverUrl", StringComparison.OrdinalIgnoreCase) &&
                        !string.IsNullOrWhiteSpace(value))
                    {
                        settings.ServerUrl = NormalizeUrl(value);
                    }
                    else if (key.Equals("clientName", StringComparison.OrdinalIgnoreCase))
                    {
                        settings.ClientName = value;
                    }
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[UnityStream] No se pudo leer config.ini: " + exception.Message);
            }

            return settings;
        }

        /// <summary>Guarda la URL del servidor y el nombre visible del cliente en config.ini.</summary>
        /// <param name="serverUrl">URL base del servidor.</param>
        /// <param name="clientName">Nombre visible del cliente.</param>
        public static void Save(string serverUrl, string clientName)
        {
            try
            {
                Directory.CreateDirectory(ConfigDirectory);

                var safeUrl = NormalizeUrl(serverUrl);
                var safeName = (clientName ?? string.Empty)
                    .Replace("\r", " ")
                    .Replace("\n", " ")
                    .Trim();

                var contents = SectionName + Environment.NewLine +
                    "serverUrl=" + safeUrl + Environment.NewLine +
                    "clientName=" + safeName + Environment.NewLine;

                File.WriteAllText(ConfigPath, contents, new UTF8Encoding(false));
                Debug.Log("[UnityStream] Configuración guardada: " + ConfigPath);
            }
            catch (Exception exception)
            {
                Debug.LogError("[UnityStream] No se pudo guardar config.ini: " + exception.Message);
            }
        }

        // Crea el archivo inicial solo cuando todavía no existe.
        private static void EnsureConfigFile(string defaultServerUrl, string defaultClientName)
        {
            if (File.Exists(ConfigPath))
                return;

            try
            {
                Directory.CreateDirectory(ConfigDirectory);

                var safeUrl = NormalizeUrl(defaultServerUrl);
                var safeName = (defaultClientName ?? string.Empty)
                    .Replace("\\r", " ")
                    .Replace("\\n", " ")
                    .Trim();

                var contents = SectionName + Environment.NewLine +
                    "; URL base del servidor UnityStream.Server" + Environment.NewLine +
                    "serverUrl=" + safeUrl + Environment.NewLine +
                    "; Nombre visible del cliente" + Environment.NewLine +
                    "clientName=" + safeName + Environment.NewLine;

                File.WriteAllText(ConfigPath, contents, new UTF8Encoding(false));
            }
            catch (Exception exception)
            {
                Debug.LogError("[UnityStream] No se pudo crear config.ini: " + exception.Message);
            }
        }

        /// <summary>Elimina espacios exteriores y la barra final de una URL.</summary>
        private static string NormalizeUrl(string value)
        {
            return (value ?? string.Empty).Trim().TrimEnd('/');
        }
    }
}
