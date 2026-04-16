using System;
using System.Collections.Generic;
using System.Linq;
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

        public const int MaxCurrentOrders = 6;
        public static int HighestManualOrderPriority => MaxCurrentOrders;

        public void Initialize()
        {
            harmony = new Harmony(HarmonyId);
            harmony.PatchAll(Assembly.GetExecutingAssembly());
            LuaCsLogger.LogMessage("[Better Orders] loaded.", Color.LightGreen, Color.LightGreen);
        }

        public void OnLoadCompleted() { }
        public void PreInitPatching() { }

        public void Dispose()
        {
            harmony?.UnpatchSelf();
            harmony = null;
        }
    }

}
