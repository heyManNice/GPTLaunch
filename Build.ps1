[CmdletBinding()]
param([string] $Dotnet = 'dotnet')
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    & $Dotnet restore .\tests --locked-mode
    if ($LASTEXITCODE) { throw 'Restore failed' }
    & $Dotnet build .\tests -c Release --no-restore
    if ($LASTEXITCODE) { throw 'Compilation failed' }
    & '.\tests\bin\Release\net48\GPTLaunch.Tests.exe' (Join-Path $PSScriptRoot 'previews')
    if ($LASTEXITCODE) { throw 'Tests failed' }
    $null = New-Item -Path '.\dist' -ItemType Directory -Force
    Copy-Item -LiteralPath '.\src\bin\Release\net48\GPTLaunch.exe' -Destination '.\dist\GPTLaunch.exe' -Force
    Copy-Item -Path '.\tools\*.cmd', '.\tools\*.txt' -Destination '.\dist' -Force
    Get-Item -LiteralPath '.\dist\GPTLaunch.exe' | Select-Object FullName,Length
} finally { Pop-Location }
