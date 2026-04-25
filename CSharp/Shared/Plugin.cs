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

        public void OnLoadCompleted() { }
        public void PreInitPatching() { }

        public void Dispose()
        {
            Config.Save();
            harmony?.UnpatchSelf();
            harmony = null;
        }
    }
}
