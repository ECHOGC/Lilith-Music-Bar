[CmdletBinding()]
param([switch]$TestBuild)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (-not [Environment]::Is64BitProcess -or [Environment]::OSVersion.Platform -ne 'Win32NT') {
    throw 'Open a 64-bit PowerShell on Windows 11 x64.'
}

# Use Windows components only. No NuGet restore or SDK download.
$runtime = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $runtime 'csc.exe'
$metadata = Join-Path $env:SystemRoot 'System32\WinMetadata'
$assemblies = @(
    'System', 'System.Core', 'System.Runtime', 'System.Runtime.InteropServices',
    'System.Threading.Tasks', 'System.Collections', 'System.Xaml', 'System.Numerics', 'System.Numerics.Vectors',
    'System.Web.Extensions', 'System.Net.Http', 'System.Xml', 'System.Drawing',
    'System.Runtime.WindowsRuntime', 'System.Runtime.InteropServices.WindowsRuntime',
    'WPF\WindowsBase', 'WPF\PresentationCore', 'WPF\PresentationFramework',
    'WPF\UIAutomationClient', 'WPF\UIAutomationTypes', 'WPF\UIAutomationProvider'
)
$components = @('Foundation', 'Media', 'Storage', 'System', 'Graphics',
                'ApplicationModel', 'Devices', 'UI', 'Networking')
$sources = @('App', 'Bar', 'Brand', 'Dock', 'Fly', 'Lyrics', 'Player', 'Ribbon',
             'Surfaces', 'Theme', 'Placement', 'Taskbar', 'ClearControls', 'Backdrop', 'LyricView',
             'LyricWindow', 'ActionSurface', 'Seek')
$references = @($assemblies | ForEach-Object { Join-Path $runtime "$_.dll" })
$references += @($components | ForEach-Object { Join-Path $metadata "Windows.$_.winmd" })
$files = @($sources | ForEach-Object { Join-Path $PSScriptRoot "$_.cs" })
$manifest = Join-Path $PSScriptRoot 'app.manifest'
$icon = Join-Path $PSScriptRoot 'app.ico'
foreach ($file in (@($compiler, $manifest) + $references + $files)) {
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing file $file" }
}
$flags = @('/nologo', '/codepage:65001', '/optimize+', '/debug-', '/langversion:5',
           '/platform:x64', '/target:winexe', '/utf8output', "/win32manifest:$manifest")
$flags += @($references | ForEach-Object { "/r:$_" })
if ($TestBuild) {
    $flags += '/define:QA'
    $out = Join-Path $PSScriptRoot 'bin\Checks\LilithMusicBar.Checks.exe'
} else {
    if (-not (Test-Path -LiteralPath $icon -PathType Leaf)) { throw 'Missing app.ico' }
    $flags += "/win32icon:$icon"
    $out = Join-Path $PSScriptRoot 'bin\Release\LilithMusicBar.exe'
}
[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($out))
& $compiler @flags "/out:$out" @files
if ($LASTEXITCODE -ne 0) { throw 'C# compilation failed.' }
Write-Output "Built $out"
