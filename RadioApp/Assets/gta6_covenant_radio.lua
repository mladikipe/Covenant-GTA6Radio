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
    s = s:gsub('\\', '\\\\'):gsub('"', '\\"'):gsub('%c', ' ')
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

local latestTrack, latestArtist, latestPlaying = "", "", nil
local latestStreet = ""
local chapter, mission, storyAge = "", "", nil
local function writeLiveStatus()
    if type(vise) == "table" and vise.storage and vise.storage.set then
        -- The VISE sandbox does not expose io.open. Never store coordinates.
        return pcall(function()
            if latestPlaying ~= nil then
                vise.storage.set("track", latestTrack)
                vise.storage.set("artist", latestArtist)
                vise.storage.set("isPlaying", latestPlaying)
            end
            vise.storage.set("street", latestStreet)
            if storyAge ~= nil then
                vise.storage.set("chapter", chapter)
                vise.storage.set("mission", mission)
            end
        end)
    end
    if type(io) ~= "table" or type(io.open) ~= "function" then return false end
    local playback = ""
    if latestPlaying ~= nil then
        playback = string.format(',"track":"%s","artist":"%s","isPlaying":%s',
            jsonEscape(latestTrack), jsonEscape(latestArtist), latestPlaying and "true" or "false")
    end
    if storyAge ~= nil then
        playback = playback .. string.format(',"chapter":"%s","mission":"%s"', jsonEscape(chapter), jsonEscape(mission))
    end
    local payload = string.format('{"street":"%s"%s}', jsonEscape(latestStreet), playback)
    local ok, written = pcall(function()
        local file = io.open("plugins/gta6-custom-radio/covenant_status.json", "w")
            or io.open("covenant_status.json", "w")
        if not file then return false end
        file:write(payload)
        file:close()
        return true
    end)
    return ok and written
end

local function reportNowPlaying(trackTitle, artist, isPlaying)
    latestTrack, latestArtist, latestPlaying = trackTitle or "", artist or "", isPlaying == true
    return writeLiveStatus()
end

local function reportStreet(streetName)
    latestStreet = type(streetName) == "string" and streetName or ""
    return writeLiveStatus()
end

-- A port with story events can refresh this pair every 10 seconds.
-- Pass an empty mission on completion. Never guess progress from time.
local function reportStory(currentChapter, activeMission)
    chapter = tostring(currentChapter or "")
    mission = tostring(activeMission or "")
    storyAge = 0
    return writeLiveStatus()
end

-- Poll only on hosts exposing named location helpers. Other ports can call
-- reportStreet or supply a session-scoped presence.json to Covenant.
if type(vise) == "table" and vise.on_tick then
    local elapsed = 5
    vise.on_tick(function(dt)
        if storyAge ~= nil and storyAge < 30 then
            storyAge = storyAge + dt
            if storyAge >= 30 then
                chapter, mission = "", ""
                writeLiveStatus()
            end
        end
        if type(GET_ENTITY_COORDS) ~= "function" then return end
        elapsed = elapsed + dt
        if elapsed < 5 then return end
        elapsed = 0
        reportStreet(tryReadStreetOrZone())
    end)
end

return {
    config = Covenant,
    onEnterVehicle = onEnterVehicle,
    onExitVehicle = onExitVehicle,
    toggleCovenantMenu = toggleCovenantMenu,
    reportNowPlaying = reportNowPlaying,
    reportStreet = reportStreet,
    reportStory = reportStory,
}
