using System;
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
        private GUIStyle ammunition;
        private float startedAt;
        private bool recordedStart;
        public bool OverlayOpen { get; set; }
        public Action OpenSettings { get; set; }

        public void Initialize(FirstPersonExplorer player)
        {
            explorer = player;
        }

        private void OnGUI()
        {
            if (explorer == null || OverlayOpen) return;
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
            if (!explorer.Vitals.IsAlive) DrawDeath(width, height);
            else if (explorer.IsPaused) DrawPause(width, height);
            else DrawInGame(width, height);

            GUI.color = previousColor;
            GUI.matrix = previousMatrix;
        }

        private void DrawInGame(float width, float height)
        {
            GUI.Label(new Rect(30, 26, 300, 22), "F O R E S T   E X P E D I T I O N", eyebrow);
            var center = new Vector2(width * 0.5f, height * 0.5f);
            var aiming = explorer.RifleSelected ? explorer.Rifle.AimBlend : 0;
            var reticleAlpha = (1 - aiming) * (explorer.IsSprinting ? 0.2f : 0.8f);
            Fill(new Rect(center.x - 1, center.y - 1, 2, 2), new Color(1, 1, 0.93f, reticleAlpha));
            if (!explorer.IsAimingRifle && !string.IsNullOrEmpty(explorer.InteractionPrompt))
                GUI.Label(new Rect(center.x - 280, center.y + 25, 560, 30), explorer.InteractionPrompt, centered);

            var observed = explorer.ObservedEntity;
            if (observed != null && observed.IsAlive && observed.Health < observed.MaxHealth)
            {
                GUI.Label(new Rect(center.x - 180, center.y - 61, 360, 25), observed.DisplayName, centered);
                Fill(new Rect(center.x - 55, center.y - 32, 110, 3), new Color(0, 0, 0, 0.55f));
                Fill(new Rect(center.x - 55, center.y - 32, 110 * observed.Health / observed.MaxHealth, 3), Accent);
            }
            DrawVitals(width, height);

            var introAge = Time.unscaledTime - startedAt;
            if (introAge < 18)
            {
                GUI.color = new Color(1, 1, 1, Mathf.Clamp01((18 - introAge) / 3));
                GUI.Label(new Rect(30, height - 49, width - 60, 25),
                    explorer.IsSwimming ? "SPACE  surface     CTRL  dive     WASD + MOUSE  swim     Keep an eye on your breath."
                    : "WASD  walk     SHIFT  run     SPACE  jump     CTRL  crouch     E  grab     1 / 2  stick / rifle     F  light", small);
                GUI.color = Color.white;
            }
            else GUI.Label(new Rect(30, height - 46, 550, 22), "TAB  map     I  pack & camp     V  optic     ESC  pause / controls", small);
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
                explorer.HasStarted ? "The forest is still listening.\nContinue when you’re ready." : "Dusk is settling. Rain is coming.\nFollow the river. Watch what moves.", body);

            var buttonRect = new Rect(left, top + 273, Mathf.Min(270, panelWidth), 49);
            Fill(buttonRect, new Color(0.13f, 0.19f, 0.135f, 0.88f));
            if (GUI.Button(buttonRect, explorer.HasStarted ? "CONTINUE WALKING     →" : "ENTER THE FOREST     →", button)) explorer.SetPaused(false);
            if (GUI.Button(new Rect(left + 285, top + 273, 145, 49), "CONTROLS", button)) OpenSettings?.Invoke();
            GUI.Label(new Rect(left, top + 330, panelWidth, 22), "or press Enter", small);

            var controlsLeft = width > 1060 ? width - 348 : left;
            var controlsTop = width > 1060 ? height - 270 : Mathf.Min(top + 386, height - 124);
            if (width > 1060)
            {
                GUI.Label(new Rect(controlsLeft, controlsTop, 290, 24), "F I E L D   N O T E S", eyebrow);
                GUI.Label(new Rect(controlsLeft, controlsTop + 40, 290, 190),
                    "WASD  Walk     SHIFT  Run     SPACE  Jump\nCTRL  Crouch / dive     SPACE  Swim up\n1  Stick     2  Rifle     R  Reload\nLEFT MOUSE  Strike / fire / throw\nRIGHT MOUSE  Aim     V  Optic\nE  Interact     F  Flashlight\nTAB  Map     I  Pack & camp\nESC  Pause / controls", small);
            }
            else GUI.Label(new Rect(controlsLeft, controlsTop, panelWidth, 110),
                "WASD  walk  ·  SHIFT  run  ·  SPACE  jump / ascend\nCTRL  crouch / dive  ·  F  light  ·  E  grab / drop\n1 / 2  stick / rifle  ·  LMB  use  ·  RMB  aim\nR  reload  ·  ESC  pause", small);

            GUI.Label(new Rect(left, height - 46, 330, 22), "HEADPHONES RECOMMENDED", small);
        }

        private void DrawVitals(float width, float height)
        {
            var y = height - 95;
            DrawBar(30, y, "HEALTH", explorer.Vitals.Health, new Color(0.75f, 0.78f, 0.65f));
            if (explorer.Vitals.Stamina < 0.99f)
                DrawBar(220, y, explorer.Vitals.IsExhausted ? "CATCH YOUR BREATH" : "STAMINA", explorer.Vitals.Stamina, new Color(0.79f, 0.69f, 0.39f));
            if (explorer.IsUnderwater || explorer.Vitals.Breath < 0.98f)
                DrawBar(width * 0.5f - 80, height - 130, "BREATH", explorer.Vitals.Breath,
                    explorer.Vitals.Breath < 0.25f ? new Color(0.89f, 0.4f, 0.27f) : new Color(0.48f, 0.78f, 0.8f));
            if (explorer.RifleSelected && explorer.Carrying == null)
            {
                var weapon = explorer.Rifle;
                var x = width - 186;
                GUI.Label(new Rect(x, height - 119, 74, 38), weapon.Ammunition.ToString("00"), ammunition);
                GUI.Label(new Rect(x + 81, height - 102, 76, 23), "/ " + (weapon.InfiniteReserve ? "∞" : weapon.Reserve.ToString()), small);
                Fill(new Rect(x, height - 79, 156, 2), new Color(0, 0, 0, 0.45f));
                var fill = weapon.IsReloading ? weapon.ReloadProgress : weapon.Ammunition / (float)RifleWeapon.MagazineCapacity;
                Fill(new Rect(x, height - 79, 156 * fill, 2), weapon.Ammunition <= 5 && !weapon.IsReloading
                    ? new Color(0.86f, 0.48f, 0.3f) : Muted);
                var status = weapon.IsReloading ? "RELOADING" : "FIELD RIFLE";
                if (explorer.IsUnderwater) status = "SURFACE TO FIRE";
                else if (weapon.Ammunition == 0 && !weapon.IsReloading) status = "R  RELOAD";
                GUI.Label(new Rect(x, height - 68, 160, 23), status, small);
            }
        }

        private void DrawBar(float x, float y, string label, float value, Color color)
        {
            GUI.Label(new Rect(x, y - 20, 175, 19), label, small);
            Fill(new Rect(x, y, 158, 4), new Color(0, 0, 0, 0.5f));
            Fill(new Rect(x, y, 158 * Mathf.Clamp01(value), 4), color);
        }

        private void DrawDeath(float width, float height)
        {
            Fill(new Rect(0, 0, width, height), new Color(0.025f, 0.015f, 0.015f, 0.72f));
            GUI.Label(new Rect(width * 0.5f - 250, height * 0.5f - 45, 500, 40), "THE FOREST GOES QUIET", centered);
            GUI.Label(new Rect(width * 0.5f - 250, height * 0.5f + 15, 500, 40), "ENTER  ·  return to your last safe ground", centered);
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
            ammunition = TextStyle(30, Paper);
            ammunition.alignment = TextAnchor.MiddleRight;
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
