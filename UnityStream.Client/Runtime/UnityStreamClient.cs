using System;
using System.Collections;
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
        private string _deviceId;
        private bool _registered;

        public static string GetOrCreateDeviceId()
        {
            var id = PlayerPrefs.GetString(DeviceIdPreferenceKey, string.Empty);
            if (!string.IsNullOrWhiteSpace(id))
                return id;

            id = Guid.NewGuid().ToString();
            PlayerPrefs.SetString(DeviceIdPreferenceKey, id);
            PlayerPrefs.Save();
            return id;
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
                    ? SystemInfo.deviceName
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
                    Debug.Log("[UnityStream] Registered successfully: " + payload.deviceName);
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
