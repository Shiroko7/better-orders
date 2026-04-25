// Lets the user open the manual-assignment ring (right-click on an order) for
// orders that need a target but where vanilla refuses because there are 2+
// possible targets. operateweapons with multiple turrets is the canonical case:
// vanilla can't pick a global target, so it returns false and the right-click
// menu never opens. With our ResolvePerCharacterTargets, we don't need a global
// target - each character gets its own. So we override the gating predicates to
// allow opening the ring whenever at least one matching item exists.
//
// Patches the two private predicates CrewManager uses for this gating:
//   - CanOpenManualAssignment            (regular order ring)
//   - CanOpenManualAssignmentMinimapOrder (minimap order picker)
//
// Postfix only: leave vanilla's true results alone; only flip false to true
// when the rejection was specifically the "target needed but none picked, 2+
// candidates" branch.
using System.Reflection;
using Barotrauma;
using HarmonyLib;

namespace RescueAndMassOrder
{
    [HarmonyPatch(typeof(CrewManager), "CanOpenManualAssignment")]
    public static class CanOpenManualAssignmentPatch
    {
        static void Postfix(CrewManager __instance, GUIComponent node, ref bool __result)
        {
            if (__result) return;
            if (ManualAssignmentGate.ShouldOverride(__instance, node, minimapVariant: false))
            {
                __result = true;
            }
        }
    }

    [HarmonyPatch(typeof(CrewManager), "CanOpenManualAssignmentMinimapOrder")]
    public static class CanOpenManualAssignmentMinimapOrderPatch
    {
        static void Postfix(CrewManager __instance, GUIComponent node, ref bool __result)
        {
            if (__result) return;
            if (ManualAssignmentGate.ShouldOverride(__instance, node, minimapVariant: true))
            {
                __result = true;
            }
        }
    }

    internal static class ManualAssignmentGate
    {
        private static readonly FieldInfo CharacterContextField =
            AccessTools.Field(typeof(CrewManager), "characterContext");
        private static readonly FieldInfo ItemContextField =
            AccessTools.Field(typeof(CrewManager), "itemContext");
        private static readonly MethodInfo GetTargetSubmarineMethod =
            AccessTools.Method(typeof(CrewManager), "GetTargetSubmarine");

        public static bool ShouldOverride(CrewManager cm, GUIComponent node, bool minimapVariant)
        {
            if (node == null) return false;

            // Vanilla bails when characterContext is set; same here.
            if (CharacterContextField?.GetValue(cm) is Character) return false;

            // Extract Order from node.UserData. The minimap variant accepts both
            // a bare Order and a MinimapNodeData wrapper (struct with Order field).
            Order order = node.UserData as Order;
            if (order == null && minimapVariant && node.UserData != null)
            {
                var orderField = node.UserData.GetType().GetField("Order");
                if (orderField?.GetValue(node.UserData) is Order fromMinimap) order = fromMinimap;
            }
            if (order == null) return false;

            if (order.TargetAllCharacters) return false;

            // Vanilla requires the order to either have no options or have a
            // chosen option. We respect that - options must be picked first.
            if (order.Prefab.HasOptions && order.Option.IsEmpty) return false;

            // The target branch is the only one we override.
            if (!order.MustSetTarget) return false;
            if (order.TargetEntity != null) return false;

            // If a target was already picked via itemContext, vanilla would have
            // returned true; nothing to do here.
            if (ItemContextField?.GetValue(cm) is Item) return false;

            // Override condition: at least one matching item exists in the sub
            // so our per-character resolver has something to distribute.
            if (GetTargetSubmarineMethod?.Invoke(cm, null) is not Submarine sub) return false;
            var matching = order.GetMatchingItems(sub, true, interactableFor: Character.Controlled);
            return matching != null && matching.Count >= 1;
        }
    }
}
