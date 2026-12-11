using UnityEngine;

namespace UnityStream.Client
{
    /// <summary>
    /// Identifica una cámara dedicada a la captura de UnityStream.
    /// No se debe agregar este componente a la cámara principal del juego.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    [AddComponentMenu("UnityStream/Capture Camera")]
    public sealed class UnityStreamCaptureCamera : MonoBehaviour
    {
        [SerializeField, Tooltip("Nombre que se mostrará en el selector de cámaras del espectador.")]
        private string displayName;

        /// <summary>Nombre mostrado en el selector; utiliza el nombre de la cámara si no se especifica.</summary>
        public string DisplayName =>
            string.IsNullOrWhiteSpace(displayName) ? GetComponent<Camera>().name : displayName;

        // Desactiva la cámara auxiliar para evitar que renderice en la vista del juego mientras está inactiva.
        private void Awake()
        {
            var captureCamera = GetComponent<Camera>();
            if (captureCamera != null)
                captureCamera.enabled = false;
        }

        // Advierte sobre configuraciones que pueden interferir con la cámara principal o el audio del juego.
        private void OnValidate()
        {
            var captureCamera = GetComponent<Camera>();
            if (captureCamera == null)
                return;

            if (captureCamera.CompareTag("MainCamera"))
            {
                Debug.LogWarning(
                    "[UnityStream] A capture-only camera must not use the MainCamera tag. Use a separate gameplay camera.",
                    this);
            }

            if (captureCamera.GetComponent<AudioListener>() != null)
            {
                Debug.LogWarning(
                    "[UnityStream] Remove AudioListener from this capture-only camera. It is not used by UnityStream.",
                    this);
            }
        }
    }
}
