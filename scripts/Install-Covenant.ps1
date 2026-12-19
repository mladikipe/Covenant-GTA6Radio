param(
    [string]$PayloadDir = "$PSScriptRoot\..\payload",
    [string]$ConfigDir = "$PSScriptRoot\..\config",
    [string]$PluginDir = "$PSScriptRoot\..\plugin",
    [string]$OnlyPortIds = "",
    [switch]$Silent
)

$ErrorActionPreference = "Stop"
$portsFile = Join-Path $ConfigDir "ports.json"
if (-not (Test-Path $portsFile)) {
    Write-Host "ports.json not found at: $portsFile" -ForegroundColor Red
    exit 1
}

$filterIds = @()
if (-not [string]::IsNullOrWhiteSpace($OnlyPortIds)) {
    $filterIds = $OnlyPortIds.Split(",") | ForEach-Object { $_.Trim() } | Where-Object { $_ -ne "" }
}

$manifest = Get-Content $portsFile -Raw | ConvertFrom-Json
$drives = (Get-PSDrive -PSProvider FileSystem | Where-Object { $_.Free -ne $null }).Root
$installed = 0

foreach ($port in $manifest.ports) {
    if ($filterIds.Count -gt 0 -and ($filterIds -notcontains $port.id)) {
        continue
    }
    $foundDir = $null
    $candidates = New-Object System.Collections.Generic.List[string]

    foreach ($rawPath in $port.searchPaths) {
        $expanded = [Environment]::ExpandEnvironmentVariables($rawPath)
        $candidates.Add($expanded)
        if ($expanded.Length -gt 3 -and $expanded[1] -eq ':' -and $expanded[2] -eq '\') {
            $rel = $expanded.Substring(3)
            foreach ($drive in $drives) {
                $candidates.Add((Join-Path $drive $rel))
            }
        }
    }

    foreach ($dir in ($candidates | Select-Object -Unique)) {
        if (-not (Test-Path $dir)) { continue }
        $hasExe = ($port.executables | Where-Object { Test-Path (Join-Path $dir $_) } | Select-Object -First 1) -or
                  (Test-Path (Join-Path $dir $port.gameExecutable))
        if ($hasExe) {
            $foundDir = $dir
            break
        }
    }

    if (-not $foundDir) {
        if (-not $Silent) { Write-Host "[Skipped] $($port.name) not found." -ForegroundColor DarkGray }
        continue
    }

    # 1. Auto-install VISE if missing
    $hasVise = ($port.viseFiles | Where-Object { Test-Path (Join-Path $foundDir $_) } | Select-Object -First 1)
    if (-not $hasVise) {
        try {
            if (-not $Silent) { Write-Host "Downloading VISE for $($port.name)..." -ForegroundColor Yellow }
            $viseRel = Invoke-RestMethod -Uri "https://api.github.com/repos/letilav0/VISE/releases/latest" -Headers @{ "User-Agent" = "CovenantInstaller" }
            $viseAsset = $viseRel.assets | Where-Object { $_.name -match "runner-bundle" -and $_.name -match "windows" -and $_.name -like "*.zip" } | Select-Object -First 1
            if ($viseAsset) {
                $tmpVise = Join-Path $env:TEMP ("covenant_vise_" + [guid]::NewGuid().ToString("N"))
                New-Item -ItemType Directory -Force -Path $tmpVise | Out-Null
                $zipVise = Join-Path $tmpVise $viseAsset.name
                Invoke-WebRequest -Uri $viseAsset.browser_download_url -OutFile $zipVise
                $extVise = Join-Path $tmpVise "ext"
                Expand-Archive -Path $zipVise -DestinationPath $extVise -Force
                $srcVise = $extVise
                $items = Get-ChildItem $extVise
                if ($items.Count -eq 1 -and $items[0].PSIsContainer) { $srcVise = $items[0].FullName }
                Copy-Item "$srcVise\*" $foundDir -Recurse -Force
                Remove-Item $tmpVise -Recurse -Force -ErrorAction SilentlyContinue
            }
        } catch {
            if (-not $Silent) { Write-Host "[Warning] Could not download VISE: $($_.Exception.Message)" -ForegroundColor Red }
        }
    }

    # 2. Auto-install GTA-6-Custom-Radio-Station plugin if missing
    try {
        $pluginsRoot = Join-Path $foundDir "plugins"
        New-Item -ItemType Directory -Force -Path $pluginsRoot | Out-Null
        $radioRel = Invoke-RestMethod -Uri "https://api.github.com/repos/kunaiss/GTA-6-Custom-Radio-Station/releases/latest" -Headers @{ "User-Agent" = "CovenantInstaller" }
        $radioAsset = $radioRel.assets | Where-Object { $_.name -like "*.zip" -or $_.name -like "*.vmod" -or $_.name -like "*.asi" -or $_.name -like "*.dll" } | Select-Object -First 1
        if ($radioAsset) {
            $tmpRad = Join-Path $env:TEMP ("covenant_radio_" + [guid]::NewGuid().ToString("N"))
            New-Item -ItemType Directory -Force -Path $tmpRad | Out-Null
            $dlRad = Join-Path $tmpRad $radioAsset.name
            Invoke-WebRequest -Uri $radioAsset.browser_download_url -OutFile $dlRad
            if ($radioAsset.name -like "*.asi" -or $radioAsset.name -like "*.dll") {
                Copy-Item $dlRad (Join-Path $pluginsRoot $radioAsset.name) -Force
            } else {
                $extRad = Join-Path $tmpRad "ext"
                $zipRad = if ($dlRad -like "*.zip") { $dlRad } else { "$dlRad.zip" }
                if ($zipRad -ne $dlRad) { Copy-Item $dlRad $zipRad -Force }
                Expand-Archive -Path $zipRad -DestinationPath $extRad -Force
                $srcRad = $extRad
                $ritems = Get-ChildItem $extRad
                if ($ritems.Count -eq 1 -and $ritems[0].PSIsContainer) { $srcRad = $ritems[0].FullName }
                if ((Test-Path (Join-Path $srcRad "plugins")) -or (Test-Path (Join-Path $srcRad "vicemods"))) {
                    Copy-Item "$srcRad\*" $foundDir -Recurse -Force
                } else {
                    Copy-Item "$srcRad\*" $pluginsRoot -Recurse -Force
                }
            }
            Remove-Item $tmpRad -Recurse -Force -ErrorAction SilentlyContinue
        }
    } catch {
        if (-not $Silent) { Write-Host "[Warning] Custom Radio plugin not downloaded: $($_.Exception.Message)" -ForegroundColor Red }
    }

    $altTarget = Join-Path $foundDir $port.altPluginSubPath
    $altParent = Split-Path $altTarget -Parent
    if ($altParent -and (Test-Path $altParent)) {
        $targetDir = $altTarget
    } else {
        $targetDir = Join-Path $foundDir $port.pluginSubPath
    }

    $musicDir = Join-Path $targetDir "music"
    New-Item -ItemType Directory -Force -Path $musicDir | Out-Null

    $logoSrc = Join-Path $PayloadDir "logo.png"
    if (Test-Path $logoSrc) { Copy-Item $logoSrc (Join-Path $targetDir "logo.png") -Force }

    foreach ($cfg in @("radio.ini", "playlist.json", "youtube.txt")) {
        $src = Join-Path $ConfigDir $cfg
        if (Test-Path $src) {
            $dest = Join-Path $targetDir $cfg
            if ((Test-Path $dest) -and ($cfg -eq "radio.ini")) { Copy-Item $dest "$dest.bak" -Force }
            Copy-Item $src $dest -Force
        }
    }

    $musicSrc = Join-Path $PayloadDir "music"
    if (Test-Path $musicSrc) {
        Copy-Item "$musicSrc\*" $musicDir -Recurse -Force -ErrorAction SilentlyContinue
    }

    $luaSrc = Join-Path $PluginDir "gta6_covenant_radio.lua"
    if (Test-Path $luaSrc) {
        $scriptsDir = Join-Path $foundDir "scripts"
        New-Item -ItemType Directory -Force -Path $scriptsDir | Out-Null
        Copy-Item $luaSrc (Join-Path $scriptsDir "gta6_covenant_radio.lua") -Force
    }

    if (-not $Silent) { Write-Host "[OK] Covenant installed to $($port.name): $targetDir" -ForegroundColor Yellow }
    $installed++
}

if (-not $Silent) {
    Write-Host ""
    Write-Host "Done. Installed to $installed port(s)." -ForegroundColor Green
}
