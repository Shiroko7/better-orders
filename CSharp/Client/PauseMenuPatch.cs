// Settings button injection for the pause menu is handled by Lua/Autorun/settings.lua.
// This file exists solely to satisfy the Plugin.Dispose() -> PauseMenuSettingsPatch.Cleanup() call.
namespace RescueAndMassOrder
{
    public static class PauseMenuSettingsPatch
    {
        public static void Cleanup() { }
    }
}
