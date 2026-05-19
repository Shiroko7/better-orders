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
        }

        public void OnLoadCompleted()
        {
            if (IsMoreOrdersActive())
            {
                MoreOrdersActive = true;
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

        // Removes the three patches that directly conflict with More Orders:
        //   • AddCurrentOrderIcon  – both mods do full-replacement prefixes; running
        //     both causes the icon list to be processed twice per call.
        //   • AddPreviousOrderIcon – same reason.
        //   • HighestManualOrderPriority getter – More Orders covers all callers of
        //     the order cap through its own wider patch set; our postfix is redundant.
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
        }

        // Set in OnLoadCompleted so PauseMenuSettingsPatch can skip the settings button
        // when More Orders owns the order cap.
        public static bool MoreOrdersActive { get; private set; }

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
