<#
.SYNOPSIS
    编译 DeltaFilter。
.DESCRIPTION
    默认编译主程序 src\DeltaFilter.cs -> dist\DeltaFilter.exe。
    加 -Experimental 才编译已弃用的锐化实验 experimental\sharpen-engine -> dist\SharpenEngine.exe。
#>
param([switch]$Experimental)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    Write-Error "csc.exe not found at $csc (需要 .NET Framework 4.x)"
    exit 1
}

$outDir = Join-Path $root "dist"
if (-not (Test-Path $outDir)) { New-Item -ItemType Directory -Path $outDir | Out-Null }

if ($Experimental) {
    $srcDir = Join-Path $root "experimental\sharpen-engine"
    $sources = Get-ChildItem -Path "$srcDir\*.cs" | Select-Object -ExpandProperty FullName
    if ($sources.Count -eq 0) { Write-Error "No source files found in $srcDir"; exit 1 }
    $outExe = Join-Path $outDir "SharpenEngine.exe"
    Write-Host "Compiling experimental SharpenEngine ($($sources.Count) files) -> $outExe ..."
    & $csc /nologo /target:winexe /codepage:65001 /out:$outExe /optimize+ /win32manifest:"$srcDir\app.manifest" $sources
} else {
    $src = Join-Path $root "src\DeltaFilter.cs"
    $outExe = Join-Path $outDir "DeltaFilter.exe"
    Write-Host "Compiling DeltaFilter -> $outExe ..."
    & $csc /nologo /target:winexe /codepage:65001 /out:$outExe /optimize+ `
        /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll $src
}
if ($LASTEXITCODE -ne 0) {
    Write-Error "Compilation failed with exit code $LASTEXITCODE"
    exit $LASTEXITCODE
}
Write-Host "Build successful: $outExe"
