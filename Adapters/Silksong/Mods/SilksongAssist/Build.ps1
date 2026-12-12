[CmdletBinding()]
param(
    [string]$GameDir,
    [switch]$Install
)
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($GameDir)) { throw 'Pass -GameDir with the folder that contains Hollow Knight Silksong.exe.' }
$managed = Join-Path $GameDir 'Hollow Knight Silksong_Data\Managed'
$core = Join-Path $GameDir 'BepInEx\core'
$sdk = dotnet --list-sdks | Where-Object { $_ -match '^\d+\.' } | Select-Object -Last 1
if (!$sdk -or $sdk -notmatch '^(\S+) \[(.+)\]') { throw 'Install a .NET SDK first.' }
$compiler = Join-Path $Matches[2] ($Matches[1] + '\Roslyn\bincore\csc.dll')
$refs = @('mscorlib','netstandard','System','System.Core','Assembly-CSharp','Assembly-CSharp-firstpass',
    'UnityEngine','UnityEngine.CoreModule','UnityEngine.InputLegacyModule','UnityEngine.IMGUIModule',
    'UnityEngine.TextRenderingModule','UnityEngine.Physics2DModule','UnityEngine.ScreenCaptureModule',
    'UnityEngine.ImageConversionModule','Unity.Addressables','Unity.ResourceManager','PlayMaker',
    'Unity.InputSystem','TeamCherry.SharedUtils','TeamCherry.TK2D','UnityEngine.UI') |
    ForEach-Object { Join-Path $managed ($_ + '.dll') }
$refs += @((Join-Path $core 'BepInEx.dll'),(Join-Path $core '0Harmony.dll'))
foreach ($ref in $refs) {
    if (!(Test-Path -LiteralPath $ref -PathType Leaf)) { throw "Reference missing $ref" }
}
$sources = @(Get-ChildItem -LiteralPath "$PSScriptRoot\src" -Filter '*.cs' -File | Sort-Object Name | ForEach-Object FullName)
$dest = Join-Path $PSScriptRoot 'dist'
[void][IO.Directory]::CreateDirectory($dest)
$dll = Join-Path $dest 'SilksongAssist.dll'
$arguments = @('/noconfig','/nostdlib+','/target:library','/optimize+','/nologo','/deterministic+','/langversion:latest','/utf8output',("/out:" + $dll))
$arguments += @($refs | ForEach-Object { '/reference:' + $_ })
& dotnet $compiler @arguments @sources
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
(Get-FileHash -LiteralPath $dll).Hash | Set-Content -LiteralPath ([IO.Path]::ChangeExtension($dll,'sha256')) -Encoding ascii
Write-Output "Built $dll"
if ($Install) {
    if (Get-Process -Name 'Hollow Knight Silksong' -ErrorAction SilentlyContinue) { throw 'Close the game before installing.' }
    $plugins = Join-Path $GameDir 'BepInEx\plugins\SilksongAssist'
    [void][IO.Directory]::CreateDirectory($plugins)
    Copy-Item -LiteralPath $dll -Destination $plugins -Force
    Write-Output "Installed in $plugins"
}
