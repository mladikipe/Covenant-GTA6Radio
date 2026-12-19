-- Covenant Custom Radio Companion Script (VISE Luau)
-- Handles pause on vehicle exit, resume from exact position,
-- and the quick radio menu for picking local tracks.
-- Note: adjust native function names to match your port's VISE API version.

local Covenant = {
    stationName = "Covenant",
    pauseOnExit = true,
    resumeExactPosition = true,
    fadeDurationMs = 450,
    spatialMuffling = true,
    menuHotkey = "Ctrl + Shift + K",
    nextHotkey = "N",
    prevHotkey = "B",
    playPauseHotkey = "P",
    isInVehicle = false,
    wasPlayingBeforeExit = false,
    savedTrackIndex = 1,
    savedPositionSec = 0.0,
    menuOpen = false,
}

local function onEnterVehicle()
    Covenant.isInVehicle = true
    if Covenant.resumeExactPosition and Covenant.wasPlayingBeforeExit then
        -- VISE / custom radio bridge: resume track from saved timestamp
        print(string.format("[%s] Resume track #%d @ %.1fs (fade %dms)",
            Covenant.stationName,
            Covenant.savedTrackIndex,
            Covenant.savedPositionSec,
            Covenant.fadeDurationMs))
    end
end

local function onExitVehicle(currentTrackIndex, currentPositionSec, isPlaying)
    Covenant.isInVehicle = false
    Covenant.savedTrackIndex = currentTrackIndex or Covenant.savedTrackIndex
    Covenant.savedPositionSec = currentPositionSec or Covenant.savedPositionSec
    Covenant.wasPlayingBeforeExit = isPlaying and true or false

    if Covenant.pauseOnExit and Covenant.wasPlayingBeforeExit then
        -- VISE / custom radio bridge: pause local track instead of letting it play in background
        print(string.format("[%s] Paused track #%d @ %.1fs",
            Covenant.stationName,
            Covenant.savedTrackIndex,
            Covenant.savedPositionSec))
    end
end

local function toggleCovenantMenu()
    Covenant.menuOpen = not Covenant.menuOpen
    print(string.format("[%s] Quick menu: %s (Hotkey: %s)",
        Covenant.stationName,
        Covenant.menuOpen and "OPEN" or "CLOSED",
        Covenant.menuHotkey))
end

local function jsonEscape(s)
    s = tostring(s or "")
    s = s:gsub('\\', '\\\\'):gsub('"', '\"'):gsub('\n', ' '):gsub('\r', ' ')
    return s
end

local function tryReadStreetOrZone()
    -- Uses ViceHook / VISE native bindings when exposed by the active port build (safe pcall)
    local street = ""
    pcall(function()
        if type(GET_ENTITY_COORDS) == "function" and type(PLAYER_PED_ID) == "function" then
            local ped = PLAYER_PED_ID()
            local x, y, z = GET_ENTITY_COORDS(ped, true)
            if x and y and z then
                if type(GET_STREET_NAME_AT_COORD) == "function" and type(GET_STREET_NAME_FROM_HASH_KEY) == "function" then
                    local streetHash = GET_STREET_NAME_AT_COORD(x, y, z)
                    local resolved = GET_STREET_NAME_FROM_HASH_KEY(streetHash)
                    if resolved and resolved ~= "" then
                        street = tostring(resolved)
                    end
                end
                if street == "" and type(GET_ZONE_AT_COORDS) == "function" then
                    local zone = GET_ZONE_AT_COORDS(x, y, z)
                    if zone and zone ~= "" then
                        street = tostring(zone)
                    end
                end
            end
        end
    end)
    return street
end

local function writeLiveStatus(trackTitle, artist, isPlaying, streetOverride)
    if type(io) ~= "table" or type(io.open) ~= "function" then
        return false
    end
    local street = streetOverride or tryReadStreetOrZone()
    local payload = string.format(
        '{"track":"%s","artist":"%s","street":"%s","isPlaying":%s}',
        jsonEscape(trackTitle or ""),
        jsonEscape(artist or ""),
        jsonEscape(street or ""),
        (isPlaying and "true" or "false")
    )
    local ok = pcall(function()
        local f = io.open("plugins/gta6-custom-radio/covenant_status.json", "w")
            or io.open("covenant_status.json", "w")
        if f then
            f:write(payload)
            f:close()
        end
    end)
    return ok
end

local function reportNowPlaying(trackTitle, artist, isPlaying)
    return writeLiveStatus(trackTitle, artist, isPlaying, nil)
end

local function reportStreet(streetName)
    return writeLiveStatus(nil, nil, Covenant.wasPlayingBeforeExit, streetName)
end

return {
    config = Covenant,
    onEnterVehicle = onEnterVehicle,
    onExitVehicle = onExitVehicle,
    toggleCovenantMenu = toggleCovenantMenu,
    reportNowPlaying = reportNowPlaying,
    reportStreet = reportStreet,
}
