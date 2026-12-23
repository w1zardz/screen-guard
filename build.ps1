param(
    [string]$OutDir = (Join-Path $PSScriptRoot "dist")
)

$ErrorActionPreference = "Stop"

$src = Join-Path $PSScriptRoot "src\ScreenGuard.cs"
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    throw "csc.exe not found at $csc (.NET Framework 4.x required)."
}

New-Item -ItemType Directory -Path $OutDir -Force | Out-Null
$outExe = Join-Path $OutDir "ScreenGuard.exe"

& $csc /nologo /target:winexe /optimize+ /platform:x64 /out:$outExe /r:System.Windows.Forms.dll /r:System.Drawing.dll $src
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

$size = (Get-Item $outExe).Length
Write-Host "Built $outExe ($size bytes)"
