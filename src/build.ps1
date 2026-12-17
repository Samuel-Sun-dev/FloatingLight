param([switch]$Test)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$metadata = Get-ChildItem -Path "${env:ProgramFiles(x86)}\Windows Kits\10\UnionMetadata\10.*\Windows.winmd" |
    Sort-Object { [version]$_.Directory.Name } -Descending | Select-Object -First 1
if (!$metadata) { throw 'Windows 10/11 SDK metadata required to compile.' }
$argsCommon = @('/nologo', '/optimize+', '/codepage:65001', '/platform:anycpu',
    "/r:$($metadata.FullName)", '/r:System.Runtime.dll', '/r:System.Runtime.WindowsRuntime.dll',
    '/r:System.Runtime.InteropServices.WindowsRuntime.dll','/r:System.Numerics.Vectors.dll','/r:System.Numerics.dll',
    '/win32manifest:app.manifest', '/r:System.Xaml.dll', '/r:System.Windows.Forms.dll',
    '/r:System.Web.Extensions.dll', '/r:System.Drawing.dll')
foreach ($lib in 'PresentationCore','PresentationFramework','WindowsBase') {
    $argsCommon += "/r:$framework\WPF\$lib.dll"
}
foreach ($resource in Get-ChildItem -Filter '*.xaml') {
    $argsCommon += "/resource:$($resource.Name),$($resource.Name)"
}
$sources = (Get-ChildItem -Filter '*.cs').Name
if ($Test) {
    & $compiler @argsCommon /target:exe /main:TickerGlass.Checks /out:..\tests\Checks.exe @sources ..\tests\Checks.cs
} else {
    $file = -join ([char[]](0x6D6E,0x5149,0x884C,0x60C5))
    & $compiler @argsCommon /target:winexe "/out:..\$file.exe" /win32icon:Ticker.ico @sources
}
if ($LASTEXITCODE) { throw 'Compilation failed.' }
