<#
.SYNOPSIS
    编译 DeltaFilter。
.DESCRIPTION
    默认编译主程序 src\*.cs（Core / UiKit / MainForm / Program）-> dist\DeltaFilter.exe，并嵌入 assets\DeltaFilter.ico。
    加 -Experimental 才编译已弃用的锐化实验 experimental\sharpen-engine -> dist\SharpenEngine.exe。
    -OutFile 可指定其它输出路径，用于在旧实例运行期间先编译到暂存文件。
#>
param([switch]$Experimental, [string]$OutFile = "")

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
    $srcDir = Join-Path $root "src"
    $sources = Get-ChildItem -Path "$srcDir\*.cs" | Sort-Object Name | Select-Object -ExpandProperty FullName
    if ($sources.Count -eq 0) { Write-Error "No source files found in $srcDir"; exit 1 }
    if ($OutFile) { $outExe = $OutFile } else { $outExe = Join-Path $outDir "DeltaFilter.exe" }
    $ico = Join-Path $root "assets\DeltaFilter.ico"
    Write-Host "Compiling DeltaFilter ($($sources.Count) files) -> $outExe ..."
    & $csc /nologo /target:winexe /codepage:65001 /out:$outExe /optimize+ `
        /win32icon:$ico "/resource:$ico,DeltaFilter.ico" `
        /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll $sources
}
if ($LASTEXITCODE -ne 0) {
    Write-Error "Compilation failed with exit code $LASTEXITCODE"
    exit $LASTEXITCODE
}
Write-Host "Build successful: $outExe"
