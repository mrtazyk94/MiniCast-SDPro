[CmdletBinding()]
param([switch]$Test)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root 'out'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$csc = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $csc)) { $csc = Join-Path $env:SystemRoot 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (!(Test-Path -LiteralPath $csc)) { throw 'Windows .NET Framework 4.x compiler required.' }
$flags = @('/nologo','/langversion:5','/codepage:65001','/optimize+','/r:System.Management.dll',
           '/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Web.Extensions.dll','/r:System.Security.dll')
Push-Location -LiteralPath (Join-Path $root 'Windows')
try {
    $src = @(Get-ChildItem -File -Filter *.cs | Where-Object { $_.Name -notin @('Launcher.cs','Stock.cs') } |
        Sort-Object Name | ForEach-Object { $_.Name })
    & $csc @flags /target:winexe /main:Live "/out:$out\MiniCastLive.exe" @src
    if ($LASTEXITCODE) { throw 'Could not compile MiniCast Live' }
    Write-Output (Join-Path $out 'MiniCastLive.exe')
    if ($Test) {
        foreach ($suite in Get-ChildItem -LiteralPath Tests -File -Filter *.cs | Sort-Object Name) {
            $name=$suite.BaseName
            $app=Join-Path $out ($name+'.exe')
            & $csc @flags /target:exe "/main:$name" "/out:$app" @src $suite.FullName
            if ($LASTEXITCODE) { throw "Could not build $name" }
            & $app
            if ($LASTEXITCODE) { throw "Failed $name" }
        }
        & $csc @flags /target:exe "/out:$out\MiniCastStudio.exe" Launcher.cs Stock.cs Metrics.cs GpuThermal.cs CoreTempReader.cs SsdTempReader.cs
        if ($LASTEXITCODE) { throw 'Legacy studio failed to compile' }
    }
} finally {
    Pop-Location
}
