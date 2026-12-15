# ASCII-only Roslyn build script for ZedCloudWorld (zero .NET SDK required)
param(
    [string]$OutDllOverride = ""
)
$ErrorActionPreference = "Stop"

$srcDir  = Split-Path -Parent $MyInvocation.MyCommand.Path
$kitRoot   = Split-Path -Parent (Split-Path -Parent $srcDir)
if ($env:ZED_ZONE_DIR -and (Test-Path (Join-Path $env:ZED_ZONE_DIR "BepInEx\core"))) {
    $gameRoot = $env:ZED_ZONE_DIR
} elseif (Test-Path (Join-Path (Split-Path -Parent $kitRoot) "BepInEx\core")) {
    $gameRoot = Split-Path -Parent $kitRoot
} else {
    throw "ZED ZONE directory not found. Set `$env:ZED_ZONE_DIR to your ZED ZONE install folder before running this script."
}
$outDir  = Join-Path $gameRoot "Mods\ZedCloudWorld"
$defaultOutDll = Join-Path $outDir "ZedCloudWorld.dll"

$outDll = if (-not [string]::IsNullOrWhiteSpace($OutDllOverride)) { $OutDllOverride } else { $defaultOutDll }
$outDllParent = Split-Path -Parent $outDll
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
New-Item -ItemType Directory -Force -Path $outDllParent | Out-Null

# Check actual file lock on target DLL instead of blindly failing when ZEDZONE.exe doesn't load it yet
if (Test-Path $outDll) {
    try {
        $testStream = [System.IO.File]::Open($outDll, [System.IO.FileMode]::Open, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
        $testStream.Close()
    }
    catch {
        Write-Error "Target DLL is locked by running ZEDZONE.exe ($outDll). Close the game first or pass -OutDllOverride."
        exit 1
    }
}

$psDir = Split-Path ([PSObject].Assembly.Location)
[void][System.Reflection.Assembly]::LoadFrom((Join-Path $psDir "Microsoft.CodeAnalysis.dll"))
[void][System.Reflection.Assembly]::LoadFrom((Join-Path $psDir "Microsoft.CodeAnalysis.CSharp.dll"))

$refs = [System.Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
$addedPaths = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)

function Add-Ref($path) {
    if ((Test-Path $path) -and ($addedPaths.Add($path))) {
        $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path))
    }
}

Get-ChildItem (Join-Path $gameRoot "dotnet\System*.dll"), (Join-Path $gameRoot "dotnet\netstandard.dll"), (Join-Path $gameRoot "dotnet\Microsoft.CSharp.dll") |
    Where-Object { $_.Name -notmatch 'Native\.dll$' } |
    ForEach-Object { Add-Ref $_.FullName }

foreach ($coreName in @("BepInEx.Core.dll", "BepInEx.Unity.IL2CPP.dll", "Il2CppInterop.Runtime.dll", "0Harmony.dll")) {
    Add-Ref (Join-Path $gameRoot "BepInEx\core\$coreName")
}

foreach ($interopName in @(
    "Il2Cppmscorlib.dll",
    "Il2CppSystem.Core.dll",
    "Assembly-CSharp.dll",
    "com.rlabrecque.steamworks.net.dll",
    "LiteNetLib.dll",
    "UnityEngine.CoreModule.dll",
    "UnityEngine.IMGUIModule.dll",
    "UnityEngine.InputLegacyModule.dll",
    "UnityEngine.TextRenderingModule.dll",
    "UnityEngine.UI.dll",
    "UnityEngine.UIModule.dll"
)) {
    Add-Ref (Join-Path $gameRoot "BepInEx\interop\$interopName")
}

$csFiles = Get-ChildItem $srcDir -Filter "*.cs" | Sort-Object Name
if ($csFiles.Count -eq 0) {
    Write-Error "No .cs files found in $srcDir"
    exit 1
}

$parseOpts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::Latest)
$trees = [System.Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
foreach ($f in $csFiles) {
    $text = [System.IO.File]::ReadAllText($f.FullName, [System.Text.Encoding]::UTF8)
    $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text, $parseOpts, $f.FullName, [System.Text.Encoding]::UTF8))
}

$compOpts = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).
    WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release).
    WithAllowUnsafe($true).
    WithPlatform([Microsoft.CodeAnalysis.Platform]::X64)

$comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create("ZedCloudWorld", $trees.ToArray(), $refs, $compOpts)

$fs = [System.IO.File]::Create($outDll)
try {
    $emitResult = $comp.Emit($fs)
}
finally {
    $fs.Dispose()
}
if (-not $emitResult.Success) {
    Write-Host "=== COMPILATION FAILED ===" -ForegroundColor Red
    foreach ($d in ($emitResult.Diagnostics | Where-Object { $_.Severity -eq [Microsoft.CodeAnalysis.DiagnosticSeverity]::Error })) {
        Write-Host $d.ToString() -ForegroundColor Red
    }
    exit 1
}

$warnings = @($emitResult.Diagnostics | Where-Object { $_.Severity -eq [Microsoft.CodeAnalysis.DiagnosticSeverity]::Warning })
Write-Host ("BUILD_SUCCEEDED: {0} ({1} bytes, {2} warnings)" -f $outDll, (Get-Item $outDll).Length, $warnings.Count) -ForegroundColor Green

$modJsonPath = Join-Path $outDir "mod.json"
$modJson = @'
{
  "id": "com.xiyue.zedzone.cloudworld",
  "name": "ZedCloudWorld (废土云境 · 共享云世界)",
  "version": "1.0.0",
  "author": "夕月小朋友 & 夕宝",
  "description": "《隔离区》零成本共享云世界模组（Grounded 式人人接力开服，不再等固定房主）：支持【共享同步文件夹】与【WebDAV 网盘直连】双零成本云同步通道；主菜单按 F7 打开面板，一键生成/导入 ZZCW1 共享口令，进入世界时自动识别队友是否在线——无人在线自动拉档建房托管，队友在线一键直连加入；内置心跳续约、防冲突抢占锁、退服自动打包主岛+二岛及槽位校验并滚动保留最近 5 份云端历史快照一键回档，局内支持随时云端备份与存盘交棒。",
  "entry": "ZedCloudWorld.dll",
  "enabled": true
}
'@
[System.IO.File]::WriteAllText($modJsonPath, $modJson, [System.Text.Encoding]::UTF8)
Write-Host ("WROTE_MOD_JSON: {0}" -f $modJsonPath) -ForegroundColor Cyan
