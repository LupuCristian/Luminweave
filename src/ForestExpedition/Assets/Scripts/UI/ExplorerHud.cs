using ForestExpedition.Player;
using UnityEngine;

namespace ForestExpedition.UI
{
    /// <summary>A small dependency-free overlay that stays out of the landscape.</summary>
    public sealed class ExplorerHud : MonoBehaviour
    {
        private static readonly Color Paper = new Color(0.94f, 0.94f, 0.88f);
        private static readonly Color Muted = new Color(0.69f, 0.74f, 0.69f);
        private static readonly Color Accent = new Color(0.78f, 0.87f, 0.65f);
        private FirstPersonExplorer explorer;
        private GUIStyle eyebrow;
        private GUIStyle title;
        private GUIStyle body;
        private GUIStyle small;
        private GUIStyle button;
        private GUIStyle centered;
        private float startedAt;
        private bool recordedStart;

        public void Initialize(FirstPersonExplorer player)
        {
            explorer = player;
        }

        private void OnGUI()
        {
            if (explorer == null) return;
            EnsureStyles();
            var previousMatrix = GUI.matrix;
            var previousColor = GUI.color;
            var scale = Mathf.Clamp(Screen.height / 900f, 0.7f, 2f);
            var width = Screen.width / scale;
            var height = Screen.height / scale;
            GUI.matrix = Matrix4x4.Scale(Vector3.one * scale);

            if (explorer.HasStarted && !recordedStart)
            {
                startedAt = Time.unscaledTime;
                recordedStart = true;
            }
            if (explorer.IsPaused) DrawPause(width, height);
            else DrawInGame(width, height);

            GUI.color = previousColor;
            GUI.matrix = previousMatrix;
        }

        private void DrawInGame(float width, float height)
        {
            GUI.Label(new Rect(30, 26, 300, 22), "F O R E S T   E X P E D I T I O N", eyebrow);
            var center = new Vector2(width * 0.5f, height * 0.5f);
            Fill(new Rect(center.x - 1, center.y - 1, 2, 2), new Color(1, 1, 0.93f, 0.8f));
            if (!string.IsNullOrEmpty(explorer.InteractionPrompt))
                GUI.Label(new Rect(center.x - 240, center.y + 25, 480, 30), "E  ·  " + explorer.InteractionPrompt, centered);

            var introAge = Time.unscaledTime - startedAt;
            if (introAge < 18)
            {
                GUI.color = new Color(1, 1, 1, Mathf.Clamp01((18 - introAge) / 3));
                GUI.Label(new Rect(30, height - 49, width - 60, 25),
                    "WASD  walk     SHIFT  run     SPACE  jump     CTRL  crouch     F  light     LMB  tap     RMB  inspect", small);
                GUI.color = Color.white;
            }
            else GUI.Label(new Rect(30, height - 46, 200, 22), "ESC  ·  take a breath", small);
        }

        private void DrawPause(float width, float height)
        {
            Fill(new Rect(0, 0, width, height), new Color(0.015f, 0.025f, 0.02f, 0.45f));
            var left = Mathf.Max(40, width * 0.1f);
            var panelWidth = Mathf.Min(470, width - left * 2);
            var top = Mathf.Max(45, height * 0.5f - 205);
            Fill(new Rect(left, top - 24, 40, 2), Accent);
            GUI.Label(new Rect(left, top, panelWidth, 26), "A   W A L K   B E Y O N D   T H E   P A T H", eyebrow);
            GUI.Label(new Rect(left - 3, top + 34, panelWidth, 138), "FOREST\nEXPEDITION", title);
            GUI.Label(new Rect(left, top + 189, panelWidth, 58),
                explorer.HasStarted ? "The forest can wait.\nContinue when you’re ready." : "Follow the water. Take the long way.\nThere’s no hurry here.", body);

            var buttonRect = new Rect(left, top + 273, Mathf.Min(270, panelWidth), 49);
            Fill(buttonRect, new Color(0.13f, 0.19f, 0.135f, 0.88f));
            if (GUI.Button(buttonRect, explorer.HasStarted ? "CONTINUE WALKING     →" : "ENTER THE FOREST     →", button)) explorer.SetPaused(false);
            GUI.Label(new Rect(left, top + 330, panelWidth, 22), "or press Enter", small);

            var controlsLeft = width > 1060 ? width - 348 : left;
            var controlsTop = width > 1060 ? height - 270 : Mathf.Min(top + 386, height - 124);
            if (width > 1060)
            {
                GUI.Label(new Rect(controlsLeft, controlsTop, 290, 24), "F I E L D   N O T E S", eyebrow);
                GUI.Label(new Rect(controlsLeft, controlsTop + 40, 290, 190),
                    "WASD     Walk      SHIFT     Run\nSPACE     Jump      CTRL     Crouch\n\nLEFT MOUSE     Tap with your stick\nRIGHT MOUSE     Raise and inspect\nE     Interact      F     Flashlight\nESC     Pause", small);
            }
            else GUI.Label(new Rect(controlsLeft, controlsTop, panelWidth, 110),
                "WASD  walk  ·  SHIFT  run  ·  SPACE  jump\nCTRL  crouch  ·  F  flashlight\nLMB  tap  ·  RMB  inspect  ·  E  interact\nESC  pause", small);

            GUI.Label(new Rect(left, height - 46, 330, 22), "HEADPHONES RECOMMENDED", small);
        }

        private void EnsureStyles()
        {
            if (eyebrow != null) return;
            eyebrow = TextStyle(11, Paper);
            title = TextStyle(54, Paper);
            title.fontStyle = FontStyle.Bold;
            title.normal.textColor = Paper;
            body = TextStyle(17, Paper);
            small = TextStyle(12, Muted);
            small.wordWrap = true;
            button = TextStyle(12, Paper);
            button.alignment = TextAnchor.MiddleCenter;
            button.hover.textColor = Accent;
            button.active.textColor = Color.white;
            centered = TextStyle(13, Paper);
            centered.alignment = TextAnchor.MiddleCenter;
        }

        private static GUIStyle TextStyle(int size, Color color)
        {
            var style = new GUIStyle(GUI.skin.label) { fontSize = size, richText = false };
            style.normal.textColor = color;
            return style;
        }

        private static void Fill(Rect rect, Color color)
        {
            var previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }
    }
}
