using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework;

namespace RescueAndMassOrder
{
    // Adds "Everyone" and per-job mass-target buttons to the order assignment ring.
    [HarmonyPatch(typeof(CrewManager), "CreateAssignmentNodes")]
    public static class MassAssignmentPatch
    {
        private static readonly FieldInfo CommandFrameField =
            AccessTools.Field(typeof(CrewManager), "commandFrame");
        private static readonly FieldInfo AssignmentSizeField =
            AccessTools.Field(typeof(CrewManager), "assignmentNodeSize");
        private static readonly FieldInfo CharacterContextField =
            AccessTools.Field(typeof(CrewManager), "characterContext");
        private static readonly MethodInfo GetCharactersMethod =
            AccessTools.Method(typeof(CrewManager), "GetCharactersForManualAssignment");
        private static readonly MethodInfo GetTargetSubMethod =
            AccessTools.Method(typeof(CrewManager), "GetTargetSubmarine");
        private static readonly MethodInfo GetPriorityMethod =
            AccessTools.Method(typeof(CrewManager), "GetManualOrderPriority");

        static void Postfix(CrewManager __instance, GUIComponent node, bool __result)
        {
            if (!__result || node == null) return;

            Order order = ExtractOrder(node.UserData);
            if (order == null) return;
            if (order.Prefab.Category == OrderCategory.Operate) return;
            if (order.MustSetTarget && order.TargetEntity == null) return;

            if (!(CommandFrameField?.GetValue(__instance) is GUIFrame commandFrame)) return;
            if (AssignmentSizeField?.GetValue(__instance) is not Point nodeSize) return;

            var candidates = GetCharactersMethod?.Invoke(__instance, new object[] { order }) as List<Character>;
            if (candidates == null || candidates.Count < 2) return;

            var jobGroups = candidates
                .Where(c => c?.Info?.Job?.Prefab != null)
                .GroupBy(c => c.Info.Job.Prefab.Identifier)
                .Where(g => g.Count() >= 1)
                .ToList();

            int rowHeight = Math.Max(nodeSize.Y / 3, (int)(28 * GUI.Scale));
            int buttonWidth = (int)(220 * GUI.Scale);
            int xLeft = -(int)(380 * GUI.Scale);
            int xRight = (int)(380 * GUI.Scale);
            int yStart = -(int)(80 * GUI.Scale);

            // Left column: mass-apply the order.
            int leftRow = 0;
            CreateMassButton(
                __instance, commandFrame, order, candidates, dismiss: false,
                "Everyone (" + candidates.Count + ")",
                new Point(xLeft, yStart + leftRow * rowHeight),
                new Point(buttonWidth, rowHeight));
            leftRow++;

            foreach (var g in jobGroups)
            {
                var members = g.ToList();
                string jobName = members[0].Info?.Job?.Prefab?.Name?.Value ?? g.Key.Value;
                CreateMassButton(
                    __instance, commandFrame, order, members, dismiss: false,
                    "All " + jobName + " (" + members.Count + ")",
                    new Point(xLeft, yStart + leftRow * rowHeight),
                    new Point(buttonWidth, rowHeight));
                leftRow++;
            }

            // Right column: mass-dismiss this specific order from anyone currently assigned.
            // Skip for the global "Dismissed" order itself - that's already covered by the left column
            // and represents the vanilla "drop all orders" action.
            bool isGlobalDismiss = order.Identifier == "dismissed";
            if (isGlobalDismiss) return;

            var dismissCandidates = candidates
                .Where(c => c != null && c.GetCurrentOrder(order) != null)
                .ToList();
            if (dismissCandidates.Count < 1) return;

            int rightRow = 0;
            CreateMassButton(
                __instance, commandFrame, order, dismissCandidates, dismiss: true,
                "Dismiss Everyone (" + dismissCandidates.Count + ")",
                new Point(xRight, yStart + rightRow * rowHeight),
                new Point(buttonWidth, rowHeight));
            rightRow++;

            var dismissJobGroups = dismissCandidates
                .Where(c => c?.Info?.Job?.Prefab != null)
                .GroupBy(c => c.Info.Job.Prefab.Identifier)
                .Where(g => g.Count() >= 1)
                .ToList();

            foreach (var g in dismissJobGroups)
            {
                var members = g.ToList();
                string jobName = members[0].Info?.Job?.Prefab?.Name?.Value ?? g.Key.Value;
                CreateMassButton(
                    __instance, commandFrame, order, members, dismiss: true,
                    "Dismiss " + jobName + " (" + members.Count + ")",
                    new Point(xRight, yStart + rightRow * rowHeight),
                    new Point(buttonWidth, rowHeight));
                rightRow++;
            }
        }

        private static Order ExtractOrder(object userData)
        {
            if (userData is Order direct) return direct;
            if (userData == null) return null;
            var orderProp = userData.GetType().GetProperty("Order");
            if (orderProp?.GetValue(userData) is Order fromProp) return fromProp;
            var orderField = userData.GetType().GetField("Order")
                          ?? userData.GetType().GetField("order");
            if (orderField?.GetValue(userData) is Order fromField) return fromField;
            return null;
        }

        private static void CreateMassButton(
            CrewManager cm, GUIFrame commandFrame, Order order,
            List<Character> targets, bool dismiss, string label, Point offset, Point size)
        {
            var rt = new RectTransform(size, parent: commandFrame.RectTransform, anchor: Anchor.Center)
            {
                AbsoluteOffset = offset
            };

            var btn = new GUIButton(rt, label, style: "GUIButtonSmall")
            {
                UserData = dismiss ? "massorder_dismiss_button" : "massorder_apply_button",
                ToolTip = dismiss
                    ? "Dismiss this order from " + targets.Count + " character(s)."
                    : "Apply this order to " + targets.Count + " character(s)."
            };

            btn.OnClicked = (_, __) =>
            {
                if (!CrewManager.CanIssueOrders) return false;

                var characterContext = CharacterContextField?.GetValue(cm) as Character;

                Item targetEntity = null;
                if (!dismiss && order.MustSetTarget && order.TargetEntity == null)
                {
                    var sub = GetTargetSubMethod?.Invoke(cm, null) as Submarine;
                    var matching = order.GetMatchingItems(
                        sub, true,
                        interactableFor: characterContext ?? Character.Controlled);
                    targetEntity = matching?.FirstOrDefault();
                }

                foreach (var target in targets)
                {
                    if (target == null || target.Removed || target.IsDead) continue;

                    if (dismiss)
                    {
                        var current = target.GetCurrentOrder(order);
                        if (current == null) continue;
                        var dismissal = current.GetDismissal()
                            .WithManualPriority(current.ManualPriority)
                            .WithOrderGiver(Character.Controlled);
                        cm.SetCharacterOrder(target, dismissal);
                    }
                    else
                    {
                        int priority = 0;
                        if (GetPriorityMethod != null)
                        {
                            priority = (int)GetPriorityMethod.Invoke(cm, new object[] { target, order });
                        }
                        var perTargetOrder = order
                            .WithItemComponent(targetEntity)
                            .WithManualPriority(priority)
                            .WithOrderGiver(Character.Controlled);
                        cm.SetCharacterOrder(target, perTargetOrder);
                    }
                }

                cm.DisableCommandUI();
                return true;
            };
        }
    }
}
