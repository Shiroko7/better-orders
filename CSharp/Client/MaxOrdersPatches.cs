// Raises the per-character current-order cap from vanilla's 3 to
// Config.Instance.EffectiveMaxOrders (max 6), and resizes the order-icon
// container in each crew row proportionally.
//
// Why a full prefix replacement instead of a transpiler:
//   Vanilla AddCurrentOrderIcon contains a local function RearrangeIcons that
//   re-reads CharacterInfo.MaxCurrentOrders to size currentOrderIconList after
//   every change. Local functions compile to *separate* compiler-generated
//   methods (e.g. <AddCurrentOrderIcon>g__RearrangeIcons|123_0). A transpiler
//   on AddCurrentOrderIcon does NOT reach into the closure, so vanilla's literal
//   3 still runs there - silently overriding our cap. The compiler-generated
//   name is also unstable across game builds, so we can't reliably target it.
//
//   Full replacement sidesteps the problem: the body (including the local
//   function) is OUR code, written against Config.Instance.EffectiveMaxOrders.
//   Same approach as the More Orders mod (workshop id 3574799606).
//
// Why NonScaledSize instead of RelativeSize for the orderGroup resize:
//   currentOrderList has RectTransform.IsFixedSize = true (set in
//   AddCharacterToCrewList). Changing the parent's RelativeSize doesn't
//   propagate to fixed-size children. Setting absolute pixel size via
//   NonScaledSize is what the vanilla layout system actually honors here.
//
// Why scale Spacing too:
//   currentOrderIconList.Spacing is used as the inter-icon gap. With more icons
//   in roughly proportional total space, each icon's slot has less room for
//   the gap. Scaling Spacing by 3/N (e.g. 0.5x for N=6) keeps the icons
//   visually consistent with vanilla.
//
// HighestManualOrderPriorityPatch is unchanged - it covers paths in CharacterInfo,
// AIObjectiveManager, etc. that read HighestManualOrderPriority directly.
using System;
using System.Collections.Generic;
using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework;

namespace RescueAndMassOrder
{
    [HarmonyPatch(typeof(CharacterInfo), nameof(CharacterInfo.HighestManualOrderPriority), MethodType.Getter)]
    public static class HighestManualOrderPriorityPatch
    {
        private static DateTime _nextCheck = DateTime.MinValue;

        static void Postfix(ref int __result)
        {
            // Debounced file-watch: if the config file changed (written by the Lua
            // settings panel), reload Config.Instance so the new cap is active.
            // No marker-clearing is needed: AddCurrentOrderIconReplace encodes the
            // old cap in its marker string and re-scales from the correct baseline
            // automatically on the next icon update. Runs at most every 3 seconds.
            var now = DateTime.UtcNow;
            if (now >= _nextCheck)
            {
                _nextCheck = now.AddSeconds(3);
                Config.CheckAndReloadIfChanged();
            }
            __result = Config.Instance.EffectiveMaxOrders;
        }
    }

    [HarmonyPatch(typeof(CrewManager), "AddCurrentOrderIcon")]
    public static class AddCurrentOrderIconReplace
    {
        // Marker format: "BetterOrders.{logicalCap}.{vanillaWidth}.{vanillaSpacing}"
        //
        // Stores the logical cap (for change detection), the original vanilla
        // NonScaledSize.X, and the original vanilla Spacing so any cap change can
        // re-apply from the correct baseline without compounding previous scale.
        //
        // We tag the GUIComponent (orderGroup) rather than a per-Character HashSet
        // because vanilla rebuilds the crew list on resolution/HUD-scale changes:
        // old GUIComponents are discarded and fresh ones built without a marker, so
        // the resize self-heals. A HashSet would skip the resize on rebuild and leave
        // the new orderGroup at vanilla size while the parent layout reflects the new
        // scale — exactly the "scaling wrong after resolution change" symptom.
        // internal so AddCharacterToCrewListPatch can reference these helpers.
        internal static string ScaledMarkerFor(int cap, int vanillaWidth, int vanillaSpacing)
            => $"BetterOrders.{cap}.{vanillaWidth}.{vanillaSpacing}";

        internal static bool TryParseMarker(string marker,
            out int logicalCap, out int vanillaWidth, out int vanillaSpacing)
        {
            logicalCap = vanillaWidth = vanillaSpacing = 0;
            if (marker == null || !marker.StartsWith("BetterOrders.", StringComparison.Ordinal))
                return false;
            var parts = marker.Substring("BetterOrders.".Length).Split('.');
            if (parts.Length < 3) return false;
            return int.TryParse(parts[0], out logicalCap)
                && int.TryParse(parts[1], out vanillaWidth)
                && int.TryParse(parts[2], out vanillaSpacing);
        }

        static bool Prefix(CrewManager __instance, Character character, Order order)
        {
            if (character == null) return false;

            var characterComponent = __instance.crewList.Content.GetChildByUserData(character);
            if (characterComponent == null) return false;

            int maxOrders = Config.Instance.EffectiveMaxOrders;

            var currentOrderIconList = __instance.GetCurrentOrderIconList(characterComponent);
            var currentOrderIcons = currentOrderIconList.Content.Children;
            var iconsToRemove = new List<GUIComponent>();
            var newPreviousOrders = new List<Order>();
            bool updatedExistingIcon = false;

            // First-touch resize: widen orderGroup (currentOrderIconList.Parent) by
            // N/3 and shrink Spacing by 3/N. Vanilla initially sized it for 3.
            //
            // Math is done in NonScaled units (NonScaledSize, not Rect.Width). Rect
            // is ScaledSize = NonScaledSize * RectTransform.Scale, where Scale is
            // 1 by default but can be >1 for HiDPI/accessibility users. Reading
            // Rect.Width (scaled) and writing NonScaledSize would over-scale by
            // the Scale factor on render for those users.
            //
            // The primary resize happens in AddCharacterToCrewListPatch (below),
            // which runs synchronously after the crew row is constructed when
            // NonScaledSize.X is still the vanilla-explicit value. This block is
            // a fallback for any path that bypasses that patch.
            //
            // Guard: if NonScaledSize.X == 0 (layout not yet computed, e.g. a call
            // arrives before the first GUI layout pass), skip the resize and leave
            // the marker unset so the next call retries with valid dimensions.
            //
            // After resizing, Recalculate() the crew-row layout so elements to the
            // right of the orderGroup are repositioned rather than overlapping it.
            var orderGroupComp = currentOrderIconList.Parent;
            bool hadMarker = TryParseMarker(orderGroupComp.UserData as string,
                out int oldCap, out int vWidth, out int vSpacing);

            // Skip if this component is already sized for the current cap.
            if (!(hadMarker && oldCap == maxOrders))
            {
                var orderGroupRT = orderGroupComp.RectTransform;
                int currentWidth = orderGroupRT.NonScaledSize.X;
                if (currentWidth > 0)
                {
                    // Recover vanilla baseline from marker; if no marker, current IS vanilla.
                    int vanillaWidth   = hadMarker && vWidth > 0 ? vWidth   : currentWidth;
                    int vanillaSpacing = hadMarker               ? vSpacing : currentOrderIconList.Spacing;

                    int newWidth   = (int)(vanillaWidth   * maxOrders / 3.0f);
                    int newSpacing = (int)(vanillaSpacing * 3.0f / maxOrders);

                    orderGroupRT.NonScaledSize = new Point(newWidth, orderGroupRT.NonScaledSize.Y);
                    currentOrderIconList.Spacing = newSpacing;
                    orderGroupComp.UserData = ScaledMarkerFor(maxOrders, vanillaWidth, vanillaSpacing);
                    (orderGroupComp.Parent as GUILayoutGroup)?.Recalculate();
                    (orderGroupComp.Parent?.Parent as GUILayoutGroup)?.Recalculate();
                }
                // If currentWidth == 0: layout not yet computed; leave marker unset so the
                // next AddCurrentOrderIcon call retries with valid dimensions.
            }

            foreach (var icon in currentOrderIcons)
            {
                var orderInfo = (Order)icon.UserData;
                var matchingOrder = character.GetCurrentOrder(orderInfo);
                if (matchingOrder is null)
                {
                    iconsToRemove.Add(icon);
                    newPreviousOrders.Add(orderInfo);
                }
                else if (orderInfo.MatchesOrder(order))
                {
                    icon.UserData = order.Clone();
                    if (icon is GUIImage image)
                    {
                        image.Sprite = __instance.GetOrderIconSprite(order);
                        image.ToolTip = __instance.CreateOrderTooltip(order);
                    }
                    updatedExistingIcon = true;
                }
            }
            iconsToRemove.ForEach(c => currentOrderIconList.RemoveChild(c));

            // Drop any previous-order icon that matches the new order; we don't
            // want the same order in both lists at once.
            var previousOrderIconGroup = __instance.GetPreviousOrderIconGroup(characterComponent);
            var previousOrderIcons = previousOrderIconGroup.Children;
            foreach (var icon in previousOrderIcons)
            {
                var orderInfo = (Order)icon.UserData;
                if (orderInfo.MatchesOrder(order))
                {
                    previousOrderIconGroup.RemoveChild(icon);
                    break;
                }
            }

            if (updatedExistingIcon)
            {
                RearrangeIcons();
            }

            for (int i = newPreviousOrders.Count - 1; i >= 0; i--)
            {
                __instance.AddPreviousOrderIcon(character, characterComponent, newPreviousOrders[i]);
            }

            if (order == null || order.Identifier == __instance.dismissedOrderPrefab.Identifier || updatedExistingIcon)
            {
                RearrangeIcons();
                return false;
            }

            int orderIconCount = currentOrderIconList.Content.CountChildren + previousOrderIconGroup.CountChildren;
            if (orderIconCount >= maxOrders)
            {
                __instance.RemoveLastOrderIcon(characterComponent);
            }

            float nodeWidth = (1.0f / maxOrders * currentOrderIconList.Parent.RectTransform.NonScaledSize.X)
                - ((maxOrders - 1) * currentOrderIconList.Spacing);
            Point size = new Point((int)nodeWidth, currentOrderIconList.RectTransform.NonScaledSize.Y);
            var nodeIcon = __instance.CreateNodeIcon(size, currentOrderIconList.Content.RectTransform,
                __instance.GetOrderIconSprite(order), order.Color,
                tooltip: __instance.CreateOrderTooltip(order));
            nodeIcon.UserData = order.Clone();
            nodeIcon.OnSecondaryClicked = (image, userData) =>
            {
                if (!CrewManager.CanIssueOrders) { return false; }
                var orderInfo = (Order)userData;
                var dismissal = orderInfo.GetDismissal()
                    .WithManualPriority(character.GetCurrentOrder(orderInfo)?.ManualPriority ?? 0)
                    .WithOrderGiver(Character.Controlled);
                __instance.SetCharacterOrder(character, dismissal);
                return true;
            };

            new GUIFrame(new RectTransform(new Point((int)(1.5f * nodeWidth)),
                parent: nodeIcon.RectTransform, Anchor.Center), "OuterGlowCircular")
            {
                CanBeFocused = false,
                Color = order.Color,
                UserData = "glow",
                Visible = false
            };

            int hierarchyIndex = Math.Clamp(maxOrders - order.ManualPriority, 0,
                Math.Max(currentOrderIconList.Content.CountChildren - 1, 0));
            if (hierarchyIndex != currentOrderIconList.Content.GetChildIndex(nodeIcon))
            {
                nodeIcon.RectTransform.RepositionChildInHierarchy(hierarchyIndex);
            }

            RearrangeIcons();
            return false;

            void RearrangeIcons()
            {
                if (character.CurrentOrders == null) return;

                // Sync priorities on existing icons.
                foreach (var currentOrderInfo in character.CurrentOrders)
                {
                    var component = currentOrderIconList.Content.FindChild(c =>
                        c?.UserData is Order ud && ud.MatchesOrder(currentOrderInfo));
                    if (component == null) continue;
                    var componentOrderInfo = (Order)component.UserData;
                    int newPriority = currentOrderInfo.ManualPriority;
                    if (componentOrderInfo.ManualPriority != newPriority)
                    {
                        component.UserData = componentOrderInfo.WithManualPriority(newPriority);
                    }
                }

                // Sort highest-priority first.
                currentOrderIconList.Content.RectTransform.SortChildren((x, y) =>
                {
                    var xOrder = (Order)x.GUIComponent.UserData;
                    var yOrder = (Order)y.GUIComponent.UserData;
                    return yOrder.ManualPriority.CompareTo(xOrder.ManualPriority);
                });

                // Recompute currentOrderList width using OUR maxOrders, not vanilla's 3.
                // Use parent's NonScaledSize.X (not Rect.Width) so the calc stays
                // consistent with Spacing, which is also in NonScaled units. See
                // the first-touch block above for the HiDPI/Scale rationale.
                if (currentOrderIconList.Parent is GUILayoutGroup parentGroup)
                {
                    int iconCount = currentOrderIconList.Content.CountChildren;
                    float nonScaledWidth = ((float)iconCount / maxOrders) * parentGroup.RectTransform.NonScaledSize.X
                        + (iconCount * currentOrderIconList.Spacing);
                    currentOrderIconList.RectTransform.NonScaledSize = new Point(
                        (int)nonScaledWidth,
                        currentOrderIconList.RectTransform.NonScaledSize.Y);
                    parentGroup.Recalculate();
                    previousOrderIconGroup.Recalculate();
                }
            }
        }
    }

    [HarmonyPatch(typeof(CrewManager), "AddPreviousOrderIcon")]
    public static class AddPreviousOrderIconReplace
    {
        static bool Prefix(CrewManager __instance, Character character,
            GUIComponent characterComponent, Order orderInfo)
        {
            if (orderInfo == null || orderInfo.Identifier == __instance.dismissedOrderPrefab.Identifier)
                return false;

            int maxOrders = Config.Instance.EffectiveMaxOrders;

            var currentOrderIconList = __instance.GetCurrentOrderIconList(characterComponent);
            int maxPreviousOrderIcons = maxOrders - currentOrderIconList.Content.CountChildren;
            if (maxPreviousOrderIcons < 1) return false;

            var previousOrderIconGroup = __instance.GetPreviousOrderIconGroup(characterComponent);
            if (previousOrderIconGroup.CountChildren >= maxPreviousOrderIcons)
            {
                __instance.RemoveLastPreviousOrderIcon(previousOrderIconGroup);
            }

            float nodeWidth = ((1.0f / maxOrders) * previousOrderIconGroup.Parent.RectTransform.NonScaledSize.X)
                - ((maxOrders - 1) * currentOrderIconList.Spacing);
            Point size = new Point((int)nodeWidth, previousOrderIconGroup.RectTransform.NonScaledSize.Y);
            var previousOrderInfo = orderInfo.WithType(Order.OrderType.Previous);
            var prevOrderFrame = new GUIButton(
                new RectTransform(size, parent: previousOrderIconGroup.RectTransform), style: null)
            {
                UserData = previousOrderInfo,
                OnClicked = (button, userData) =>
                {
                    if (!CrewManager.CanIssueOrders) return false;
                    var oi = (Order)userData;
                    int priority = __instance.GetManualOrderPriority(character, oi);
                    __instance.SetCharacterOrder(character,
                        oi.WithManualPriority(priority).WithOrderGiver(Character.Controlled));
                    return true;
                },
                OnSecondaryClicked = (button, userData) =>
                {
                    if (previousOrderIconGroup == null) return false;
                    previousOrderIconGroup.RemoveChild(button);
                    previousOrderIconGroup.Recalculate();
                    return true;
                }
            };
            prevOrderFrame.RectTransform.IsFixedSize = true;

            var prevOrderIconFrame = new GUIFrame(
                new RectTransform(new Vector2(0.8f), prevOrderFrame.RectTransform, anchor: Anchor.BottomLeft),
                style: null);

            __instance.CreateNodeIcon(Vector2.One,
                prevOrderIconFrame.RectTransform,
                __instance.GetOrderIconSprite(previousOrderInfo),
                previousOrderInfo.Color,
                tooltip: __instance.CreateOrderTooltip(previousOrderInfo));

            foreach (GUIComponent c in prevOrderIconFrame.Children)
            {
                c.HoverColor = c.Color;
                c.PressedColor = c.Color;
                c.SelectedColor = c.Color;
            }

            new GUIImage(
                new RectTransform(new Vector2(0.8f), prevOrderFrame.RectTransform, anchor: Anchor.TopRight),
                __instance.previousOrderArrow,
                scaleToFit: true)
            {
                CanBeFocused = false
            };

            prevOrderFrame.SetAsFirstChild();
            return false;
        }
    }

    // Resizes the orderGroup immediately after a crew row is created, while
    // NonScaledSize.X is still the vanilla-explicit value set during construction.
    //
    // Why here instead of AddCurrentOrderIcon:
    //   At round start, AddCurrentOrderIcon can be called (to restore saved orders)
    //   before the first GUI layout pass runs. At that point, NonScaledSize.X may
    //   be 0 for relative-sized elements. Multiplying 0 * (N/3) = 0 sets the
    //   orderGroup to zero width, which causes order icons to overlap the character
    //   portrait/task area for the rest of the round. Re-applying HUD scale fixes
    //   it only because that rebuilds the list mid-session when the layout is live.
    //   Patching AddCharacterToCrewList avoids the race entirely.
    [HarmonyPatch(typeof(CrewManager), "AddCharacterToCrewList")]
    public static class AddCharacterToCrewListPatch
    {
        static void Postfix(CrewManager __instance, Character character)
        {
            int maxOrders = Config.Instance.EffectiveMaxOrders;
            if (maxOrders <= 3) return;

            var characterComponent = __instance.crewList?.Content?.GetChildByUserData(character);
            if (characterComponent == null) return;

            var currentOrderIconList = __instance.GetCurrentOrderIconList(characterComponent);
            if (currentOrderIconList == null) return;

            var orderGroupComp = currentOrderIconList.Parent;
            if (orderGroupComp == null) return;

            bool hadMarker = AddCurrentOrderIconReplace.TryParseMarker(
                orderGroupComp.UserData as string, out int oldCap, out int vWidth, out int vSpacing);
            if (hadMarker && oldCap == maxOrders) return;

            var orderGroupRT = orderGroupComp.RectTransform;
            int baseWidth = orderGroupRT.NonScaledSize.X;
            if (baseWidth <= 0) return; // Unexpected; the AddCurrentOrderIcon fallback handles it.

            int vanillaWidth   = hadMarker && vWidth > 0 ? vWidth   : baseWidth;
            int vanillaSpacing = hadMarker               ? vSpacing : currentOrderIconList.Spacing;

            int newWidth   = (int)(vanillaWidth   * maxOrders / 3.0f);
            int newSpacing = (int)(vanillaSpacing * 3.0f / maxOrders);

            orderGroupRT.NonScaledSize = new Point(newWidth, orderGroupRT.NonScaledSize.Y);
            currentOrderIconList.Spacing = newSpacing;
            orderGroupComp.UserData = AddCurrentOrderIconReplace.ScaledMarkerFor(maxOrders, vanillaWidth, vanillaSpacing);
            (orderGroupComp.Parent as GUILayoutGroup)?.Recalculate();
            (orderGroupComp.Parent?.Parent as GUILayoutGroup)?.Recalculate();
        }
    }
}
