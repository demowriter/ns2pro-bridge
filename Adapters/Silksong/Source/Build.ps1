param([string]$Game,[switch]$Install)
$ErrorActionPreference='Stop'
if([string]::IsNullOrWhiteSpace($Game)){throw 'Pass -Game with the folder that contains Hollow Knight Silksong.exe.'}
$sdk=dotnet --list-sdks | Where-Object { $_ -match '^\d+\.' } | Select-Object -Last 1
if ($sdk -notmatch '^(\S+) \[(.+)\]') {throw 'Requires .NET SDK'}
$csc=Join-Path $Matches[2] "$($Matches[1])\Roslyn\bincore\csc.dll"
$managed=Join-Path $Game 'Hollow Knight Silksong_Data\Managed'
$dll=Join-Path $PSScriptRoot '..\Plugin\NS2ProSilksong.dll'
$refs=@('mscorlib','netstandard','System','System.Core','UnityEngine','UnityEngine.CoreModule','Assembly-CSharp-firstpass','Assembly-CSharp','UnityEngine.InputLegacyModule','Unity.InputSystem','UnityEngine.UI','PlayMaker') | ForEach-Object {Join-Path $managed "$_.dll"}
$refs+=Join-Path $Game 'BepInEx\core\BepInEx.dll'
$params=@('/nologo','/noconfig','/nostdlib+','/target:library','/optimize+','/langversion:latest','/deterministic+',"/out:$dll")
$params+=@($refs | ForEach-Object {"/reference:$_"})
& dotnet $csc @params (Join-Path $PSScriptRoot 'NS2ProSilksong.cs')
if ($LASTEXITCODE -ne 0){throw 'Build failed'}
(Get-FileHash -LiteralPath $dll).Hash | Set-Content -LiteralPath ([IO.Path]::ChangeExtension($dll,'sha256')) -Encoding ascii
if($Install){
 if(Get-Process -Name 'Hollow Knight Silksong' -ErrorAction SilentlyContinue){throw 'Close game before installing'}
 $dir=Join-Path $Game 'BepInEx\plugins\NS2ProSilksong'
 [void][System.IO.Directory]::CreateDirectory($dir)
 Copy-Item -LiteralPath $dll -Destination $dir -Force
}
