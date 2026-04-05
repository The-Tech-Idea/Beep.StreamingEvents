#Requires -Version 5.1
<#
.SYNOPSIS
    Install beep-stream on Windows.

.DESCRIPTION
    Downloads the latest (or a specified) beep-stream release from GitHub and
    installs it to $Destination (default: %ProgramFiles%\BeepStream).

.PARAMETER Version
    The release version to install, e.g. "1.2.3".  Defaults to "latest".

.PARAMETER Destination
    Installation directory.  Default: C:\Program Files\BeepStream

.EXAMPLE
    # Install latest
    irm https://raw.githubusercontent.com/The-Tech-Idea/Beep.StreamingEvents/main/scripts/install.ps1 | iex

    # Install specific version
    .\install.ps1 -Version 1.2.3
#>
param(
    [string]$Version     = 'latest',
    [string]$Destination = (Join-Path $env:ProgramFiles 'BeepStream')
)

$ErrorActionPreference = 'Stop'

$Repo = 'The-Tech-Idea/Beep.StreamingEvents'
$RID  = 'win-x64'

# ── Resolve latest version ────────────────────────────────────────────────────
if ($Version -eq 'latest') {
    $ApiUrl  = "https://api.github.com/repos/$Repo/releases/latest"
    $Release = Invoke-RestMethod -Uri $ApiUrl -UseBasicParsing
    $Version = $Release.tag_name -replace '^v', ''
    if (-not $Version) {
        Write-Error "Could not determine latest version from GitHub API."
        exit 1
    }
}

$Archive    = "beep-stream-${Version}-${RID}.zip"
$DownloadUrl = "https://github.com/$Repo/releases/download/v${Version}/${Archive}"
$TempFile   = Join-Path $env:TEMP $Archive

Write-Host "Installing beep-stream $Version for $RID..."
Write-Host "  Download URL: $DownloadUrl"

# ── Download ──────────────────────────────────────────────────────────────────
Write-Host "  Downloading..."
Invoke-WebRequest -Uri $DownloadUrl -OutFile $TempFile -UseBasicParsing

# ── Install ───────────────────────────────────────────────────────────────────
Write-Host "  Extracting to $Destination..."
if (-not (Test-Path $Destination)) {
    New-Item -ItemType Directory -Path $Destination -Force | Out-Null
}
Expand-Archive -Path $TempFile -DestinationPath $Destination -Force
Remove-Item $TempFile -Force

# ── Add to PATH (machine-level, requires elevation) ───────────────────────────
$MachinePath = [System.Environment]::GetEnvironmentVariable('PATH', 'Machine')
if ($MachinePath -notlike "*$Destination*") {
    try {
        [System.Environment]::SetEnvironmentVariable(
            'PATH',
            "$MachinePath;$Destination",
            'Machine'
        )
        Write-Host "  Added '$Destination' to system PATH."
    }
    catch {
        Write-Warning "Could not update system PATH (requires administrator)."
        Write-Warning "Add '$Destination' to your PATH manually."
    }
}

Write-Host ""
Write-Host "✓ beep-stream $Version installed to $Destination"
Write-Host "  Restart your shell and run: beep-stream --version"
