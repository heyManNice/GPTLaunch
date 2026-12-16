[CmdletBinding()]
param([string] $Dotnet = 'dotnet', [string] $Version)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    & $Dotnet restore .\tests --locked-mode
    if ($LASTEXITCODE) { throw 'Restore failed' }
    $properties = @()
    if ($Version) {
        # Stamp the tag into the binary and its Win32 manifest without editing tracked files.
        $manifest = [xml](Get-Content -LiteralPath '.\src\app.manifest' -Raw)
        $manifest.assembly.assemblyIdentity.version = $Version.Split('-')[0] + '.0'
        $generated = Join-Path $PSScriptRoot 'src\obj\GPTLaunch.release.manifest'
        $manifest.Save($generated)
        $properties = @("-p:Version=$Version", "-p:GPTLaunchManifest=$generated")
    }
    & $Dotnet build .\tests -c Release --no-restore @properties
    if ($LASTEXITCODE) { throw 'Compilation failed' }
    & '.\tests\bin\Release\net48\GPTLaunch.Tests.exe' (Join-Path $PSScriptRoot 'previews')
    if ($LASTEXITCODE) { throw 'Tests failed' }
    $null = New-Item -Path '.\dist' -ItemType Directory -Force
    Copy-Item -LiteralPath '.\src\bin\Release\net48\GPTLaunch.exe' -Destination '.\dist\GPTLaunch.exe' -Force
    Copy-Item -Path '.\tools\*.cmd', '.\tools\*.txt' -Destination '.\dist' -Force
    Get-Item -LiteralPath '.\dist\GPTLaunch.exe' | Select-Object FullName,Length
} finally { Pop-Location }
