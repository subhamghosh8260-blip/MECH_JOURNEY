$ErrorActionPreference = "Stop"
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    throw "C# compiler not found at $csc"
}

$binDir = Join-Path $PSScriptRoot "bin"
New-Item -ItemType Directory -Force -Path $binDir | Out-Null
$outExe = Join-Path $binDir "MechJourneyRun.exe"

& $csc /nologo /target:exe /optimize+ `
    /out:$outExe `
    /reference:System.Web.Extensions.dll `
    (Join-Path $PSScriptRoot "server\Security.cs") `
    (Join-Path $PSScriptRoot "server\Database.cs") `
    (Join-Path $PSScriptRoot "server\MultipartParser.cs") `
    (Join-Path $PSScriptRoot "server\CallManager.cs") `
    (Join-Path $PSScriptRoot "server\MiniHttp.cs") `
    (Join-Path $PSScriptRoot "server\Handlers.cs") `
    (Join-Path $PSScriptRoot "server\Program.cs")

if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

Write-Host "Build succeeded: $outExe"
