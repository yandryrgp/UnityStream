using UnityEngine;

namespace UnityStream.Client
{
    /// <summary>Registra un objeto de escena para representarlo en el minimapa.</summary>
    [DisallowMultipleComponent]
    public sealed class UnityStreamMiniMapElement : MonoBehaviour
    {
        [SerializeField] private string elementId;
        [SerializeField] private string displayName;
        [SerializeField] private string category = "object";
        [SerializeField] private UnityStreamMiniMapSpriteLibrary.PredefinedIcon predefinedIcon = UnityStreamMiniMapSpriteLibrary.PredefinedIcon.Object;
        [SerializeField] private Sprite minimapSprite;
        [SerializeField] private bool visible = true;
        [SerializeField, HideInInspector] private bool autoDiscovered;

        public string ElementId => string.IsNullOrWhiteSpace(elementId) ? gameObject.GetInstanceID().ToString() : elementId;
        public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? gameObject.name : displayName;
        public string Category => string.IsNullOrWhiteSpace(category) || category == "object" ? predefinedIcon.ToString().ToLowerInvariant() : category;
        public Sprite MinimapSprite => minimapSprite;
        public bool Visible => visible;

        private void OnEnable() => UnityStreamMiniMap.Register(this);
        private void OnDisable() => UnityStreamMiniMap.Unregister(this);

        /// <summary>Actualiza la visibilidad del marcador en el minimapa.</summary>
        public void SetVisible(bool value) => visible = value;

        internal void SetAutoDiscoveredCategory(string value)
        {
            if (!autoDiscovered) { autoDiscovered = true; category = value; }
        }
    }
}
