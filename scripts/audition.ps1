$ErrorActionPreference = 'Stop'
$env:COMPOSE_PROGRESS = 'quiet'
Push-Location (Join-Path $PSScriptRoot '..')
try {
    $folder = (New-Item -ItemType Directory -Force -Path '.tools\auditions').FullName
    docker compose build sodor-sim
    if ($LASTEXITCODE) { throw 'Build failed' }
    docker compose run --rm --no-deps -v "${folder}:/auditions" sodor-sim --audition /auditions
    if ($LASTEXITCODE) { throw 'Audition incomplete' }
} finally { Pop-Location }
