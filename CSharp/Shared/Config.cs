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
        public bool EnableOrderExpansion { get; set; } = true;

        // Returns MaxCurrentOrders when expansion is on, vanilla 3 when off.
        // Use this in patches rather than MaxCurrentOrders directly.
        public int EffectiveMaxOrders => EnableOrderExpansion ? MaxCurrentOrders : 3;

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
                    Instance.MaxCurrentOrders = Math.Clamp(n, 3, 6);
                }
                if (fields.TryGetValue(nameof(EnableOrderExpansion), out var bv) &&
                    bool.TryParse(bv, out bool b))
                {
                    Instance.EnableOrderExpansion = b;
                }
                // Stamp the file time so CheckAndReloadIfChanged skips this file
                // on its first run (avoids a redundant reload at session start).
                _configFileTime = File.GetLastWriteTimeUtc(ConfigPath);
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
                sb.AppendLine("# Better Orders config. Changes apply immediately; no restart needed.");
                sb.AppendLine($"{nameof(EnableOrderExpansion)}={Instance.EnableOrderExpansion}");
                sb.AppendLine($"{nameof(MaxCurrentOrders)}={Instance.MaxCurrentOrders}");
                File.WriteAllText(ConfigPath, sb.ToString());
            }
            catch (Exception e)
            {
                LuaCsLogger.LogError($"[Better Orders] Config save failed: {e.Message}");
            }
        }

        // Tracks the file modification time of the last successful Load() so
        // CheckAndReloadIfChanged() can skip disk I/O when nothing has changed.
        private static DateTime _configFileTime = DateTime.MinValue;

        // Called from C# on a debounced timer. Returns true when the config file
        // was modified since the last Load() and a fresh Load() was performed.
        // The caller is responsible for any follow-up (e.g. clearing UI markers).
        public static bool CheckAndReloadIfChanged()
        {
            try
            {
                if (!File.Exists(ConfigPath)) return false;
                var writeTime = File.GetLastWriteTimeUtc(ConfigPath);
                if (writeTime <= _configFileTime) return false;
                _configFileTime = writeTime;
                Load();
                return true;
            }
            catch { return false; }
        }
    }
}
