<#
.SYNOPSIS
    Installs (or removes) the Robot Control add-in manifest so RobotStudio loads it at startup.

.DESCRIPTION
    Writes RobotStudio_ReleaseBTM.rsaddin into RobotStudio's add-in folder, pointing at this
    repository's bin\<Configuration> folder. Run it from an *Administrator* PowerShell, because the
    default add-in folder is under "Program Files (x86)".

.EXAMPLE
    .\tools\Install-Addin.ps1                  # Debug build (bin\Debug)
    .\tools\Install-Addin.ps1 -Configuration Release
    .\tools\Install-Addin.ps1 -Uninstall
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Debug',

    # RobotStudio's shared add-in folder (C:\Program Files (x86)\Common Files\ABB\RobotStudio\Addins).
    [string] $AddinsFolder = (Join-Path ${env:CommonProgramFiles(x86)} 'ABB\RobotStudio\Addins'),

    [switch] $Uninstall
)

$ErrorActionPreference = 'Stop'
$manifestName = 'RobotStudio_ReleaseBTM.rsaddin'
$target = Join-Path $AddinsFolder $manifestName

if ($Uninstall) {
    if (Test-Path $target) { Remove-Item $target; "Removed $target" } else { "Nothing to remove: $target" }
    return
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$binFolder = Join-Path $repoRoot "bin\$Configuration"
$dll = Join-Path $binFolder 'RobotStudio_ReleaseBTM.dll'
if (-not (Test-Path $dll)) {
    Write-Warning "Build output not found: $dll. Build the project first (see docs/SETUP.md). The manifest is written anyway."
}

$manifest = @"
<?xml version="1.0" encoding="utf-8" ?>
<RobotStudioAddIn xmlns="urn:abb-robotics-robotstudio-addin"
                  xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"
                  autoLoad="true">
  <ApplicationId>com.mycompany.RobotStudio_ReleaseBTM</ApplicationId>
  <AddInType>General</AddInType>
  <Assembly>
    <FileName>RobotStudio_ReleaseBTM.dll</FileName>
    <Path>$binFolder</Path>
  </Assembly>
  <MinimumHostVersion>25.1</MinimumHostVersion>
  <Dependencies>Station</Dependencies>
  <Platform>Any</Platform>
</RobotStudioAddIn>
"@

try {
    New-Item -ItemType Directory -Force -Path $AddinsFolder | Out-Null
    Set-Content -Path $target -Value $manifest -Encoding UTF8
} catch [System.UnauthorizedAccessException] {
    throw "Access denied writing to '$AddinsFolder'. Re-run this script from an Administrator PowerShell."
}

"Installed: $target"
"  -> loads: $dll"
"Restart RobotStudio to load the add-in (a 'Robot Control' tab appears)."
