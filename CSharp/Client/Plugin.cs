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
        private static readonly MethodInfo GetCharactersMethod =
            AccessTools.Method(typeof(CrewManager), "GetCharactersForManualAssignment");
        private static readonly MethodInfo GetTargetSubMethod =
            AccessTools.Method(typeof(CrewManager), "GetTargetSubmarine");
        private static readonly MethodInfo GetPriorityMethod =
            AccessTools.Method(typeof(CrewManager), "GetManualOrderPriority");

        static void Postfix(CrewManager __instance, object[] __args)
        {
            // Use __args instead of a named GUIComponent parameter: the parameter name
            // in the game binary may differ from "node", causing Harmony to pass null.
            // Scanning __args for the first GUIComponent is robust across build changes.
            // Also removed bool __result: CreateAssignmentNodes likely returns void
            // (same pattern as CreateMinimapNodes), so __result would always be false.
            GUIComponent node = null;
            if (__args != null)
                foreach (var a in __args)
                    if (a is GUIComponent gc) { node = gc; break; }
            if (node == null) return;

            Order order = ExtractOrder(node.UserData);
            if (order == null) return;
            // We used to bail out for OrderCategory.Operate (operateweapons,
            // operatereactor, ...) because vanilla had no good way to mass-assign
            // them - one global target couldn't satisfy "give every officer their
            // own turret". ResolvePerCharacterTargets now does that distribution
            // correctly, so we let the mass-assign buttons appear for these orders
            // too. The "Everyone" / "All Security" button on operateweapons will
            // spread officers across the available turrets, ranked by job > skill
            // > proximity, with extras skipped instead of double-assigned.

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

        // Picks one item per target character for orders that require a target.
        // Ranking is four-tiered, primary -> secondary -> tertiary -> tiebreaker:
        //   1. Bot vs player: bots take items first, players only get assigned
        //      when bots have run out (e.g., 5 turrets and 2 bots: bots claim 2,
        //      players fill the remaining 3). The user is rarely happy being
        //      auto-ordered to operate weapons - this keeps the mass action a
        //      crew-management tool, not something that yanks the player away
        //      from whatever they were doing.
        //   2. Job match: a security officer beats a mechanic for operateweapons,
        //      regardless of either character's weapons skill. Job is the dominant
        //      signal because vanilla balance assumes the "right" job has gear,
        //      reach, and traits the skill number doesn't capture.
        //   3. Skill in the order's relevant skill (within the same job tier,
        //      higher skill goes first - the better gunner gets the better gun).
        //   4. Proximity: among the items the character can reach, prefer ones
        //      that no higher-ranked teammate has already claimed, and pick the
        //      closest of that pool.
        // Characters with zero reachable items map to null - the caller skips
        // them instead of triggering the vanilla "required target entity not
        // found" error.
        // Both job set and skill are inferred from the order identifier
        // (keyword match), since OrderPrefab's skill/job collection shape varies
        // across game versions.
        private static Dictionary<Character, Item> ResolvePerCharacterTargets(
            Order order, Submarine sub, List<Character> targets)
        {
            var result = new Dictionary<Character, Item>();
            var skillId = InferRelevantSkill(order);
            var preferredJobs = InferAppropriateJobs(order);

            int JobTier(Character c)
            {
                if (preferredJobs.Count == 0) return 0;
                var jobId = c.Info?.Job?.Prefab?.Identifier ?? Identifier.Empty;
                return preferredJobs.Contains(jobId) ? 1 : 0;
            }

            float SkillScore(Character c) =>
                skillId.IsEmpty ? 0f : c.GetSkillLevel(skillId);

            var ranked = targets
                .Where(c => c != null && !c.Removed && !c.IsDead)
                .OrderByDescending(c => c.IsBot)
                .ThenByDescending(JobTier)
                .ThenByDescending(SkillScore)
                .ToList();

            var used = new HashSet<Item>();
            foreach (var c in ranked)
            {
                var interactable = order.GetMatchingItems(sub, true, interactableFor: c);
                if (interactable == null || interactable.Count == 0)
                {
                    result[c] = null;
                    continue;
                }
                // One item per character: if every reachable item has already been
                // claimed by a higher-ranked teammate, skip this character rather
                // than double-assigning. Matches the "fill all turrets" semantic -
                // 5 officers + 3 turrets means 3 get a turret and 2 are skipped,
                // not "5 share the closest turret."
                var unused = interactable.Where(i => i != null && !used.Contains(i)).ToList();
                if (unused.Count == 0)
                {
                    result[c] = null;
                    continue;
                }

                Item best = null;
                float bestDistSq = float.MaxValue;
                var pos = c.WorldPosition;
                foreach (var item in unused)
                {
                    if (item == null) continue;
                    float d = Vector2.DistanceSquared(GetInteractionPosition(order, item), pos);
                    if (d < bestDistSq) { bestDistSq = d; best = item; }
                }
                result[c] = best;
                if (best != null) used.Add(best);
            }
            return result;
        }

        // Returns the world position the character actually has to walk to in order
        // to operate the matched item. For orders with UseController=true (e.g.
        // operateweapons -> turret matched, but the human interacts via a periscope
        // tagged "periscope"), the matched Item is the gun on the sub exterior while
        // the operator stands at the periscope, possibly several rooms away. Using
        // the gun's position would rank by "where's the cannon" instead of "where
        // does the bot have to stand," which is wrong - a periscope on the bridge
        // controlling an aft-mounted railgun should rank by bridge proximity.
        // For orders without UseController, the matched item IS the interaction
        // point, so we return its position unchanged.
        private static Vector2 GetInteractionPosition(Order order, Item item)
        {
            if (order?.Prefab?.UseController == true)
            {
                var controller = item.FindController(tags: order.Prefab.ControllerTags);
                if (controller?.Item != null) return controller.Item.WorldPosition;
            }
            return item.WorldPosition;
        }

        private static Identifier InferRelevantSkill(Order order)
        {
            string id = order.Identifier.Value?.ToLowerInvariant() ?? "";
            if (id.Contains("weapon")) return "weapons".ToIdentifier();
            if (id.Contains("reactor") || id.Contains("electric")) return "electrical".ToIdentifier();
            if (id.Contains("engine") || id.Contains("repair") || id.Contains("pump") ||
                id.Contains("mech") || id.Contains("fixleak")) return "mechanical".ToIdentifier();
            if (id.Contains("medic") || id.Contains("treat") || id.Contains("heal") ||
                id.Contains("rescue") || id.Contains("firstaid")) return "medical".ToIdentifier();
            if (id.Contains("helm") || id.Contains("steer") || id.Contains("pilot")) return "helm".ToIdentifier();
            return Identifier.Empty;
        }

        private static HashSet<Identifier> InferAppropriateJobs(Order order)
        {
            string id = order.Identifier.Value?.ToLowerInvariant() ?? "";
            var jobs = new HashSet<Identifier>();
            if (id.Contains("weapon"))
            {
                jobs.Add("securityofficer".ToIdentifier());
            }
            else if (id.Contains("reactor") || id.Contains("electric"))
            {
                jobs.Add("engineer".ToIdentifier());
            }
            else if (id.Contains("engine") || id.Contains("repair") || id.Contains("pump") ||
                     id.Contains("mech") || id.Contains("fixleak"))
            {
                jobs.Add("mechanic".ToIdentifier());
                jobs.Add("engineer".ToIdentifier());
            }
            else if (id.Contains("medic") || id.Contains("treat") || id.Contains("heal") ||
                     id.Contains("rescue") || id.Contains("firstaid"))
            {
                jobs.Add("medicaldoctor".ToIdentifier());
            }
            else if (id.Contains("helm") || id.Contains("steer") || id.Contains("pilot"))
            {
                jobs.Add("captain".ToIdentifier());
            }
            return jobs;
        }

        internal static void CreateMassButton(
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

                // Per-character target resolution for orders that must have a target
                // (e.g. operateweapons - each character gets their own gun based on
                // skill ranking and proximity, instead of one global target that some
                // characters can't reach).
                Dictionary<Character, Item> perCharacterTargets = null;
                if (!dismiss && order.MustSetTarget && order.TargetEntity == null)
                {
                    var sub = GetTargetSubMethod?.Invoke(cm, null) as Submarine;
                    perCharacterTargets = ResolvePerCharacterTargets(order, sub, targets);
                }

                int applied = 0, skipped = 0;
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
                        applied++;
                    }
                    else
                    {
                        Item targetItem = null;
                        if (perCharacterTargets != null)
                        {
                            perCharacterTargets.TryGetValue(target, out targetItem);
                            if (targetItem == null) { skipped++; continue; }
                        }

                        int priority = 0;
                        if (GetPriorityMethod != null)
                        {
                            priority = (int)GetPriorityMethod.Invoke(cm, new object[] { target, order });
                        }
                        var perTargetOrder = order
                            .WithItemComponent(targetItem)
                            .WithManualPriority(priority)
                            .WithOrderGiver(Character.Controlled);
                        cm.SetCharacterOrder(target, perTargetOrder);
                        applied++;
                    }
                }

                if (skipped > 0)
                {
                    LuaCsLogger.LogMessage(
                        $"[Better Orders] Mass-applied to {applied}/{applied + skipped}; {skipped} had no reachable target.");
                }
                cm.DisableCommandUI();
                return true;
            };
        }
    }
}
