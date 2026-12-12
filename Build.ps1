param([switch]$WithSilksong,[string]$Game)
$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
    if(Get-Process -Name NS2Pro,NS2Pro.USB -ErrorAction SilentlyContinue){throw 'Close NS2 Pro before rebuilding.'}
    if($WithSilksong){
        if([string]::IsNullOrWhiteSpace($Game)){throw 'Pass -Game with the folder that contains Hollow Knight Silksong.exe.'}
        & .\Adapters\Silksong\Source\Build.ps1 -Game $Game
        & .\Adapters\Silksong\Mods\SilksongAssist\Build.ps1 -GameDir $Game
    }
    dotnet run --project checks -c Release -p:NuGetAudit=false
    if($LASTEXITCODE -ne 0){throw 'Checks failed'}
    [void][IO.Directory]::CreateDirectory("$PSScriptRoot\runtime")
    Push-Location src\native
    try{
        go test ./...
        if($LASTEXITCODE -ne 0){throw 'USB checks failed'}
        go build -trimpath -ldflags "-s -w" -o ..\..\runtime\NS2Pro.USB.exe .
        if($LASTEXITCODE -ne 0){throw 'USB build failed'}
    }finally{Pop-Location}
    dotnet publish src -c Release -o build\release -p:NuGetAudit=false
    if($LASTEXITCODE -ne 0){throw 'Desktop build failed'}
    Copy-Item build\release\NS2Pro.exe . -Force
    if($WithSilksong){ Write-Output "Use the adapter list to install the plugins." }
}finally{Pop-Location}
