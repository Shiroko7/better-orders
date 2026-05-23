-- Better Orders – pause menu settings button
-- Writes MaxCurrentOrders to the config file. The C# HighestManualOrderPriorityPatch
-- checks the file modification time every 3 seconds and reloads Config.Instance
-- when a change is detected, so no Lua→C# interop is needed here.

local configPath = nil

local function initConfigPath()
    local localApp = os.getenv and os.getenv("LOCALAPPDATA")
    if localApp and localApp ~= "" then
        configPath = localApp .. "\\Daedalic Entertainment GmbH\\Barotrauma\\ModConfigs\\BetterOrders.cfg"
        return
    end
    local ok, path = pcall(function()
        return LuaUserData.CreateStatic("System.Environment").GetFolderPath(28)
    end)
    if ok and path and path ~= "" then
        configPath = path .. "\\Daedalic Entertainment GmbH\\Barotrauma\\ModConfigs\\BetterOrders.cfg"
    end
end
pcall(initConfigPath)
print("[Better Orders] Config path: " .. tostring(configPath))

local function readConfig()
    if not configPath then return true, 6 end
    local ok, text = pcall(function() return File.Read(configPath) end)
    if not ok or not text then return true, 6 end
    local enableStr = text:match("EnableOrderExpansion%s*=%s*(%a+)")
    local enabled = enableStr == nil or enableStr:lower() ~= "false"
    local maxOrders = tonumber(text:match("MaxCurrentOrders%s*=%s*(%d+)")) or 6
    return enabled, maxOrders
end

local function writeConfig(enabled, maxOrders)
    if not configPath then
        print("[Better Orders] Cannot write config: path not resolved.")
        return false
    end
    maxOrders = math.max(3, math.min(6, math.floor(maxOrders + 0.5)))
    local ok, err = pcall(function()
        File.Write(configPath,
            "# Better Orders config. Edit and restart (or use in-game menu).\n" ..
            "EnableOrderExpansion=" .. (enabled and "True" or "False") .. "\n" ..
            "MaxCurrentOrders=" .. maxOrders .. "\n")
    end)
    if ok then
        print("[Better Orders] Config saved. EnableOrderExpansion=" .. tostring(enabled) ..
              " MaxCurrentOrders=" .. maxOrders)
        return true
    else
        print("[Better Orders] File write failed: " .. tostring(err))
        return false
    end
end

-- Walk all descendants of a component into a table.
local function GetChildren(comp)
    local t = {}
    for v in comp.GetAllChildren() do table.insert(t, v) end
    return t
end

-- Locate the pause menu's button layout group:
-- PauseMenu → AllDescendants[2] → AllDescendants[1]
local function getButtonList(frame)
    local fc = GetChildren(frame)
    if #fc < 2 then return nil end
    local ic = GetChildren(fc[2])
    if #ic < 1 then return nil end
    return ic[1]
end

local settingsPanel = nil

local function closeSettings()
    if settingsPanel then
        pcall(function()
            if settingsPanel.Parent then
                settingsPanel.Parent.RemoveChild(settingsPanel)
            end
        end)
        settingsPanel = nil
    end
end

local function openSettings(pauseMenuFrame)
    closeSettings()
    local enabled, maxOrders = readConfig()
    local expandEnabled = enabled

    -- List fills the whole panel so Apply & Close sits inside the border.
    local panel = GUI.Frame(
        GUI.RectTransform(Vector2(0.40, 0.46), pauseMenuFrame.RectTransform, GUI.Anchor.Center))
    settingsPanel = panel

    local list = GUI.ListBox(
        GUI.RectTransform(Vector2(1, 1), panel.RectTransform))
    local c = list.Content

    GUI.TextBlock(GUI.RectTransform(Vector2(1, 0.09), c.RectTransform),
        "Better Orders - Settings", nil, nil, GUI.Alignment.Center)

    GUI.TextBlock(GUI.RectTransform(Vector2(1, 0.17), c.RectTransform),
        "Max simultaneous orders per character.\n(Vanilla default = 3; More Orders overrides this.)",
        nil, nil, GUI.Alignment.Center, true)

    local function toggleLabel()
        return expandEnabled and "Extended orders: ON" or "Extended orders: OFF"
    end

    -- Pre-declare so toggleBtn's callback can reference it (input is created after).
    local input

    local toggleBtn = GUI.Button(
        GUI.RectTransform(Vector2(0.55, 0.09), c.RectTransform, GUI.Anchor.TopCenter),
        toggleLabel(), GUI.Alignment.Center, "GUIButtonSmall")

    GUI.TextBlock(GUI.RectTransform(Vector2(1, 0.09), c.RectTransform),
        "Max orders per character (3-6):", nil, nil, GUI.Alignment.Center)

    input = GUI.NumberInput(
        GUI.RectTransform(Vector2(0.38, 0.11), c.RectTransform, GUI.Anchor.TopCenter), NumberType.Int)
    input.MinValueInt = 3
    input.MaxValueInt = 6
    input.IntValue = maxOrders
    input.Enabled = expandEnabled

    toggleBtn.OnClicked = function(btn, userData)
        expandEnabled = not expandEnabled
        btn.Text = toggleLabel()
        input.Enabled = expandEnabled
        return true
    end

    GUI.TextBlock(GUI.RectTransform(Vector2(1, 0.14), c.RectTransform),
        "Changes should take effect immediately\n(no restart needed).",
        nil, nil, GUI.Alignment.Center, true)

    local applyBtn = GUI.Button(
        GUI.RectTransform(Vector2(0.65, 0.11), c.RectTransform, GUI.Anchor.TopCenter),
        "Apply & Close", GUI.Alignment.Center, "GUIButton")
    applyBtn.OnClicked = function()
        writeConfig(expandEnabled, input.IntValue)
        closeSettings()
        return true
    end
end

Hook.Patch("Barotrauma.GUI", "TogglePauseMenu", {}, function()
    if not GUI.GUI.PauseMenuOpen then
        closeSettings()
        return
    end

    local frame = GUI.GUI.PauseMenu
    if not frame then return end

    local list = getButtonList(frame)
    if not list then return end

    for _, ch in ipairs(GetChildren(list)) do
        if ch.UserData == "betterorders_btn" then return end
    end

    local btn = GUI.Button(
        GUI.RectTransform(Vector2(1, 0.1), list.RectTransform),
        "Better Orders Settings", GUI.Alignment.Center, "GUIButtonSmall")
    btn.UserData = "betterorders_btn"
    btn.OnClicked = function()
        openSettings(frame)
        return true
    end
end, Hook.HookMethodType.After)
