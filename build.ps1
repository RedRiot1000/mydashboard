# Compile MyDashboard.exe (WPF) avec le compilateur C# fourni avec Windows (.NET Framework 4.x)
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$dist = Join-Path $here 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null

# Si le logiciel est ouvert, Windows interdit de l'écraser mais autorise de le renommer
$exe = "$dist\MyDashboard.exe"
if (Test-Path $exe) {
    Remove-Item "$exe.old" -ErrorAction SilentlyContinue
    if (-not (Test-Path "$exe.old")) { Move-Item $exe "$exe.old" }
}

# Tous les .cs de src\ et de ses sous-dossiers (un sous-dossier par module)
$src = Get-ChildItem (Join-Path $here 'src') -Filter *.cs -Recurse | ForEach-Object { $_.FullName }
# Chaque .xaml devient une ressource « MyDashboard.<nom>.xaml »
$res = Get-ChildItem (Join-Path $here 'src') -Filter *.xaml -Recurse | ForEach-Object { "/resource:$($_.FullName),MyDashboard.$($_.Name)" }
# L'historique des mises à jour est affiché dans le logiciel
$res += "/resource:$(Join-Path $here 'NOUVEAUTES.md'),MyDashboard.NOUVEAUTES.md"
# Extension navigateur du Coffre-fort, recopiée par MyDashboard dans %LOCALAPPDATA%\MyDashboard\Coffre\extension
$extDir = Join-Path $here 'src\Coffre\extension'
$res += Get-ChildItem $extDir -File -Recurse | ForEach-Object { "/resource:$($_.FullName),MyDashboard.coffre-ext/" + $_.FullName.Substring($extDir.Length + 1).Replace([char]92, [char]47) }
# LibreHardwareMonitor (capteurs de Mon PC) et l'installeur du pilote PawnIO, rangés dans l'exe
$lib = Join-Path $here 'lib'
$res += Get-ChildItem $lib -File | Where-Object { $_.Extension -in '.dll', '.exe' } | ForEach-Object { "/resource:$($_.FullName),MyDashboard.lib.$($_.Name)" }

$cscArgs = @('/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/codepage:65001',
    "/out:$exe", "/win32manifest:$here\src\app.manifest", "/win32icon:$here\src\app.ico") + $res + @(
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Xml.dll', '/r:System.Xml.Linq.dll', '/r:System.Xaml.dll', '/r:System.Web.Extensions.dll',
    '/r:Microsoft.CSharp.dll', '/r:System.Drawing.dll', '/r:System.Net.dll', '/r:System.IO.Compression.dll', '/r:System.IO.Compression.FileSystem.dll', '/r:Microsoft.VisualBasic.dll', '/r:System.Management.dll', '/r:System.Security.dll', '/r:System.Windows.Forms.dll',
    "/r:$fw\WPF\UIAutomationClient.dll", "/r:$fw\WPF\UIAutomationTypes.dll",
    "/r:$fw\WPF\WindowsBase.dll", "/r:$fw\WPF\PresentationCore.dll", "/r:$fw\WPF\PresentationFramework.dll", "/r:$lib\LibreHardwareMonitorLib.dll")

& "$fw\csc.exe" @cscArgs @src
if ($LASTEXITCODE -ne 0) { throw "Compilation impossible" }

Copy-Item (Join-Path $here 'LISEZ-MOI.txt') $dist -Force
$zip = Join-Path $here 'MyDashboard.zip'
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path $exe, "$dist\LISEZ-MOI.txt" -DestinationPath $zip
Write-Host "OK : $exe et $zip"
