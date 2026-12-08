using System;
using System.Collections;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace UnityStream.Client
{
    /// <summary>
    /// Registers this Unity application in UnityStream Server and keeps its
    /// presence alive. This component does not capture or stream video yet.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UnityStreamClient : MonoBehaviour
    {
        [Header("Server")]
        [SerializeField] private string serverBaseUrl = "http://localhost:5080";
        [SerializeField, Min(2f)] private float heartbeatIntervalSeconds = 5f;
        [SerializeField, Min(2f)] private float retryIntervalSeconds = 10f;

        [Header("Device")]
        [SerializeField] private string deviceNameOverride = "";

        private const string DeviceIdPreferenceKey = "UnityStream.DeviceId";
        private static string _runtimeDeviceId;
        private string _deviceId;
        private bool _registered;

        public static string GetOrCreateDeviceId()
        {
            if (!string.IsNullOrWhiteSpace(_runtimeDeviceId))
                return _runtimeDeviceId;

            // PlayerPrefs can be shared by Unity projects that use the same
            // company/product settings. Scope the key to this project so two
            // different projects on the same PC register as separate devices.
            var projectPath = string.IsNullOrWhiteSpace(Application.dataPath)
                ? Application.productName
                : Path.GetFullPath(Application.dataPath);
            byte[] scopeBytes;
            using (var sha256 = SHA256.Create())
                scopeBytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(projectPath));
            var projectScope = Convert.ToBase64String(scopeBytes)
                .Replace("+", "-").Replace("/", "_").TrimEnd('=');
            var preferenceKey = DeviceIdPreferenceKey + "." + projectScope;

            var id = PlayerPrefs.GetString(preferenceKey, string.Empty);
            if (string.IsNullOrWhiteSpace(id) || !Guid.TryParse(id, out _))
            {
                id = Guid.NewGuid().ToString();
                PlayerPrefs.SetString(preferenceKey, id);
                PlayerPrefs.Save();
            }

            _runtimeDeviceId = id;
            return _runtimeDeviceId;
        }

        public static string GetDefaultDeviceName()
        {
            var projectFolder = Path.GetFileName(
                Path.GetDirectoryName(Application.dataPath.TrimEnd(
                    Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) ?? string.Empty);

            if (string.IsNullOrWhiteSpace(projectFolder))
                projectFolder = Application.productName;

            return string.IsNullOrWhiteSpace(projectFolder)
                ? SystemInfo.deviceName
                : $"{SystemInfo.deviceName} - {projectFolder}";
        }

        private void Awake()
        {
            _deviceId = GetOrCreateDeviceId();
        }

        private IEnumerator Start()
        {
            serverBaseUrl = serverBaseUrl.Trim().TrimEnd('/');
            if (string.IsNullOrWhiteSpace(serverBaseUrl))
            {
                Debug.LogError("[UnityStream] Server URL is empty.");
                yield break;
            }

            while (true)
            {
                if (!_registered)
                    yield return RegisterDevice();

                if (_registered)
                    yield return SendHeartbeat();

                yield return new WaitForSeconds(_registered
                    ? heartbeatIntervalSeconds
                    : retryIntervalSeconds);
            }
        }

        private IEnumerator RegisterDevice()
        {
            var payload = new RegisterRequest
            {
                deviceId = _deviceId,
                deviceName = string.IsNullOrWhiteSpace(deviceNameOverride)
                    ? GetDefaultDeviceName()
                    : deviceNameOverride.Trim(),
                applicationVersion = Application.version
            };

            var json = JsonUtility.ToJson(payload);
            using (var request = new UnityWebRequest(
                serverBaseUrl + "/api/devices/register", "POST"))
            {
                var body = System.Text.Encoding.UTF8.GetBytes(json);
                request.uploadHandler = new UploadHandlerRaw(body);
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                request.timeout = 8;

                yield return request.SendWebRequest();

                if (request.result == UnityWebRequest.Result.Success)
                {
                    _registered = true;
                    Debug.Log("[UnityStream] Registered successfully: " + payload.deviceName + " | DeviceId: " + _deviceId);
                }
                else
                {
                    _registered = false;
                    Debug.LogWarning("[UnityStream] Registration failed: " + request.error);
                }
            }
        }

        private IEnumerator SendHeartbeat()
        {
            using (var request = new UnityWebRequest(
                serverBaseUrl + "/api/devices/" + _deviceId + "/heartbeat", "POST"))
            {
                request.downloadHandler = new DownloadHandlerBuffer();
                request.timeout = 8;

                yield return request.SendWebRequest();

                if (request.result == UnityWebRequest.Result.Success)
                    yield break;

                if (request.responseCode == 404)
                    _registered = false;

                Debug.LogWarning("[UnityStream] Heartbeat failed: " + request.error);
            }
        }

        [Serializable]
        private sealed class RegisterRequest
        {
            public string deviceId;
            public string deviceName;
            public string applicationVersion;
        }
    }
}
