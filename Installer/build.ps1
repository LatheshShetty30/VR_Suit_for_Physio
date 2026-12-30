<#
.SYNOPSIS
Builds the PhysioVR Windows app and its installer (Installer\Output\PhysioVR-Setup-<version>.exe).
.PARAMETER SkipUnity
Packages the app that is already in Builds\Windows instead of building it again.
.EXAMPLE
powershell -ExecutionPolicy Bypass -File Installer\build.ps1
#>
[CmdletBinding()]
param(
    [string]$UnityPath = 'C:\Program Files\Unity\Hub\Editor\6000.7.0f1\Editor\Unity.exe',
    [switch]$SkipUnity,
    # Empty: use the app's own version from the Unity project.
    [ValidatePattern('^$|^\d+\.\d+\.\d+$')]
    [string]$Version = ''
)
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$app = Join-Path $root 'Builds\Windows\PhysioVR.exe'

# Find ISCC first, so a missing Inno Setup does not cost a full Unity build.
$iscc = @("$env:LOCALAPPDATA\Programs", ${env:ProgramFiles(x86)}, $env:ProgramFiles) |
    Where-Object { $_ } |
    ForEach-Object { Join-Path $_ 'Inno Setup 6\ISCC.exe' } |
    Where-Object { Test-Path -LiteralPath $_ } |
    Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 was not found. Install it from https://jrsoftware.org/isdl.php' }

if (-not $SkipUnity) {
    if (-not (Test-Path -LiteralPath $UnityPath)) { throw "Unity was not found at $UnityPath. Use -UnityPath." }
    $log = Join-Path $root 'Logs\installer-build.log'
    New-Item -ItemType Directory -Force (Split-Path -Parent $log) | Out-Null
    Write-Host "Building the app with Unity. Log: $log"
    $unityArgs = '-batchmode -quit -projectPath "{0}" -executeMethod PhysioVR.EditorTools.ProjectSetup.Build -logFile "{1}"' -f $root, $log
    $unity = Start-Process -FilePath $UnityPath -ArgumentList $unityArgs -PassThru
    # Not Start-Process -Wait: that also waits for helper processes Unity leaves running.
    # Reading Handle keeps ExitCode available in Windows PowerShell 5.1.
    $null = $unity.Handle
    $unity.WaitForExit()
    if ($unity.ExitCode -ne 0) { throw "Unity failed with exit code $($unity.ExitCode). See $log" }
}
if (-not (Test-Path -LiteralPath $app)) { throw "$app was not found. Run without -SkipUnity to build it." }

if (-not $Version) {
    $settings = Join-Path $root 'ProjectSettings\ProjectSettings.asset'
    $line = Select-String -LiteralPath $settings -Pattern '^\s*bundleVersion:\s*(\d+\.\d+\.\d+)\s*$' | Select-Object -First 1
    if (-not $line) { throw "No x.y.z bundleVersion in $settings. Run Configure, or pass -Version." }
    $Version = $line.Matches[0].Groups[1].Value
}

& $iscc /Qp "/DAppVersion=$Version" (Join-Path $PSScriptRoot 'PhysioVR.iss')
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed with exit code $LASTEXITCODE." }

$setup = Join-Path $PSScriptRoot "Output\PhysioVR-Setup-$Version.exe"
if (-not (Test-Path -LiteralPath $setup)) { throw "$setup was not created." }
Write-Host "Installer: $setup"
