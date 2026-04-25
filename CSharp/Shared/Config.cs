using System;
using System.Collections.Generic;
using System.IO;
using Barotrauma;

namespace RescueAndMassOrder
{
    // Tiny key=value config so we don't depend on a JSON library being in the LuaCs
    // reference set. One line per field; blank lines and `#` comments ignored.
    public class Config
    {
        public int MaxCurrentOrders { get; set; } = 6;

        public static Config Instance { get; private set; } = new Config();

        private static string ConfigDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Daedalic Entertainment GmbH",
            "Barotrauma",
            "ModConfigs");

        private static string ConfigPath => Path.Combine(ConfigDir, "BetterOrders.cfg");

        public static void Load()
        {
            try
            {
                if (!File.Exists(ConfigPath))
                {
                    Save();
                    return;
                }
                var fields = new Dictionary<string, string>();
                foreach (var rawLine in File.ReadAllLines(ConfigPath))
                {
                    string line = rawLine.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    fields[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }

                if (fields.TryGetValue(nameof(MaxCurrentOrders), out var v) &&
                    int.TryParse(v, out int n))
                {
                    Instance.MaxCurrentOrders = n;
                }
                LuaCsLogger.LogMessage($"[Better Orders] Config loaded. MaxCurrentOrders={Instance.MaxCurrentOrders}");
            }
            catch (Exception e)
            {
                LuaCsLogger.LogError($"[Better Orders] Config load failed: {e.Message}");
            }
        }

        public static void Save()
        {
            try
            {
                if (!Directory.Exists(ConfigDir)) Directory.CreateDirectory(ConfigDir);
                var sb = new System.Text.StringBuilder();
                sb.AppendLine("# Better Orders config. Edit and restart (or relaunch pause menu).");
                sb.AppendLine($"{nameof(MaxCurrentOrders)}={Instance.MaxCurrentOrders}");
                File.WriteAllText(ConfigPath, sb.ToString());
            }
            catch (Exception e)
            {
                LuaCsLogger.LogError($"[Better Orders] Config save failed: {e.Message}");
            }
        }
    }
}
