#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Tag,
    [switch] $NotesOnly
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

# Stable versions and optional alpha/beta/rc builds. The numeric part must fit
# the four-component Windows file version, which reserves 65535.
$number = '(?:0|[1-9][0-9]{0,4})'
if ($Tag -cnotmatch ("\Av(?<core>$number\.$number\.$number)(?:-(?:alpha|beta|rc)(?:\.$number)?)?\z")) {
    throw "Invalid release tag '$Tag'. Expected v1.2.3 or v1.2.3-rc.1."
}
$core = $Matches.core
if ($core.Split('.') | Where-Object { [int]$_ -ge 65535 }) { throw "Version too large: $core" }
$version = $Tag.Substring(1)

$changelog = Get-Content -LiteralPath (Join-Path $root 'CHANGELOG.md') -Raw -Encoding utf8
$heading = '(?m)^##[ \t]+\[' + [regex]::Escape($version) + '\](?:[ \t]+-[ \t]+[0-9]{4}-[0-9]{2}-[0-9]{2})?[ \t]*\r?$'
$sections = [regex]::Matches($changelog, $heading)
if ($sections.Count -ne 1) {
    throw "CHANGELOG.md must contain exactly one '## [$version]' heading. Found $($sections.Count)."
}
$rest = $changelog.Substring($sections[0].Index + $sections[0].Length)
$notes = ($rest -csplit '(?m)^##[ \t]+', 2)[0].Trim()
if (-not ($notes -replace '(?s)<!--.*?-->', '').Trim()) { throw "Empty release notes for $Tag." }
if ($NotesOnly) { return $notes }

& (Join-Path $root 'Build.ps1') -Version $version
$dist = Join-Path $root 'dist'
$exe = Get-Item -LiteralPath (Join-Path $dist 'GPTLaunch.exe')
if ($exe.VersionInfo.FileVersion -ne "$core.0") {
    throw "Expected EXE version $core.0, got $($exe.VersionInfo.FileVersion)."
}
$zip = Join-Path $dist "GPTLaunch-$Tag-win-x64.zip"
$files = @($exe.FullName, (Join-Path $dist '使用与测试.txt'), (Join-Path $dist '检查实际连接.cmd'))
Compress-Archive -LiteralPath $files -DestinationPath $zip -Force
Set-Content -LiteralPath (Join-Path $dist 'ReleaseNotes.md') -Value $notes -Encoding utf8NoBOM
$checksums = foreach ($asset in @($exe.FullName, $zip)) {
    $hash = (Get-FileHash -LiteralPath $asset -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $([IO.Path]::GetFileName($asset))"
}
Set-Content -LiteralPath (Join-Path $dist 'SHA256SUMS.txt') -Value $checksums -Encoding ascii
