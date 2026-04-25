// Adds the "Everyone" / "All <Job>" mass-distribute buttons to the minimap
// target-selection ring (the screen that appears AFTER the user picks an order
// like operateweapons but BEFORE they pick a specific turret). This is the
// natural place for "fill all turrets" - the user is choosing among items, so
// here we offer "skip the per-item choice and just spread the crew across all
// matching items."
//
// Without this, the existing MassAssignmentPatch only fires on the character-
// selection ring (which appears AFTER picking a single turret). For
// operateweapons the user wants a single click that distributes officers across
// every turret, not "pick turret #1, then assign one bot to turret #1, repeat
// for each turret."
//
// Implementation: postfix CrewManager.CreateMinimapNodes. Pull the candidate
// characters via the same GetCharactersForManualAssignment we already use, then
// reuse MassAssignmentPatch.CreateMassButton (which already handles per-character
// resolution via ResolvePerCharacterTargets when order.TargetEntity is null).
// The target ring's commandFrame uses the same coordinate system as the
// character ring's, so the buttons land in the same on-screen location.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework;

namespace RescueAndMassOrder
{
    [HarmonyPatch(typeof(CrewManager), "CreateMinimapNodes")]
    public static class MinimapMassAssignmentPatch
    {
        private static readonly FieldInfo CommandFrameField =
            AccessTools.Field(typeof(CrewManager), "commandFrame");
        private static readonly FieldInfo AssignmentSizeField =
            AccessTools.Field(typeof(CrewManager), "assignmentNodeSize");
        private static readonly MethodInfo GetCharactersMethod =
            AccessTools.Method(typeof(CrewManager), "GetCharactersForManualAssignment");

        static void Postfix(CrewManager __instance, Order order, Submarine submarine, List<Item> matchingItems)
        {
            if (order == null) return;
            if (matchingItems == null || matchingItems.Count < 2) return;

            if (!(CommandFrameField?.GetValue(__instance) is GUIFrame commandFrame)) return;
            if (AssignmentSizeField?.GetValue(__instance) is not Point nodeSize) return;

            var candidates = GetCharactersMethod?.Invoke(__instance, new object[] { order }) as List<Character>;
            if (candidates == null || candidates.Count < 1) return;

            var jobGroups = candidates
                .Where(c => c?.Info?.Job?.Prefab != null)
                .GroupBy(c => c.Info.Job.Prefab.Identifier)
                .Where(g => g.Count() >= 1)
                .ToList();

            int rowHeight = Math.Max(nodeSize.Y / 3, (int)(28 * GUI.Scale));
            int buttonWidth = (int)(220 * GUI.Scale);
            int xLeft = -(int)(380 * GUI.Scale);
            int yStart = -(int)(80 * GUI.Scale);

            int leftRow = 0;
            MassAssignmentPatch.CreateMassButton(
                __instance, commandFrame, order, candidates, dismiss: false,
                "Everyone (" + candidates.Count + ")",
                new Point(xLeft, yStart + leftRow * rowHeight),
                new Point(buttonWidth, rowHeight));
            leftRow++;

            foreach (var g in jobGroups)
            {
                var members = g.ToList();
                string jobName = members[0].Info?.Job?.Prefab?.Name?.Value ?? g.Key.Value;
                MassAssignmentPatch.CreateMassButton(
                    __instance, commandFrame, order, members, dismiss: false,
                    "All " + jobName + " (" + members.Count + ")",
                    new Point(xLeft, yStart + leftRow * rowHeight),
                    new Point(buttonWidth, rowHeight));
                leftRow++;
            }
        }
    }
}
