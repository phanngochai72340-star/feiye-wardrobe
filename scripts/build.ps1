<#
.SYNOPSIS
    一键构建绯夜（Feiye Wardrobe）可运行程序目录（dist/），可选构建安装器底座（dist_setup/）。
.EXAMPLE
    .\scripts\build.ps1
    .\scripts\build.ps1 -WithSetup
#>
param(
    [switch]$WithSetup,
    [string]$Configuration = "Release",
    [string]$NuGetSource = ""
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$distDir = Join-Path $repoRoot "dist"
$setupDistDir = Join-Path $repoRoot "dist_setup"

$publishArgs = @(
    "publish", (Join-Path $repoRoot "src\Feiye\Feiye.csproj"),
    "-r", "win-x64",
    "-c", $Configuration,
    "-o", $distDir,
    "-p:SelfContained=true",
    "-p:PublishSingleFile=true",
    "-p:IncludeNativeLibrariesForSelfExtract=true",
    "-p:EnableCompressionInSingleFile=true"
)
if (-not [string]::IsNullOrWhiteSpace($NuGetSource)) {
    $publishArgs += @("--source", $NuGetSource, "-p:NuGetAudit=false")
}

Write-Host "[1/3] 编译主程序 Feiye ($Configuration, win-x64)..."
& dotnet @publishArgs
if ($LASTEXITCODE -ne 0) { throw "Feiye 构建失败，退出码 $LASTEXITCODE" }

Write-Host "[2/3] 装配可运行目录到 $distDir ..."
$builtExe = Join-Path $distDir "Feiye.exe"
$cnExe = Join-Path $distDir "绯夜.exe"
if (Test-Path -LiteralPath $builtExe) {
    Move-Item -LiteralPath $builtExe -Destination $cnExe -Force
}

$webDst = Join-Path $distDir "Feiye"
if (Test-Path -LiteralPath $webDst) { Remove-Item -LiteralPath $webDst -Recurse -Force }
Copy-Item -LiteralPath (Join-Path $repoRoot "src\web") -Destination $webDst -Recurse -Force

$shortcutDst = Join-Path $distDir "快捷启动"
if (Test-Path -LiteralPath $shortcutDst) { Remove-Item -LiteralPath $shortcutDst -Recurse -Force }
New-Item -ItemType Directory -Force -Path $shortcutDst | Out-Null
Get-ChildItem -LiteralPath (Join-Path $repoRoot "scripts\shortcuts") -Filter "*.cmd" -File | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $shortcutDst $_.Name) -Force
}
$readmeTxt = Join-Path $repoRoot "scripts\shortcuts\先读我.txt"
if (Test-Path -LiteralPath $readmeTxt) {
    Copy-Item -LiteralPath $readmeTxt -Destination (Join-Path $distDir "先读我.txt") -Force
}

if ($WithSetup) {
    Write-Host "[3/3] 编译安装器底座 FeiyeSetup ($Configuration, win-x64)..."
    $setupArgs = @(
        "publish", (Join-Path $repoRoot "src\FeiyeSetup\FeiyeSetup.csproj"),
        "-r", "win-x64",
        "-c", $Configuration,
        "-o", $setupDistDir,
        "-p:SelfContained=true",
        "-p:PublishSingleFile=true",
        "-p:IncludeNativeLibrariesForSelfExtract=true",
        "-p:EnableCompressionInSingleFile=true"
    )
    if (-not [string]::IsNullOrWhiteSpace($NuGetSource)) {
        $setupArgs += @("--source", $NuGetSource, "-p:NuGetAudit=false")
    }
    & dotnet @setupArgs
    if ($LASTEXITCODE -ne 0) { throw "FeiyeSetup 构建失败，退出码 $LASTEXITCODE" }
} else {
    Write-Host "[3/3] 跳过安装器构建（传入 -WithSetup 可同时构建 FeiyeSetup）。"
}

Write-Host ""
Write-Host "构建完成！可直接双击或运行： $cnExe"
