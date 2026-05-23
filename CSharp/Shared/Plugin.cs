using System;
using System.Reflection;
using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework;

namespace RescueAndMassOrder
{
    public partial class Plugin : IAssemblyPlugin
    {
        public static Harmony harmony;
        public const string HarmonyId = "RescueAndMassOrder";

        public void Initialize()
        {
            Config.Load();
            harmony = new Harmony(HarmonyId);
            harmony.PatchAll(Assembly.GetExecutingAssembly());
            LuaCsLogger.LogMessage("[Better Orders] loaded.", Color.LightGreen, Color.LightGreen);

            // Sanity check: CharacterInfo.HighestManualOrderPriority exists on both
            // server and client assemblies, so this correctly reports 0 postfixes on
            // the server (expected – the patch is in Client/) and 1 postfix on the
            // client. The other CrewManager GUI methods are client-only and would
            // always show PATCH MISS here, so we don't check them.
            ReportPatchStatus("CharacterInfo.HighestManualOrderPriority (getter)",
                AccessTools.PropertyGetter(typeof(CharacterInfo),
                    nameof(CharacterInfo.HighestManualOrderPriority)));
        }

        private static void ReportPatchStatus(string label, System.Reflection.MethodBase target)
        {
            if (target == null)
            {
                LuaCsLogger.LogError($"[Better Orders] PATCH MISS: {label} – method not found in this game build.");
                return;
            }
            var info = Harmony.GetPatchInfo(target);
            int pre = info?.Prefixes?.Count ?? 0;
            int post = info?.Postfixes?.Count ?? 0;
            int trans = info?.Transpilers?.Count ?? 0;
            LuaCsLogger.LogMessage(
                $"[Better Orders] Patch status: {label} → prefixes={pre}, postfixes={post}, transpilers={trans}",
                Color.LightGreen, Color.LightGreen);
        }

        public void OnLoadCompleted()
        {
            if (IsMoreOrdersActive())
            {
                UnpatchOrderCapAndUI();
                LuaCsLogger.LogMessage(
                    "[Better Orders] More Orders detected – order cap and UI patches yielded to More Orders.",
                    Color.Yellow, Color.Yellow);
            }
        }

        // Checks whether the More Orders mod (workshop id 3574799606) is loaded by looking
        // for its plugin type in the current AppDomain. Called from OnLoadCompleted so all
        // mods have already been initialised before we check.
        private static bool IsMoreOrdersActive()
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (asm.GetType("MoreOrders.Mod") != null) return true;
            }
            return false;
        }

        // Removes the four patches that directly conflict with More Orders:
        //   • AddCurrentOrderIcon  – both mods do full-replacement prefixes; running
        //     both causes the icon list to be processed twice per call.
        //   • AddPreviousOrderIcon – same reason.
        //   • HighestManualOrderPriority getter – More Orders covers all callers of
        //     the order cap through its own wider patch set; our postfix is redundant.
        //   • AddCharacterToCrewList – our postfix pre-scales the orderGroup width
        //     based on NonScaledSize.X. More Orders later re-scales the SAME group
        //     based on currentOrderIconList.Parent.Rect.Width (the CURRENT width),
        //     so it compounds on top of our scaling. With both active the orderGroup
        //     ends up roughly 4× vanilla width and the crew-row layout overlaps the
        //     portrait/task area – this is the "More Orders breaks the UI" symptom.
        //     Leaving the resize entirely to More Orders fixes it.
        // All other Better Orders patches (mass assignment, minimap, smart medication,
        // allow-manual-assignment gate) are not touched by More Orders and stay active.
        private static void UnpatchOrderCapAndUI()
        {
            var addCurrent = typeof(CrewManager).GetMethod("AddCurrentOrderIcon", AccessTools.all);
            if (addCurrent != null)
                harmony.Unpatch(addCurrent, HarmonyPatchType.Prefix, HarmonyId);

            var addPrevious = typeof(CrewManager).GetMethod("AddPreviousOrderIcon", AccessTools.all);
            if (addPrevious != null)
                harmony.Unpatch(addPrevious, HarmonyPatchType.Prefix, HarmonyId);

            var highestPriorityGetter = AccessTools.PropertyGetter(
                typeof(CharacterInfo), nameof(CharacterInfo.HighestManualOrderPriority));
            if (highestPriorityGetter != null)
                harmony.Unpatch(highestPriorityGetter, HarmonyPatchType.Postfix, HarmonyId);

            var addCrewRow = typeof(CrewManager).GetMethod("AddCharacterToCrewList", AccessTools.all);
            if (addCrewRow != null)
                harmony.Unpatch(addCrewRow, HarmonyPatchType.Postfix, HarmonyId);
        }

        public void PreInitPatching() { }

        public void Dispose()
        {
            Config.Save();
#if CLIENT
            PauseMenuSettingsPatch.Cleanup();
#endif
            harmony?.UnpatchSelf();
            harmony = null;
        }
    }
}
