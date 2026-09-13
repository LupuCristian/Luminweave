using System;
using ForestExpedition.Persistence;
using ForestExpedition.Player;
using ForestExpedition.Survival;
using ForestExpedition.World;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ForestExpedition.UI
{
    /// <summary>Map, pack, records and controls share one explicit input capture boundary.</summary>
    [DefaultExecutionOrder(-100)]
    public sealed class ExpeditionInterface : MonoBehaviour
    {
        public enum Page { Pack, Map, Records, Settings }
        private static readonly Color Paper = new Color(0.90f, 0.92f, 0.85f), Muted = new Color(0.57f, 0.66f, 0.62f);
        private static readonly Color Accent = new Color(0.76f, 0.83f, 0.58f);
        private static readonly SurvivalItem[] Items = (SurvivalItem[])Enum.GetValues(typeof(SurvivalItem));
        private static readonly string[] TracerOptions = { "EVERY SHOT", "OCCASIONAL", "OFF" };
        private FirstPersonExplorer explorer;
        private ForestWorld world;
        private SurvivalController survival;
        private ExpeditionProgress progress;
        private ExplorerHud hud;
        private readonly DiscoveryMapRenderer map = new DiscoveryMapRenderer();
        private GUIStyle title, heading, label, small, button, number;
        private bool previouslyPaused, settingsDirty;
        private float saveSettingsAt, toastUntil;
        private string toast;
        private string lastActionSeen;
        private CampSnapshot[] camps = Array.Empty<CampSnapshot>();
        public bool IsOpen { get; private set; }
        public Page SelectedPage { get; private set; }
        public DiscoveryMapRenderer MapRenderer => map;

        public void Initialize(FirstPersonExplorer player, ForestWorld forest, SurvivalController controller, ExpeditionProgress journal, ExplorerHud overlay)
        { explorer = player; world = forest; survival = controller; progress = journal; hud = overlay; }

        private void Update()
        {
            if (explorer == null) return;
            if (!string.IsNullOrEmpty(survival.LastAction) && survival.LastAction != lastActionSeen)
            { lastActionSeen = survival.LastAction; toast = lastActionSeen; toastUntil = Time.unscaledTime + 7; }
            if (settingsDirty && Time.unscaledTime >= saveSettingsAt) { progress.ApplyPreferences(); settingsDirty = false; }
            if (PressedMap()) { if (IsOpen && SelectedPage == Page.Map) Close(); else Open(Page.Map); }
            else if (PressedPack()) { if (IsOpen && SelectedPage == Page.Pack) Close(); else Open(Page.Pack); }
            else if (IsOpen && PressedEscape()) Close();
            else if (!IsOpen && !explorer.IsPaused && PressedScope()) { survival.ToggleScope(); progress.SaveNow(); }
        }

        public void Open(Page page)
        {
            if (!explorer.Vitals.IsAlive) return;
            if (!IsOpen) { previouslyPaused = explorer.IsPaused; explorer.CaptureInterfaceInput(true); explorer.SetPaused(true); }
            IsOpen = true; SelectedPage = page; hud.OverlayOpen = true;
            camps = survival.CaptureSnapshot().Camps;
            if (page == Page.Map) map.FitToDiscovery(progress.Discovery, explorer.transform.position.x + world.OriginX, explorer.transform.position.z + world.OriginZ);
        }

        public void Close(bool play = false)
        {
            if (!IsOpen) return;
            if (settingsDirty) { progress.ApplyPreferences(); settingsDirty = false; }
            IsOpen = false; hud.OverlayOpen = false; explorer.CaptureInterfaceInput(false);
            explorer.SetPaused(play ? false : previouslyPaused);
            if (explorer.HasStarted) progress.SaveNow();
        }

        private void OnGUI()
        {
            if (explorer == null) return;
            EnsureStyles();
            Matrix4x4 oldMatrix = GUI.matrix; Color oldColor = GUI.color;
            float scale = Mathf.Clamp(Screen.height / 900f, 0.7f, 2f), width = Screen.width / scale, height = Screen.height / scale;
            GUI.matrix = Matrix4x4.Scale(Vector3.one * scale);
            if (IsOpen)
            {
                Fill(new Rect(0, 0, width, height), new Color(0.015f, 0.024f, 0.022f, 0.86f));
                float panelWidth = Mathf.Min(1140, width - 70), panelHeight = Mathf.Min(738, height - 65);
                Rect panel = new Rect((width - panelWidth) * 0.5f, (height - panelHeight) * 0.5f, panelWidth, panelHeight);
                Fill(panel, new Color(0.043f, 0.064f, 0.059f, 0.98f));
                GUI.Label(new Rect(panel.x + 30, panel.y + 23, panel.width - 90, 38), "FIELD JOURNAL", title);
                if (GUI.Button(new Rect(panel.xMax - 102, panel.y + 23, 78, 33), "CLOSE  ×", button)) Close();
                for (int i = 0; i < 4; i++)
                {
                    Rect tab = new Rect(panel.x + 30 + i * 155, panel.y + 77, 143, 34);
                    if ((int)SelectedPage == i) Fill(tab, new Color(0.19f, 0.25f, 0.18f));
                    string caption = i == 0 ? "PACK & CAMP  · I" : i == 1 ? "MAP  · TAB" : i == 2 ? "EXPEDITION RECORD" : "CONTROLS";
                    if (GUI.Button(tab, caption, button)) Open((Page)i);
                }
                Rect content = new Rect(panel.x + 30, panel.y + 135, panel.width - 60, panel.height - 191);
                switch (SelectedPage)
                {
                    case Page.Map: DrawMap(content); break;
                    case Page.Pack: DrawPack(content); break;
                    case Page.Records: DrawRecords(content); break;
                    case Page.Settings: DrawSettings(content); break;
                }
                GUI.Label(new Rect(panel.x + 30, panel.yMax - 35, panel.width - 260, 25), progress.Status, small);
                bool previousEnabled = GUI.enabled;
                GUI.enabled = previousEnabled && progress.CanSave;
                if (GUI.Button(new Rect(panel.xMax - 210, panel.yMax - 41, 180, 30), "SAVE EXPEDITION", button)) progress.SaveNow();
                GUI.enabled = previousEnabled;
            }
            else if (!explorer.IsPaused && explorer.Vitals.IsAlive) DrawConditions(width, height);
            GUI.color = oldColor; GUI.matrix = oldMatrix;
        }

        private void DrawMap(Rect content)
        {
            float side = Mathf.Min(content.height - 42, content.width - 250);
            Rect area = new Rect(content.x, content.y, side, side);
            Event current = Event.current;
            if (area.Contains(current.mousePosition))
            {
                if (current.type == EventType.ScrollWheel) { map.Zoom(current.delta.y > 0 ? 1.25f : 0.8f); current.Use(); }
                else if (current.type == EventType.MouseDrag && current.button == 0) { map.Pan(current.delta, area); current.Use(); }
            }
            map.Draw(area, world.Sampler, progress.Discovery);
            double x = explorer.transform.position.x + world.OriginX, z = explorer.transform.position.z + world.OriginZ;
            Vector2 player = map.ToPanel(x, z, area);
            if (area.Contains(player))
            {
                Matrix4x4 previous = GUI.matrix;
                GUIUtility.RotateAroundPivot(explorer.transform.eulerAngles.y, player);
                GUI.Label(new Rect(player.x - 9, player.y - 13, 22, 27), "▲", heading); GUI.matrix = previous;
            }
            foreach (CampSnapshot camp in camps)
            {
                Vector2 marker = map.ToPanel(camp.GlobalX, camp.GlobalZ, area);
                if (!area.Contains(marker)) continue;
                GUI.color = Accent; GUI.Label(new Rect(marker.x - 7, marker.y - 11, 28, 25), "⌂", heading); GUI.color = Color.white;
            }
            float left = area.xMax + 28;
            GUI.Label(new Rect(left, content.y + 3, 230, 28), "DISCOVERED GROUND", heading);
            GUI.Label(new Rect(left, content.y + 48, 215, 115), "Walk to reveal the landscape.\nYour trail and camps persist.\n\nNORTH  ↑\n▲  Your position    ⌂  Camp", label);
            GUI.Label(new Rect(left, content.y + 185, 225, 70),
                (progress.Discovery.DiscoveredCells * ExplorationMap.CellSize * ExplorationMap.CellSize / 1000000d).ToString("0.00")
                + " km² charted\n" + map.SpanMeters.ToString("0") + " m across this view", heading);
            if (GUI.Button(new Rect(left, content.y + 280, 95, 37), "ZOOM IN", button)) map.Zoom(0.8f);
            if (GUI.Button(new Rect(left + 107, content.y + 280, 95, 37), "ZOOM OUT", button)) map.Zoom(1.25f);
            if (GUI.Button(new Rect(left, content.y + 332, 202, 38), "RETURN TO MY POSITION", button)) map.CenterOn(x, z);
            if (GUI.Button(new Rect(left, content.y + 384, 202, 38), "SHOW ALL DISCOVERED", button)) map.FitToDiscovery(progress.Discovery, x, z);
            GUI.Label(new Rect(content.x, area.yMax + 12, content.width, 28), "SCROLL  zoom     DRAG  move chart     TAB  return to the forest", small);
        }

        private void DrawPack(Rect content)
        {
            float inventoryWidth = Mathf.Min(400, content.width * 0.43f), actionX = content.x + inventoryWidth + 42;
            GUI.Label(new Rect(content.x, content.y, inventoryWidth, 30), "SUPPLIES  " + survival.Inventory.TotalCount + " / " + SurvivalInventory.Capacity, heading);
            for (int i = 0; i < Items.Length; i++)
            {
                Rect row = new Rect(content.x, content.y + 46 + i * 52, inventoryWidth, 46);
                Fill(row, new Color(0.09f, 0.13f, 0.105f));
                GUI.Label(new Rect(row.x + 15, row.y + 13, row.width - 75, 24), ItemName(Items[i]), label);
                GUI.Label(new Rect(row.xMax - 60, row.y + 6, 45, 34), survival.Inventory.Count(Items[i]).ToString("00"), number);
            }
            GUI.Label(new Rect(content.x, content.y + 420, inventoryWidth, 82),
                "Pitch on dry, level ground. Wood fuels the fire. Catch fish or harvest game, cook near the fire, then eat.", small);
            float actionWidth = Mathf.Min(250, (content.xMax - actionX - 18) * 0.5f), x2 = actionX + actionWidth + 14;
            GUI.Label(new Rect(actionX, content.y, 470, 30), "MAKE A PLACE TO STAY", heading);
            ActionButton(actionX, content.y + 47, actionWidth, "PITCH TENT + FIRE RING", survival.PlaceCamp);
            ActionButton(x2, content.y + 47, actionWidth, "PACK UP CAMP", survival.RecoverNearestCamp);
            ActionButton(actionX, content.y + 110, actionWidth, "GATHER FALLEN WOOD", survival.GatherWood);
            ActionButton(x2, content.y + 110, actionWidth, "LIGHT FIRE", survival.LightNearestFire);
            ActionButton(actionX, content.y + 173, actionWidth, "ADD FIREWOOD", survival.RefuelNearestFire);
            ActionButton(x2, content.y + 173, actionWidth, "EXTINGUISH FIRE", survival.ExtinguishNearestFire);
            GUI.Label(new Rect(actionX, content.y + 250, 470, 30), "FOOD & WARMTH", heading);
            ActionButton(actionX, content.y + 295, actionWidth, "FISH AT THE RIVER", survival.FishAtRiver);
            ActionButton(x2, content.y + 295, actionWidth, "HARVEST NEARBY GAME", survival.HarvestNearest);
            ActionButton(actionX, content.y + 358, actionWidth, "COOK ONE PORTION", survival.CookFood);
            ActionButton(x2, content.y + 358, actionWidth, "EAT A MEAL", survival.EatFood);
            ActionButton(actionX, content.y + 426, actionWidth, explorer.Rifle.OpticAttached ? "DETACH SCOPE TO PACK" : "ATTACH SCOPE", survival.ToggleScope);
            GUI.Label(new Rect(actionX, content.y + 490, content.xMax - actionX, 53),
                "A tent cuts rain and wind exposure. A fire warms and dries you. V attaches or removes the same scope.", small);
        }

        private void ActionButton(float x, float y, float width, string caption, Func<SurvivalActionResult> action)
        {
            Rect area = new Rect(x, y, width, 47); Fill(area, new Color(0.14f, 0.20f, 0.15f));
            if (!GUI.Button(area, caption, button)) return;
            Close(true); SurvivalActionResult result = action(); toast = result.Message; toastUntil = Time.unscaledTime + 7;
            progress.SaveNow();
        }

        private void DrawRecords(Rect content)
        {
            SurvivalMetricsSnapshot metrics = survival.Metrics.CaptureSnapshot();
            GUI.Label(new Rect(content.x, content.y, content.width, 33), "EXPEDITION RECORDS", heading);
            GUI.Label(new Rect(content.x, content.y + 51, content.width, 34),
                (metrics.ActiveSeconds / 60).ToString("0.0") + " MINUTES ACTIVE     " + (metrics.DistanceMetres / 1000).ToString("0.00")
                + " KM TRAVELLED     " + metrics.FishCaught + " FISH     " + metrics.MealsEaten + " MEALS", label);
            GUI.Label(new Rect(content.x, content.y + 105, 370, 30), "SUPPLY", small);
            GUI.Label(new Rect(content.x + 380, content.y + 105, 170, 30), "ACQUIRED", small);
            GUI.Label(new Rect(content.x + 560, content.y + 105, 170, 30), "USED", small);
            GUI.Label(new Rect(content.x + 730, content.y + 105, 170, 30), "IN PACK", small);
            for (int i = 0; i < Items.Length; i++)
            {
                float y = content.y + 132 + i * 39;
                GUI.Label(new Rect(content.x, y, 370, 30), ItemName(Items[i]), label);
                GUI.Label(new Rect(content.x + 380, y, 170, 30), survival.Inventory.Acquired(Items[i]).ToString(), label);
                GUI.Label(new Rect(content.x + 560, y, 170, 30), survival.Inventory.Spent(Items[i]).ToString(), label);
                GUI.Label(new Rect(content.x + 730, y, 170, 30), survival.Inventory.Count(Items[i]).ToString(), label);
            }
            GUI.Label(new Rect(content.x, content.y + 410, content.width, 80),
                "Camps pitched: " + metrics.CampsPlaced + "     Fires lit: " + metrics.FiresLit + "     Food cooked: " + metrics.FoodCooked
                + "\nMinutes by fire: " + (metrics.HeatedSeconds / 60).ToString("0.0") + "     Minutes sheltered: " + (metrics.ShelteredSeconds / 60).ToString("0.0")
                + "     Deaths: " + metrics.Deaths, small);
            if (progress.Stress != null)
                GUI.Label(new Rect(content.x, content.y + 500, content.width, 30),
                    "Startles: " + progress.Stress.State.Startles + "     Minutes tense: " + (progress.Stress.State.AlertSeconds / 60).ToString("0.0"), small);
        }

        private void DrawSettings(Rect content)
        {
            ExplorerPreferences settings = progress.Preferences;
            GUI.Label(new Rect(content.x, content.y, content.width, 33), "MAKE THE CONTROLS YOURS", heading);
            bool oldChanged = GUI.changed; GUI.changed = false;
            settings.Sensitivity = Slider(content, 55, "MOUSE SENSITIVITY", settings.Sensitivity, 0.02f, 0.5f, settings.Sensitivity.ToString("0.000"));
            settings.AimSensitivity = Slider(content, 110, "AIM SENSITIVITY", settings.AimSensitivity, 0.15f, 1, (settings.AimSensitivity * 100).ToString("0") + "%");
            settings.FieldOfView = Slider(content, 165, "FIELD OF VIEW", settings.FieldOfView, 50, 95, settings.FieldOfView.ToString("0") + "°");
            settings.FlashlightPower = Slider(content, 220, "FLASHLIGHT POWER", settings.FlashlightPower, 1, 4, settings.FlashlightPower.ToString("0.0") + "×");
            settings.Volume = Slider(content, 275, "SOUND VOLUME", settings.Volume, 0, 1, (settings.Volume * 100).ToString("0") + "%");
            settings.BodySoundVolume = Slider(content, 330, "HEARTBEAT FEEDBACK", settings.BodySoundVolume, 0, 1, (settings.BodySoundVolume * 100).ToString("0") + "%");
            GUI.Label(new Rect(content.x, content.y + 397, 285, 30), "VISIBLE BULLET TRAILS", label);
            int option = settings.TracerInterval == 1 ? 0 : settings.TracerInterval == 4 ? 1 : 2;
            int selected = GUI.SelectionGrid(new Rect(content.x + 320, content.y + 390, 420, 36), option, TracerOptions, 3, button);
            settings.TracerInterval = selected == 0 ? 1 : selected == 1 ? 4 : 0;
            if (GUI.changed) { progress.ApplyPreferences(false); settingsDirty = true; saveSettingsAt = Time.unscaledTime + 0.6f; }
            GUI.changed |= oldChanged;
            GUI.Label(new Rect(content.x, content.y + 461, content.width, 60), "V  attach / detach scope     TAB  map     I  pack     ESC  pause     HOLD B  steady breathing while still\nReserve ammunition is unlimited. Each magazine still holds 30 rounds and needs reloading.", small);
        }

        private float Slider(Rect area, float offset, string caption, float value, float minimum, float maximum, string display)
        {
            GUI.Label(new Rect(area.x, area.y + offset, 285, 27), caption, label);
            float result = GUI.HorizontalSlider(new Rect(area.x + 320, area.y + offset + 7, Mathf.Min(400, area.width - 440), 22), value, minimum, maximum);
            GUI.Label(new Rect(area.x + Mathf.Min(750, area.width - 90), area.y + offset, 90, 27), display, label); return result;
        }

        private void DrawConditions(float width, float height)
        {
            float x = width - 290;
            Fill(new Rect(x - 14, 18, 289, survival.State.IsCold ? 236 : 183), new Color(0.014f, 0.025f, 0.023f, 0.68f));
            GUI.Label(new Rect(x, 27, 270, 28), "AIR  " + survival.AirTemperatureC.ToString("0.0") + "°C", heading);
            GUI.Label(new Rect(x, 62, 270, 24), "BODY  " + survival.State.BodyTemperatureC.ToString("0.0") + "°C    WET  " + (survival.State.Wetness * 100).ToString("0") + "%", label);
            GUI.Label(new Rect(x, 91, 270, 25), "FOOD  " + (survival.State.Food * 100).ToString("0") + "%    " + (survival.IsSheltered ? "SHELTERED" : "EXPOSED"), label);
            if (survival.State.IsCold)
            {
                GUI.color = new Color(0.58f, 0.79f, 0.96f);
                GUI.Label(new Rect(x, 201, 270, 49), "YOU ARE GETTING COLD\nFind shelter and a fire.", label); GUI.color = Color.white;
            }
            if (progress.Stress != null)
            {
                GUI.Label(new Rect(x, 122, 270, 24), progress.Stress.Condition + "   " + (progress.Stress.State.Arousal * 100).ToString("0") + "%", label);
                GUI.Label(new Rect(x, 152, 270, 42), progress.Stress.Sensation, small);
            }
            if (!string.IsNullOrEmpty(survival.WorkLabel))
            {
                GUI.Label(new Rect(width * 0.5f - 240, height - 202, 480, 30), survival.WorkLabel, label);
                Fill(new Rect(width * 0.5f - 240, height - 163, 480, 3), new Color(0.13f, 0.19f, 0.17f));
                Fill(new Rect(width * 0.5f - 240, height - 163, 480 * survival.WorkProgress, 3), Accent);
            }
            if (!explorer.IsAimingRifle && Time.unscaledTime < toastUntil) GUI.Label(new Rect(width * 0.5f - 350, height - 251, 700, 38), toast, label);
        }

        private static string ItemName(SurvivalItem item)
        {
            switch (item) { case SurvivalItem.TentKit: return "Canvas tent kit"; case SurvivalItem.FireKit: return "Fire-making kit";
                case SurvivalItem.Wood: return "Firewood"; case SurvivalItem.RawMeat: return "Raw food";
                case SurvivalItem.CookedMeat: return "Cooked food"; case SurvivalItem.RifleScope: return "Rifle scope"; default: return "Trail ration"; }
        }

        private void EnsureStyles()
        {
            if (label != null) return;
            label = Style(15, Paper); small = Style(12, Muted); heading = Style(17, Accent); title = Style(29, Paper);
            number = Style(25, Paper); button = Style(12, Paper); button.alignment = TextAnchor.MiddleCenter;
            button.hover.textColor = Accent; button.active.textColor = Color.white;
        }
        private static GUIStyle Style(int size, Color color)
        { var result = new GUIStyle(GUI.skin.label) { fontSize = size, wordWrap = true }; result.normal.textColor = color; return result; }
        private static void Fill(Rect area, Color color) { Color old = GUI.color; GUI.color = color; GUI.DrawTexture(area, Texture2D.whiteTexture); GUI.color = old; }
        private void OnDestroy() { map.Dispose(); if (explorer != null) explorer.CaptureInterfaceInput(false); }
#if ENABLE_INPUT_SYSTEM
        private static bool PressedMap() => Keyboard.current?.tabKey.wasPressedThisFrame == true;
        private static bool PressedPack() => Keyboard.current?.iKey.wasPressedThisFrame == true;
        private static bool PressedEscape() => Keyboard.current?.escapeKey.wasPressedThisFrame == true;
        private static bool PressedScope() => Keyboard.current?.vKey.wasPressedThisFrame == true;
#else
        private static bool PressedMap() => Input.GetKeyDown(KeyCode.Tab);
        private static bool PressedPack() => Input.GetKeyDown(KeyCode.I);
        private static bool PressedEscape() => Input.GetKeyDown(KeyCode.Escape);
        private static bool PressedScope() => Input.GetKeyDown(KeyCode.V);
#endif
    }
}
