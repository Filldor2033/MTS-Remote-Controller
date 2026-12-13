# Windows PowerShell 5.1 or PowerShell 7 on 64-bit Windows.
[CmdletBinding()]
param([string]$WindowsMetadata)

$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
if (!(Test-Path -LiteralPath $csc)) { throw 'Install .NET Framework 4.8 (x64).' }

if (!$WindowsMetadata) {
    $kits = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows Kits\Installed Roots' -ErrorAction SilentlyContinue
    $sdk = if ($kits.KitsRoot10) { $kits.KitsRoot10 } else { Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10' }
    $WindowsMetadata = Get-ChildItem (Join-Path $sdk 'UnionMetadata\10.*\Windows.winmd') -File -ErrorAction SilentlyContinue |
        Sort-Object { [version]$_.Directory.Name } -Descending |
        Select-Object -First 1 -ExpandProperty FullName
}
if (!$WindowsMetadata -or !(Test-Path -LiteralPath $WindowsMetadata -PathType Leaf)) {
    throw 'Install the Windows 10/11 SDK or specify -WindowsMetadata <path to Windows.winmd>.'
}

$references = foreach ($assembly in 'System.Runtime','System.Collections','System.Threading.Tasks','System.Runtime.InteropServices.WindowsRuntime') {
    $dll = Join-Path $env:WINDIR "Microsoft.NET\assembly\GAC_MSIL\$assembly\v4.0_4.0.0.0__b03f5f7f11d50a3a\$assembly.dll"
    if (!(Test-Path -LiteralPath $dll)) { throw "Missing .NET Framework assembly: $assembly" }
    "/reference:$dll"
}
$references += "/reference:$WindowsMetadata", "/reference:$framework\System.Runtime.WindowsRuntime.dll"
$common = '/nologo','/target:winexe','/codepage:65001','/warnaserror+','/r:System.Windows.Forms.dll','/r:System.Drawing.dll'
Push-Location $PSScriptRoot
try {
    New-Item -ItemType Directory -Force -Path dist | Out-Null
    $sources = Get-ChildItem -Path src -Filter '*.cs' -File | Select-Object -ExpandProperty FullName
    & $csc @common @references /win32icon:src\MtsRemoteMapper.ico /win32manifest:src\MtsRemoteMapper.manifest '/out:dist\MTS Remote Controller.exe' @sources
    if ($LASTEXITCODE) { throw 'Controller build failed.' }
    & $csc @common /out:dist\MtsRemoteTest.exe src\MtsRemoteInput.cs tools\MtsRemoteTest.cs
    if ($LASTEXITCODE) { throw 'Diagnostic tool build failed.' }
    Get-ChildItem dist -Filter '*.exe' | Select-Object Name, Length
}
finally { Pop-Location }

