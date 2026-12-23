<#
.SYNOPSIS
  Starts the Sodor 3D viewer, by default connected to the local Docker simulation server.

.DESCRIPTION
  Remote mode (default):
    1. docker compose up -d for the sodor-sim server (builds the image if missing or with -Rebuild)
    2. waits for http://localhost:8080/healthz
    3. builds the Godot C# viewer
    4. imports the Godot project on first run
    5. launches Godot with --server <url>
  Standalone mode runs the viewer with its embedded simulation and skips Docker.

.EXAMPLE
  .\scripts\start-viewer.ps1
.EXAMPLE
  .\scripts\start-viewer.ps1 -Mode Standalone
.EXAMPLE
  .\scripts\start-viewer.ps1 -Rebuild -Fullscreen
#>
[CmdletBinding()]
param(
    [ValidateSet('Remote', 'Standalone')]
    [string]$Mode = 'Remote',
    [int]$Port = 8080,
    [string]$Server,
    [string]$HealthUrl,
    [string]$GodotPath = $env:SODOR_GODOT,
    [switch]$Rebuild,
    [switch]$NoBuild,
    [switch]$Fullscreen,
    [ValidateSet('classic','plain')][string]$Look,
    [string]$Record,
    [ValidateRange(1,180)][int]$RecordSeconds = 20,
    [string]$TestPauseCapture,
    [int]$HealthTimeoutSeconds = 120
)

$ErrorActionPreference = 'Stop'
$env:COMPOSE_PROGRESS = 'quiet'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$godotProject = Join-Path $repo 'godot'
if (-not $Server) { $Server = "ws://localhost:$Port/ws" }
if (-not $HealthUrl) { $HealthUrl = "http://localhost:$Port/healthz" }

function Step([string]$message) { Write-Host "==> $message" -ForegroundColor Cyan }

# Toolchain folder: SODOR_TOOLS, then the repo's .tools, then %USERPROFILE%\.sodor-tools.
$tools = @($env:SODOR_TOOLS, (Join-Path $repo '.tools'), (Join-Path $env:USERPROFILE '.sodor-tools')) |
    Where-Object { $_ -and (Test-Path (Join-Path $_ 'sdk10\dotnet.exe')) } | Select-Object -First 1
if (-not $tools) {
    $tools = @($env:SODOR_TOOLS, (Join-Path $repo '.tools'), (Join-Path $env:USERPROFILE '.sodor-tools')) |
        Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
}

# .NET 10 SDK: Godot 4.8 .NET needs it both to build and to host C# at runtime.
if ($tools -and (Test-Path (Join-Path $tools 'sdk10\dotnet.exe'))) {
    $localSdk = Join-Path $tools 'sdk10'
    $env:DOTNET_ROOT = $localSdk
    $env:PATH = "$localSdk;$env:PATH"
}
$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnet) { throw 'dotnet not found. Install the .NET 10 SDK or place it in .tools\sdk10.' }
$sdks = & $dotnet.Source --list-sdks
if (-not ($sdks | Where-Object { $_ -match '^10\.' })) {
    throw "The .NET 10 SDK is required by Godot 4.8 .NET. Found: $($sdks -join ', ')"
}

# Godot 4.8 stable .NET (GUI executable, not the console wrapper).
if (-not $GodotPath) {
    $candidate = if ($tools) { Get-ChildItem (Join-Path $tools 'godot') -Recurse -Filter 'Godot_v4.8-stable_mono_win64.exe' -ErrorAction SilentlyContinue |
        Select-Object -First 1 }
    if ($candidate) { $GodotPath = $candidate.FullName }
    else {
        $cmd = Get-Command 'Godot_v4.8-stable_mono_win64.exe' -ErrorAction SilentlyContinue
        if ($cmd) { $GodotPath = $cmd.Source }
    }
}
if (-not $GodotPath -or -not (Test-Path $GodotPath)) {
    throw 'Godot 4.8 stable .NET not found. Put it under .tools\godot, add it to PATH, or pass -GodotPath / set SODOR_GODOT.'
}
$godotConsole = $GodotPath -replace '\.exe$', '_console.exe'
if (-not (Test-Path $godotConsole)) { $godotConsole = $GodotPath }

if ($Mode -eq 'Remote') {
    if (-not (Get-Command docker -ErrorAction SilentlyContinue)) { throw 'docker not found. Start Docker Desktop or use -Mode Standalone.' }
    docker info --format '{{.ServerVersion}}' *> $null
    if ($LASTEXITCODE -ne 0) { throw 'Docker engine is not running. Start Docker Desktop or use -Mode Standalone.' }

    Push-Location $repo
    try {
        Step "Starting the sodor-sim server on port $Port (docker compose)"
        $env:SODOR_PORT = "$Port"
        if ($Rebuild) { docker compose up -d --build } else { docker compose up -d }
        if ($LASTEXITCODE -ne 0) { throw 'docker compose up failed.' }
    }
    finally { Pop-Location }

    Step "Waiting for $HealthUrl"
    $deadline = (Get-Date).AddSeconds($HealthTimeoutSeconds)
    $healthy = $false
    while ((Get-Date) -lt $deadline) {
        try {
            $response = Invoke-WebRequest -Uri $HealthUrl -UseBasicParsing -TimeoutSec 3
            if ($response.StatusCode -eq 200) { $healthy = $true; break }
        }
        catch { }
        Start-Sleep -Seconds 2
    }
    if (-not $healthy) { throw "Server did not become healthy within $HealthTimeoutSeconds s. Check: docker compose logs sodor-sim" }
    Write-Host "    Server healthy. Dashboard: http://localhost:$Port"
}

if (-not $NoBuild) {
    Step 'Building the Godot C# viewer'
    & $dotnet.Source build (Join-Path $godotProject 'SodorPilot.csproj') -nologo -v:q
    if ($LASTEXITCODE -ne 0) { throw 'Viewer build failed.' }
}

if (-not (Test-Path (Join-Path $godotProject '.godot'))) {
    Step 'First run: importing the Godot project (headless)'
    & $godotConsole --headless --path $godotProject --editor --quit-after 180 | Out-Null
}

$godotArgs = @('--path', "`"$godotProject`"")
if ($Fullscreen) { $godotArgs += '--fullscreen' }
if ($Mode -eq 'Remote') {
    $godotArgs += @('--', '--server', $Server)
}
else {
    Remove-Item Env:SODOR_SERVER -ErrorAction SilentlyContinue
}
if ($Mode -eq 'Standalone' -and ($TestPauseCapture -or $Look -or $Record)) { $godotArgs += '--' }
if ($Look) { $godotArgs += @('--look', $Look) }
if ($Record) {
    $godotArgs += @('--record', "`"$Record`"", '--record-seconds', "$RecordSeconds", '--keep-viewing')
}
if ($TestPauseCapture) {
    $godotArgs += @('--test-pause', "`"$TestPauseCapture`"")
}

Step "Launching the 3D viewer ($Mode)"
$process = Start-Process -FilePath $GodotPath -ArgumentList $godotArgs -WorkingDirectory $repo -PassThru
Write-Host "    Viewer PID $($process.Id). Keys: P pause/resume, F1 free/help, F2 broadcast, F3 look, Tab vehicle, J duty, H details, Esc settings, F11 fullscreen."
if ($Mode -eq 'Remote') { Write-Host '    Stop the server later with: docker compose down' }
