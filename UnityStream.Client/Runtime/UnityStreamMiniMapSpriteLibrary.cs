using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityStream.Client
{
    /// <summary>Catálogo de sprites personalizados y categorías predefinidas del minimapa.</summary>
    [CreateAssetMenu(fileName = "UnityStreamMiniMapSpriteLibrary", menuName = "UnityStream/MiniMapa/Sprite Library")]
    public sealed class UnityStreamMiniMapSpriteLibrary : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            public string id;
            public Sprite sprite;
        }

        [SerializeField] private List<Entry> customSprites = new List<Entry>();

        public Sprite GetSprite(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            var entry = customSprites.Find(x => x != null && x.id == id);
            return entry != null ? entry.sprite : null;
        }

        public static string GetPredefinedGlyph(string id)
        {
            switch (id)
            {
                case "player": return "▲";
                case "waypoint": return "●";
                case "object": return "◆";
                case "target": return "◎";
                case "poi": return "★";
                case "destination": return "⚑";
                default: return "•";
            }
        }
    }
}
