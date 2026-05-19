// Injects a "Better Orders Settings" button into the pause menu so the player can
// adjust MaxCurrentOrders without editing a config file.
//
// Hook: postfix GameMain.TogglePauseMenu.
//   When the menu opens  → create the button on GUI.Canvas (root layer, above the
//                          pause menu blocker) and make it visible.
//   When the menu closes → hide the button (keep the GUIButton alive to reuse it).
//
// Why GUI.Canvas instead of inside the pause menu layout group?
//   The pause menu's GUILayoutGroup children have relative heights that sum to 1.0.
//   Injecting a new child would require resizing all existing children, which is
//   fragile across game versions. Adding directly to GUI.Canvas with a fixed offset
//   from the bottom-centre of the screen is simpler and version-stable.
//
// Clicking the button opens a GUIMessageBox with a GUINumberInput for MaxCurrentOrders.
// Applying the change:
//   1. Writes the new value to Config and persists it to disk.
//   2. Clears the ScaledMarker on every crew-row order-group so the next call to
//      AddCurrentOrderIcon for each character resizes the group to the new cap.
//      (Crew rows that receive no further orders this round are unaffected until
//      the next round or crew-list rebuild, which is acceptable.)
//
// The button and dialog are suppressed when More Orders is active because in that
// case our order-cap patches are already yielded to More Orders and changing
// Config.Instance.MaxCurrentOrders would have no effect.
using System;
using System.Reflection;
using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework;

namespace RescueAndMassOrder
{
    [HarmonyPatch(typeof(GameMain), "TogglePauseMenu")]
    public static class PauseMenuSettingsPatch
    {
        private static GUIButton _button;

        public static void Cleanup()
        {
            try { _button?.Parent?.RemoveChild(_button); }
            catch { /* ignore if already removed */ }
            _button = null;
        }

        static void Postfix()
        {
            // Settings are irrelevant when More Orders owns the order cap.
            if (Plugin.MoreOrdersActive) return;

            if (GameMain.PauseMenuOpen)
            {
                EnsureButton();
                if (_button != null) _button.Visible = true;
            }
            else
            {
                if (_button != null) _button.Visible = false;
            }
        }

        private static void EnsureButton()
        {
            // Recreate if the previous instance was removed (e.g. game restart).
            if (_button != null)
            {
                try { if (_button.Parent != null) return; }
                catch { }
                _button = null;
            }

            try
            {
                // Anchor.BottomCenter + 8% up keeps the button visible just above the
                // screen edge on any resolution. RelativeOffset Y is negative = upward.
                _button = new GUIButton(
                    new RectTransform(
                        new Vector2(0.14f, 0.04f),
                        parent: GUI.Canvas,
                        anchor: Anchor.BottomCenter)
                    {
                        RelativeOffset = new Vector2(0f, -0.07f)
                    },
                    "Better Orders Settings",
                    style: "GUIButtonSmall")
                {
                    Visible = false
                };
                _button.OnClicked = (_, __) => { ShowConfigDialog(); return true; };
            }
            catch (Exception e)
            {
                LuaCsLogger.LogError($"[Better Orders] Failed to create settings button: {e.Message}");
            }
        }

        private static void ShowConfigDialog()
        {
            var msgBox = new GUIMessageBox(
                "Better Orders – Order Cap",
                "",
                new string[] { "Apply", "Cancel" },
                new Vector2(0.32f, 0.28f));

            // Description
            new GUITextBlock(
                new RectTransform(new Vector2(1f, 0.25f), msgBox.Content.RectTransform),
                "Max simultaneous orders per character.\nSet to 3 to use vanilla behaviour (disables this feature).",
                wrap: true);

            var row = new GUILayoutGroup(
                new RectTransform(new Vector2(1f, 0.3f), msgBox.Content.RectTransform),
                isHorizontal: true)
            {
                Stretch = true,
                RelativeSpacing = 0.05f
            };

            new GUITextBlock(
                new RectTransform(new Vector2(0.72f, 1f), row.RectTransform),
                "Max orders per character:");

            var input = new GUINumberInput(
                new RectTransform(new Vector2(0.28f, 1f), row.RectTransform),
                NumberType.Int)
            {
                MinValueInt = 3,
                MaxValueInt = 12,
                IntValue = Config.Instance.MaxCurrentOrders
            };

            msgBox.Buttons[0].OnClicked = (_, __) =>
            {
                int newVal = input.IntValue;
                if (newVal != Config.Instance.MaxCurrentOrders)
                {
                    Config.Instance.MaxCurrentOrders = newVal;
                    Config.Save();
                    ClearScaledMarkers();
                    LuaCsLogger.LogMessage(
                        $"[Better Orders] MaxCurrentOrders set to {newVal}.",
                        Color.LightGreen, Color.LightGreen);
                }
                msgBox.Close();
                return true;
            };

            msgBox.Buttons[1].OnClicked = (_, __) => { msgBox.Close(); return true; };
        }

        // Clears the ScaledMarker UserData from every crew-row order-group so the
        // next AddCurrentOrderIcon call for each character resizes the group with the
        // new MaxCurrentOrders value.
        private static void ClearScaledMarkers()
        {
            var cm = GameMain.GameSession?.CrewManager;
            if (cm == null) return;
            var crewList = AccessTools.Field(typeof(CrewManager), "crewList")
                ?.GetValue(cm) as GUIListBox;
            if (crewList == null) return;
            foreach (var row in crewList.Content.Children)
                ClearMarkerRecursive(row);
        }

        private static void ClearMarkerRecursive(GUIComponent comp)
        {
            if (comp == null) return;
            if (comp.UserData as string == AddCurrentOrderIconReplace.ScaledMarker)
            {
                comp.UserData = null;
                return; // The marker is on this node; no need to go deeper.
            }
            foreach (var child in comp.Children)
                ClearMarkerRecursive(child);
        }
    }
}
