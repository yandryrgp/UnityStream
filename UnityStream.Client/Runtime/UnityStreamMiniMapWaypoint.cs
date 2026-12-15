using UnityEngine;

namespace UnityStream.Client
{
    /// <summary>Define un waypoint visible en el minimapa.</summary>
    [DisallowMultipleComponent]
    public sealed class UnityStreamMiniMapWaypoint : MonoBehaviour
    {
        [SerializeField] private string waypointId;
        [SerializeField] private string displayName = "Waypoint";
        [SerializeField] private Sprite minimapSprite;
        [SerializeField] private bool visible = true;

        public string WaypointId => string.IsNullOrWhiteSpace(waypointId) ? gameObject.GetInstanceID().ToString() : waypointId;
        public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? gameObject.name : displayName;
        public Sprite MinimapSprite => minimapSprite;
        public bool Visible => visible;

        private void OnEnable() => UnityStreamMiniMap.Register(this);
        private void OnDisable() => UnityStreamMiniMap.Unregister(this);

        /// <summary>Actualiza la visibilidad del waypoint en el minimapa.</summary>
        public void SetVisible(bool value) => visible = value;
    }
}
