<#
.SYNOPSIS
    Installs (or removes) one of the robot add-ins so RobotStudio loads it at startup.

.DESCRIPTION
    Two add-ins live in this repository:
      ReleaseBTM   (v1) "Robot Control"      : Lock stops the robot, Release only allows motion again.
      PauseResume  (v2) "Robot Pause/Resume" : Lock pauses the robot where it is, Release continues the program.

    Only ONE should be installed at a time (both would react to Play / Lock). Installing one removes the
    other's manifest. The manifest is written to RobotStudio's add-in folder and points at this
    repository's bin\<Configuration> folder for that add-in.

    Run from an *Administrator* PowerShell, because the default add-in folder is under "Program Files (x86)".
    Close RobotStudio first and restart it afterwards.

.EXAMPLE
    .\tools\Install-Addin.ps1                          # v1 Lock/Release (default)
    .\tools\Install-Addin.ps1 -Addin PauseResume       # v2 Pause/Resume (removes v1)
    .\tools\Install-Addin.ps1 -Addin ReleaseBTM        # back to v1 (removes v2)
    .\tools\Install-Addin.ps1 -Uninstall               # remove both
#>
[CmdletBinding()]
param(
    [ValidateSet('ReleaseBTM', 'PauseResume')]
    [string] $Addin = 'ReleaseBTM',

    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Debug',

    # RobotStudio's shared add-in folder (C:\Program Files (x86)\Common Files\ABB\RobotStudio\Addins).
    [string] $AddinsFolder = (Join-Path ${env:CommonProgramFiles(x86)} 'ABB\RobotStudio\Addins'),

    [switch] $Uninstall
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot

$addins = @{
    ReleaseBTM  = @{ Name = 'RobotStudio_ReleaseBTM';  Folder = $repoRoot;                                    Title = 'v1 Robot Control (Lock / Release)' }
    PauseResume = @{ Name = 'RobotStudio_PauseResume'; Folder = (Join-Path $repoRoot 'RobotStudio_PauseResume'); Title = 'v2 Robot Pause/Resume' }
}

function Remove-Manifest([string] $key) {
    $path = Join-Path $AddinsFolder ($addins[$key].Name + '.rsaddin')
    if (Test-Path $path) {
        try { Remove-Item $path } catch [System.UnauthorizedAccessException] {
            throw "Access denied removing '$path'. Re-run this script from an Administrator PowerShell."
        }
        "Removed $($addins[$key].Title): $path"
    }
}

if ($Uninstall) {
    foreach ($key in $addins.Keys) { Remove-Manifest $key }
    "Done. Restart RobotStudio."
    return
}

$selected = $addins[$Addin]
$binFolder = Join-Path $selected.Folder "bin\$Configuration"
$dll = Join-Path $binFolder ($selected.Name + '.dll')
if (-not (Test-Path $dll)) {
    Write-Warning "Build output not found: $dll. Build the solution first (see docs/SETUP.md). The manifest is written anyway."
}

$manifest = @"
<?xml version="1.0" encoding="utf-8" ?>
<RobotStudioAddIn xmlns="urn:abb-robotics-robotstudio-addin"
                  xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"
                  autoLoad="true">
  <ApplicationId>com.mycompany.$($selected.Name)</ApplicationId>
  <AddInType>General</AddInType>
  <Assembly>
    <FileName>$($selected.Name).dll</FileName>
    <Path>$binFolder</Path>
  </Assembly>
  <MinimumHostVersion>25.1</MinimumHostVersion>
  <Dependencies>Station</Dependencies>
  <Platform>Any</Platform>
</RobotStudioAddIn>
"@

# Only one add-in at a time: remove the other one first.
foreach ($key in $addins.Keys) { if ($key -ne $Addin) { Remove-Manifest $key } }

$target = Join-Path $AddinsFolder ($selected.Name + '.rsaddin')
try {
    New-Item -ItemType Directory -Force -Path $AddinsFolder | Out-Null
    Set-Content -Path $target -Value $manifest -Encoding UTF8
} catch [System.UnauthorizedAccessException] {
    throw "Access denied writing to '$AddinsFolder'. Re-run this script from an Administrator PowerShell."
}

"Installed $($selected.Title): $target"
"  -> loads: $dll"
"Restart RobotStudio to load it."
