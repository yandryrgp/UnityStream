// Sistema visual compartido para las herramientas del editor de UnityStream.
using UnityEditor;
using UnityEngine;

namespace UnityStream.Client.Editor
{
    internal static class UnityStreamEditorUI
    {
        private static GUIStyle titleStyle;
        private static GUIStyle subtitleStyle;
        private static GUIStyle cardStyle;
        private static GUIStyle statValueStyle;
        private static GUIStyle sectionStyle;

        private static Color Accent => new Color(0.95f, 0.52f, 0.19f);
        private static Color Surface => EditorGUIUtility.isProSkin
            ? new Color(0.105f, 0.12f, 0.145f)
            : new Color(0.88f, 0.89f, 0.91f);

        private static void EnsureStyles()
        {
            if (titleStyle != null) return;

            titleStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 17,
                fontStyle = FontStyle.Bold,
                normal = { textColor = EditorGUIUtility.isProSkin ? Color.white : new Color(0.12f, 0.14f, 0.17f) }
            };
            subtitleStyle = new GUIStyle(EditorStyles.miniLabel)
            {
                fontSize = 9,
                normal = { textColor = EditorGUIUtility.isProSkin ? new Color(0.68f, 0.72f, 0.78f) : new Color(0.3f, 0.34f, 0.39f) }
            };
            sectionStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold
            };
            cardStyle = new GUIStyle(EditorStyles.helpBox)
            {
                padding = new RectOffset(12, 12, 10, 10),
                margin = new RectOffset(0, 0, 5, 7)
            };
            statValueStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 14,
                wordWrap = true
            };
        }

        public static void Header(string subtitle)
        {
            EnsureStyles();
            Rect rect = GUILayoutUtility.GetRect(0, 66, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(rect, Surface);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, 4, rect.height), Accent);
            Rect mark = new Rect(rect.x + 13, rect.y + 13, 38, 38);
            EditorGUI.DrawRect(mark, new Color(0.25f, 0.16f, 0.10f));
            GUI.Label(mark, "US", new GUIStyle(EditorStyles.boldLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 13,
                normal = { textColor = new Color(1f, 0.68f, 0.39f) }
            });
            GUI.Label(new Rect(rect.x + 60, rect.y + 11, rect.width - 72, 25), "UNITYSTREAM", titleStyle);
            GUI.Label(new Rect(rect.x + 61, rect.y + 37, rect.width - 72, 16), subtitle.ToUpperInvariant(), subtitleStyle);
            GUILayout.Space(7);
        }

        public static void Section(string title, string description = null)
        {
            EnsureStyles();
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField(title.ToUpperInvariant(), sectionStyle);
            if (!string.IsNullOrEmpty(description))
                EditorGUILayout.LabelField(description, EditorStyles.wordWrappedMiniLabel);
            Rect line = GUILayoutUtility.GetRect(1, 1, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(line, EditorGUIUtility.isProSkin ? new Color(0.22f, 0.25f, 0.30f) : new Color(0.72f, 0.74f, 0.77f));
            EditorGUILayout.Space(5);
        }

        public static void BeginCard()
        {
            EnsureStyles();
            EditorGUILayout.BeginVertical(cardStyle);
        }

        public static void EndCard() => EditorGUILayout.EndVertical();

        public static bool Button(string label, bool primary = false, params GUILayoutOption[] options)
        {
            Color previous = GUI.backgroundColor;
            GUI.backgroundColor = primary ? Accent : (EditorGUIUtility.isProSkin ? new Color(0.78f, 0.81f, 0.85f) : Color.white);
            bool clicked = GUILayout.Button(label, options);
            GUI.backgroundColor = previous;
            return clicked;
        }

        public static void Stat(string label, string value)
        {
            EnsureStyles();
            EditorGUILayout.BeginVertical(EditorStyles.helpBox, GUILayout.MinWidth(85), GUILayout.ExpandWidth(true));
            EditorGUILayout.LabelField(label, EditorStyles.miniLabel);
            EditorGUILayout.LabelField(value, statValueStyle);
            EditorGUILayout.EndVertical();
        }
    }
}