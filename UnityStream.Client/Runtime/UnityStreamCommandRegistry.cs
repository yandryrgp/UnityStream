using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace UnityStream.Client
{
    /// <summary>
    /// Descubre exclusivamente métodos públicos marcados con UnityStreamCommandAttribute.
    /// La invocación se realiza desde HandleSignal, que procesa la cola en el hilo principal.
    /// </summary>
    internal static class UnityStreamCommandRegistry
    {
        [Serializable] private sealed class Catalog { public CommandInfo[] commands; }
        [Serializable] private sealed class CommandInfo
        {
            public string name;
            public string description;
            public string target;
            public ParameterInfoDto[] parameters;
        }
        [Serializable] private sealed class ParameterInfoDto
        {
            public string name;
            public string type;
            public bool required = true;
        }
        [Serializable] private sealed class Arguments { public string[] values; }

        private sealed class Entry
        {
            public MonoBehaviour Target;
            public MethodInfo Method;
            public UnityStreamCommandAttribute Attribute;
            public ParameterInfo[] Parameters;
        }

        private static List<Entry> Discover()
        {
            var entries = new List<Entry>();
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var behaviours = UnityEngine.Object.FindObjectsOfType<MonoBehaviour>(true);
            Debug.Log("[UnityStream][COMMANDS] Explorando " + behaviours.Length + " componentes MonoBehaviour de la escena.");
            foreach (var behaviour in behaviours)
            {
                if (behaviour == null) continue;
                var methods = behaviour.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public);
                foreach (var method in methods)
                {
                    var attribute = method.GetCustomAttribute<UnityStreamCommandAttribute>();
                    if (attribute == null) continue;
                    var name = (attribute.Name ?? string.Empty).Trim();
                    if (string.IsNullOrWhiteSpace(name) || name.Length > 80 ||
                        name.Any(c => !(char.IsLetterOrDigit(c) || c == '_' || c == '-')) ||
                        method.IsGenericMethod || method.ReturnType == typeof(System.Collections.IEnumerator) ||
                        typeof(System.Threading.Tasks.Task).IsAssignableFrom(method.ReturnType) ||
                        !usedNames.Add(name))
                    {
                        Debug.LogWarning("[UnityStream][COMMANDS] Comando ignorado por nombre duplicado o firma no compatible: " + method.Name);
                        continue;
                    }

                    var parameters = method.GetParameters();
                    if (parameters.Any(p => !IsSupported(p.ParameterType)))
                    {
                        Debug.LogWarning("[UnityStream][COMMANDS] Parámetro no compatible en " + method.Name);
                        usedNames.Remove(name);
                        continue;
                    }

                    entries.Add(new Entry { Target = behaviour, Method = method, Attribute = attribute, Parameters = parameters });
                    Debug.Log("[UnityStream][COMMANDS] Registrado: " + name + " -> " + behaviour.gameObject.name + "/" + behaviour.GetType().Name + "." + method.Name);
                }
            }
            Debug.Log("[UnityStream][COMMANDS] Descubrimiento finalizado. Comandos disponibles: " + entries.Count + ".");
            return entries;
        }

        private static bool IsSupported(Type type)
        {
            type = Nullable.GetUnderlyingType(type) ?? type;
            return type == typeof(string) || type == typeof(bool) || type == typeof(int) ||
                   type == typeof(float) || type == typeof(double) || type == typeof(long) ||
                   type.IsEnum;
        }

        public static string BuildCatalogJson()
        {
            var commands = Discover().Select(entry => new CommandInfo
            {
                name = entry.Attribute.Name,
                description = entry.Attribute.Description ?? string.Empty,
                target = entry.Target.gameObject.name + " · " + entry.Target.GetType().Name,
                parameters = entry.Parameters.Select(parameter => new ParameterInfoDto
                {
                    name = parameter.Name,
                    type = (Nullable.GetUnderlyingType(parameter.ParameterType) ?? parameter.ParameterType).Name,
                    required = !parameter.IsOptional
                }).ToArray()
            }).ToArray();
            return JsonUtility.ToJson(new Catalog { commands = commands });
        }

        public static bool TryExecute(string commandName, string argumentsJson, out string result, out string error)
        {
            result = string.Empty;
            error = string.Empty;
            var entry = Discover().FirstOrDefault(item =>
                string.Equals(item.Attribute.Name, commandName, StringComparison.OrdinalIgnoreCase));
            if (entry == null)
            {
                error = "No existe un método registrado con el comando '" + commandName + "'.";
                return false;
            }

            string[] values;
            try
            {
                var parsed = JsonUtility.FromJson<Arguments>(argumentsJson ?? "{\"values\":[]}");
                values = parsed?.values ?? Array.Empty<string>();
            }
            catch (Exception ex)
            {
                error = "Parámetros no válidos: " + ex.Message;
                return false;
            }

            var requiredCount = entry.Parameters.Count(parameter => !parameter.IsOptional);
            if (values.Length < requiredCount || values.Length > entry.Parameters.Length)
            {
                error = "El comando requiere al menos " + requiredCount + " y como máximo " + entry.Parameters.Length + " parámetro(s).";
                return false;
            }

            try
            {
                var converted = new object[entry.Parameters.Length];
                for (var i = 0; i < entry.Parameters.Length; i++)
                {
                    var parameter = entry.Parameters[i];
                    if (i >= values.Length || (parameter.IsOptional && string.IsNullOrWhiteSpace(values[i])))
                    {
                        converted[i] = parameter.DefaultValue;
                        continue;
                    }

                    var type = Nullable.GetUnderlyingType(parameter.ParameterType) ?? parameter.ParameterType;
                    if (type.IsEnum) converted[i] = Enum.Parse(type, values[i], true);
                    else if (type == typeof(string)) converted[i] = values[i] ?? string.Empty;
                    else if (type == typeof(bool)) converted[i] = bool.Parse(values[i]);
                    else converted[i] = Convert.ChangeType(values[i], type, CultureInfo.InvariantCulture);
                }

                var returned = entry.Method.Invoke(entry.Target, converted);
                result = returned == null ? "Ejecutado correctamente." : Convert.ToString(returned, CultureInfo.InvariantCulture);
                return true;
            }
            catch (TargetInvocationException ex)
            {
                error = ex.InnerException?.Message ?? ex.Message;
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }
}
