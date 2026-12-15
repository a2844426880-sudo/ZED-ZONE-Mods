# ASCII-only Roslyn build script for ZedTitanMech (zero .NET SDK required)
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
$outDir  = Join-Path $gameRoot "Mods\ZedTitanMech"
$defaultOutDll = Join-Path $outDir "ZedTitanMech.dll"
$assetsOut = Join-Path $outDir "assets"
$uiAssetsOut = Join-Path $assetsOut "ui"
$sfxAssetsOut = Join-Path $assetsOut "sfx"
$vfxAssetsOut = Join-Path $assetsOut "vfx"

$zedRunning = $null -ne (Get-Process ZEDZONE -ErrorAction SilentlyContinue)
$useOverride = -not [string]::IsNullOrWhiteSpace($OutDllOverride)

if ($zedRunning -and -not $useOverride) {
    Write-Error "ZEDZONE.exe is currently running! Close the game before building ZedTitanMech.dll, or pass -OutDllOverride."
    exit 1
}

$outDll = if ($useOverride) { $OutDllOverride } else { $defaultOutDll }
$outDllParent = Split-Path -Parent $outDll
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
New-Item -ItemType Directory -Force -Path $assetsOut | Out-Null
New-Item -ItemType Directory -Force -Path $uiAssetsOut | Out-Null
New-Item -ItemType Directory -Force -Path $sfxAssetsOut | Out-Null
New-Item -ItemType Directory -Force -Path $vfxAssetsOut | Out-Null
New-Item -ItemType Directory -Force -Path $outDllParent | Out-Null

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
    "Il2CppSystem.dll",
    "Il2CppSystem.Core.dll",
    "Assembly-CSharp.dll",
    "LiteNetLib.dll",
    "UnityEngine.CoreModule.dll",
    "UnityEngine.Physics2DModule.dll",
    "UnityEngine.IMGUIModule.dll",
    "UnityEngine.InputLegacyModule.dll",
    "UnityEngine.AudioModule.dll",
    "UnityEngine.ImageConversionModule.dll",
    "UnityEngine.TextRenderingModule.dll",
    "UnityEngine.ParticleSystemModule.dll",
    "UnityEngine.UI.dll",
    "UnityEngine.UIModule.dll",
    "Unity.RenderPipelines.Universal.Runtime.dll",
    "Unity.RenderPipelines.Universal.2D.Runtime.dll"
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

$comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create("ZedTitanMech", $trees.ToArray(), $refs, $compOpts)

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

$srcBlueprint = Join-Path $kitRoot "tools\MechPreviewStudio\mech_blueprint.json"
if (Test-Path $srcBlueprint) {
    Copy-Item $srcBlueprint (Join-Path $assetsOut "mech_blueprint.json") -Force
    Write-Host ("COPIED_BLUEPRINT: {0}" -f (Join-Path $assetsOut "mech_blueprint.json")) -ForegroundColor Cyan
}

$srcModBlueprint = Join-Path $kitRoot "tools\MechPreviewStudio\modular_mech_blueprint.json"
if (Test-Path $srcModBlueprint) {
    Copy-Item $srcModBlueprint (Join-Path $assetsOut "modular_mech_blueprint.json") -Force
    Write-Host ("COPIED_MODULAR_BLUEPRINT: {0}" -f (Join-Path $assetsOut "modular_mech_blueprint.json")) -ForegroundColor Cyan
}

$modOut = Join-Path $assetsOut "modular"
New-Item -ItemType Directory -Force -Path $modOut | Out-Null
$srcModularSprites = Join-Path $kitRoot "assets_staging\mech_modular_v3"
if (Test-Path $srcModularSprites) {
    Get-ChildItem $srcModularSprites -Filter "*.png" -File | ForEach-Object {
        Copy-Item $_.FullName (Join-Path $modOut $_.Name) -Force
    }
    Write-Host ("COPIED_MODULAR_SPRITES: {0}" -f $modOut) -ForegroundColor Cyan
}

$srcUiDir = Join-Path $kitRoot "assets_staging\mech_ui"
if (Test-Path $srcUiDir) {
    if (Test-Path $uiAssetsOut) { Remove-Item $uiAssetsOut -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $uiAssetsOut | Out-Null
    Get-ChildItem $srcUiDir -Filter "cockpit_v2_*.png" -File | ForEach-Object {
        Copy-Item $_.FullName (Join-Path $uiAssetsOut $_.Name) -Force
    }
    Write-Host ("COPIED_UI_ASSETS: {0}" -f $uiAssetsOut) -ForegroundColor Cyan
}

$srcSfxDir = Join-Path $kitRoot "assets_staging\mech_sfx"
if (Test-Path $srcSfxDir) {
    Get-ChildItem $srcSfxDir -Filter "*.wav" -File | ForEach-Object {
        Copy-Item $_.FullName (Join-Path $sfxAssetsOut $_.Name) -Force
    }
    Write-Host ("COPIED_SFX_ASSETS: {0}" -f $sfxAssetsOut) -ForegroundColor Cyan
}

$srcVfxDir = Join-Path $kitRoot "assets_staging\mech_vfx"
if (Test-Path $srcVfxDir) {
    Get-ChildItem $srcVfxDir -Filter "*.png" -File | ForEach-Object {
        Copy-Item $_.FullName (Join-Path $vfxAssetsOut $_.Name) -Force
    }
    Write-Host ("COPIED_VFX_ASSETS: {0}" -f $vfxAssetsOut) -ForegroundColor Cyan
}

$hdOut = Join-Path $assetsOut "hd_mech"
$srcHdDir = Join-Path $kitRoot "assets_staging\hd_mech"
if (Test-Path $srcHdDir) {
    if (Test-Path $hdOut) { Remove-Item $hdOut -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $hdOut | Out-Null
    Copy-Item (Join-Path $srcHdDir "*") $hdOut -Recurse -Force
    $hdFileCnt = (Get-ChildItem $hdOut -Recurse -File).Count
    Write-Host ("COPIED_HD_MECH_ASSETS: {0} ({1} files)" -f $hdOut, $hdFileCnt) -ForegroundColor Cyan
}

# Embedded Mono.Cecil IL, Harmony & Stripped-Unity2023 Safety Gate
Write-Host "==> Running Mono.Cecil IL & Harmony Safety Gate on $outDll..." -ForegroundColor Cyan
[void][System.Reflection.Assembly]::LoadFrom((Join-Path $gameRoot "BepInEx\core\Mono.Cecil.dll"))
$cecilResolver = [Mono.Cecil.DefaultAssemblyResolver]::new()
$cecilResolver.AddSearchDirectory((Join-Path $gameRoot "BepInEx\core"))
$cecilResolver.AddSearchDirectory((Join-Path $gameRoot "BepInEx\interop"))
$cecilResolver.AddSearchDirectory((Join-Path $gameRoot "dotnet"))
$rp = [Mono.Cecil.ReaderParameters]::new()
$rp.AssemblyResolver = $cecilResolver
$modAsm = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($outDll, $rp)
$gameAsm = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $gameRoot "BepInEx\interop\Assembly-CSharp.dll"), $rp)

$drawTextureCalls = 0
$rectOffsetNew = 0
$missingHideAttr = 0
$nullableTargets = 0
$unresolvedTargets = 0
$strippedUnityCalls = 0
$refToAeTerminal = 0
$harmonyPatchChecked = 0

foreach ($ar in $modAsm.MainModule.AssemblyReferences) {
    if ($ar.Name -eq "AETerminal") {
        Write-Host "  [CECIL_ERR] Forbidden hard AssemblyReference to AETerminal" -ForegroundColor Red
        $refToAeTerminal++
    }
}

$unityCallbacks = @("Awake", "Start", "Update", "FixedUpdate", "LateUpdate", "OnGUI", "OnDestroy", "OnEnable", "OnDisable")
$strippedChecked = @{}

function Test-UnityMethodStripped($md, $depth) {
    if ($md -eq $null -or -not $md.HasBody -or $depth -gt 3) { return $false }
    $hasNative = $false
    $hasUnstrip = $false
    $called = @()
    foreach ($ins in $md.Body.Instructions) {
        $op = $ins.Operand
        if ($op -is [Mono.Cecil.FieldReference]) {
            $fn = $op.Name
            if ($fn -match '^NativeMethodInfoPtr_') { $hasNative = $true }
            if ($fn -match 'DelegateField$') { $hasUnstrip = $true }
        }
        elseif ($op -is [Mono.Cecil.MethodReference]) {
            if ($op.Name -match 'RaiseManagedException|Unstrip' -or ($op.DeclaringType -ne $null -and $op.DeclaringType.FullName -match 'NotSupportedException')) {
                $hasUnstrip = $true
            }
            elseif ($op.DeclaringType -ne $null -and $op.DeclaringType.FullName -like 'UnityEngine.*') {
                $called += $op
            }
        }
    }
    if ($hasNative) { return $false }
    if ($hasUnstrip) { return $true }
    foreach ($c in $called) {
        try {
            $cd = $c.Resolve()
            if ($cd -ne $null -and (Test-UnityMethodStripped $cd ($depth + 1))) { return $true }
        } catch {}
    }
    return $false
}

foreach ($td in $modAsm.MainModule.Types) {
    $isMb = $false
    if ($td.BaseType -ne $null -and $td.BaseType.FullName -eq "UnityEngine.MonoBehaviour") {
        $isMb = $true
    }

    foreach ($md in $td.Methods) {
        if ($isMb -and -not $md.IsStatic -and -not $md.IsConstructor) {
            if ($unityCallbacks -notcontains $md.Name) {
                $hasHide = $false
                foreach ($ca in $md.CustomAttributes) {
                    if ($ca.AttributeType.Name -match "HideFromIl2Cpp") { $hasHide = $true; break }
                }
                if (-not $hasHide) {
                    Write-Host "  [CECIL_ERR] Missing [HideFromIl2Cpp] on $($td.Name).$($md.Name)" -ForegroundColor Red
                    $missingHideAttr++
                }
            }
        }

        if ($md.HasBody) {
            foreach ($ins in $md.Body.Instructions) {
                if ($ins.Operand -is [Mono.Cecil.MethodReference]) {
                    $mr = [Mono.Cecil.MethodReference]$ins.Operand
                    $declFull = if ($mr.DeclaringType -ne $null) { $mr.DeclaringType.FullName } else { "" }
                    if ($declFull -eq "UnityEngine.GUI" -and ($mr.Name -eq "DrawTexture" -or $mr.Name -eq "DrawTextureWithTexCoords")) {
                        Write-Host "  [CECIL_ERR] Forbidden GUI.$($mr.Name) in $($td.Name).$($md.Name)" -ForegroundColor Red
                        $drawTextureCalls++
                    }
                    if ($declFull -eq "UnityEngine.RectOffset" -and $mr.Name -eq ".ctor") {
                        Write-Host "  [CECIL_ERR] Forbidden new RectOffset() in $($td.Name).$($md.Name)" -ForegroundColor Red
                        $rectOffsetNew++
                    }
                    if ($declFull -like "UnityEngine.*") {
                        $mKey = $mr.FullName
                        if (-not $strippedChecked.ContainsKey($mKey)) {
                            $isSt = $false
                            try {
                                $def = $mr.Resolve()
                                if ($def -ne $null) { $isSt = Test-UnityMethodStripped $def 0 }
                            } catch {}
                            $strippedChecked[$mKey] = $isSt
                        }
                        if ($strippedChecked[$mKey]) {
                            Write-Host "  [CECIL_ERR] Stripped Unity 2023 IL2CPP call $mKey in $($td.Name).$($md.Name)" -ForegroundColor Red
                            $strippedUnityCalls++
                        }
                    }
                }
            }
        }

        $patchDeclType = $null
        $patchMethName = $null
        $patchIsGetter = $false
        $hasArgTypes = $false
        $argCount = -1
        foreach ($ca in $md.CustomAttributes) {
            if (($ca.AttributeType.Name -eq "HarmonyPatch" -or $ca.AttributeType.Name -eq "HarmonyPatchAttribute") -and $ca.HasConstructorArguments) {
                foreach ($arg in $ca.ConstructorArguments) {
                    if ($arg.Type.FullName -eq "System.Type" -and $arg.Value -is [Mono.Cecil.TypeReference]) {
                        $patchDeclType = ([Mono.Cecil.TypeReference]$arg.Value).FullName
                    }
                    elseif ($arg.Type.FullName -eq "System.String" -and $arg.Value -is [string]) {
                        $patchMethName = [string]$arg.Value
                    }
                    elseif ($arg.Type.FullName -eq "HarmonyLib.MethodType") {
                        if ([int]$arg.Value -eq 1) { $patchIsGetter = $true }
                    }
                    elseif ($arg.Type.FullName -eq "System.Type[]" -and $arg.Value -is [Mono.Cecil.CustomAttributeArgument[]]) {
                        $hasArgTypes = $true
                        $argCount = ([Mono.Cecil.CustomAttributeArgument[]]$arg.Value).Length
                    }
                }
            }
        }
        if ($patchDeclType -ne $null -and $patchMethName -ne $null) {
            if ($patchDeclType.StartsWith("UnityEngine.")) { continue }
            $harmonyPatchChecked++
            $targetTd = $gameAsm.MainModule.Types | Where-Object { $_.FullName -eq $patchDeclType } | Select-Object -First 1
            if ($targetTd -eq $null) {
                Write-Host "  [CECIL_ERR] Unresolved Harmony declaring type $patchDeclType on $($md.Name)" -ForegroundColor Red
                $unresolvedTargets++
                continue
            }
            $lookupName = if ($patchIsGetter) { "get_" + $patchMethName } else { $patchMethName }
            $matches = @($targetTd.Methods | Where-Object {
                $_.Name -eq $lookupName -and (-not $hasArgTypes -or $_.Parameters.Count -eq $argCount)
            })
            if ($matches.Count -eq 0) {
                Write-Host "  [CECIL_ERR] Unresolved Harmony method $patchDeclType.$lookupName (hasArgs=$hasArgTypes,$argCount) on $($md.Name)" -ForegroundColor Red
                $unresolvedTargets++
                continue
            }
            foreach ($tm in $matches) {
                foreach ($p in $tm.Parameters) {
                    if ($p.ParameterType.FullName -match 'Nullable') {
                        Write-Host "  [CECIL_ERR] Forbidden Nullable<T> Harmony target $patchDeclType.$lookupName on $($md.Name)" -ForegroundColor Red
                        $nullableTargets++
                    }
                }
            }
        }
    }
}

Write-Host ("REF_TO_AETERMINAL=" + $refToAeTerminal)
Write-Host ("HARMONY_PATCHES_CHECKED=" + $harmonyPatchChecked)
Write-Host ("DRAW_TEXTURE_CALLS=" + $drawTextureCalls)
Write-Host ("RECT_OFFSET_NEW=" + $rectOffsetNew)
Write-Host ("MISSING_HIDE_FROM_IL2CPP=" + $missingHideAttr)
Write-Host ("NULLABLE_HARMONY_TARGETS=" + $nullableTargets)
Write-Host ("UNRESOLVED_HARMONY_TARGETS=" + $unresolvedTargets)
Write-Host ("STRIPPED_UNITY_CALLS=" + $strippedUnityCalls)

$totalViolations = $refToAeTerminal + $drawTextureCalls + $rectOffsetNew + $missingHideAttr + $nullableTargets + $unresolvedTargets + $strippedUnityCalls
$modAsm.Dispose()
$gameAsm.Dispose()
if ($totalViolations -gt 0) {
    Write-Error "CECIL_SAFETY_GATE_FAILED ($totalViolations violations)"
    exit 1
}
Write-Host "CECIL_SAFETY_GATE_PASSED (0 violations)" -ForegroundColor Green

# Embedded Stage-3 LibCpp2IL + Iced Binary Harmony Safety Gate (ICF shared stubs, RET in 6B, Dobby jcc short in 6B)
Write-Host "==> Running LibCpp2IL + Iced Binary Harmony Gate on $outDll..." -ForegroundColor Cyan
$coreDir = Join-Path $gameRoot "BepInEx\core"
$metaFile = Join-Path $gameRoot "ZEDZONE_Data\il2cpp_data\Metadata\global-metadata.dat"
$gaFile = Join-Path $gameRoot "GameAssembly.dll"
if ((Test-Path $metaFile) -and (Test-Path $gaFile) -and (Test-Path (Join-Path $coreDir "LibCpp2IL.dll")) -and (Test-Path (Join-Path $coreDir "Iced.dll"))) {
    foreach ($depName in @("AssetRipper.Primitives.dll", "LibCpp2IL.dll", "Iced.dll", "Mono.Cecil.dll")) {
        $depPath = Join-Path $coreDir $depName
        if (Test-Path $depPath) { [void][System.Reflection.Assembly]::LoadFrom($depPath) }
    }
    if (-not ([System.Management.Automation.PSTypeName]'ZedTitanBinaryHarmonyGate').Type) {
        $gateCode = @'
using System;
using System.IO;
using System.Collections.Generic;
using LibCpp2IL;
using AssetRipper.Primitives;
using Iced.Intel;
using Mono.Cecil;

public static class ZedTitanBinaryHarmonyGate {
    private sealed class MethodVaEntry {
        public ulong Va;
        public string[] ParamTypes;
    }

    public static int Verify(string gameRoot, string modDll) {
        string core = Path.Combine(gameRoot, "BepInEx", "core");
        string interop = Path.Combine(gameRoot, "BepInEx", "interop");
        string gaPath = Path.Combine(gameRoot, "GameAssembly.dll");
        string metaPath = Path.Combine(gameRoot, "ZEDZONE_Data", "il2cpp_data", "Metadata", "global-metadata.dat");

        byte[] gaBytes = File.ReadAllBytes(gaPath);
        byte[] metaBytes = File.ReadAllBytes(metaPath);
        LibCpp2IlMain.Initialize(gaBytes, metaBytes, new UnityVersion(2023, 1, 18, UnityVersionType.Final, 1));
        var pe = LibCpp2IlMain.Binary;
        var md = LibCpp2IlMain.TheMetadata;

        var vaCounts = new Dictionary<ulong, int>();
        var methodMap = new Dictionary<string, List<MethodVaEntry>>(StringComparer.Ordinal);
        foreach (var td in md.typeDefs) {
            string tname = td.FullName;
            var ms = td.Methods;
            if (ms == null) continue;
            foreach (var m in ms) {
                ulong va = m.MethodPointer;
                if (va == 0) continue;
                vaCounts.TryGetValue(va, out int cnt);
                vaCounts[va] = cnt + 1;
                var ps = m.Parameters;
                int pLen = ps != null ? ps.Length : 0;
                var pt = new string[pLen];
                for (int i = 0; i < pLen; i++) {
                    pt[i] = ps[i].Type != null ? ps[i].Type.ToString() : "";
                }
                string k = tname + "|" + m.Name + "|" + pLen;
                if (!methodMap.TryGetValue(k, out var list)) {
                    list = new List<MethodVaEntry>();
                    methodMap[k] = list;
                }
                list.Add(new MethodVaEntry { Va = va, ParamTypes = pt });
            }
        }

        var res = new DefaultAssemblyResolver();
        res.AddSearchDirectory(interop);
        res.AddSearchDirectory(core);
        res.AddSearchDirectory(Path.Combine(gameRoot, "dotnet"));
        res.AddSearchDirectory(Path.GetDirectoryName(modDll));
        var rp = new ReaderParameters { AssemblyResolver = res };
        using var mod = AssemblyDefinition.ReadAssembly(modDll, rp);

        int checkedCount = 0;
        int icfShared = 0;
        int retIn6 = 0;
        int jccIn6 = 0;
        int unresolvedVas = 0;
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var t in mod.MainModule.GetTypes()) {
            foreach (var pm in t.Methods) {
                foreach (var ca in pm.CustomAttributes) {
                    if (ca.AttributeType.Name != "HarmonyPatch" && ca.AttributeType.Name != "HarmonyPatchAttribute") continue;
                    if (ca.ConstructorArguments.Count < 2) continue;
                    var tr = ca.ConstructorArguments[0].Value as TypeReference;
                    var tn = ca.ConstructorArguments[1].Value as string;
                    TypeReference[] explicitArgTypes = null;
                    if (ca.ConstructorArguments.Count >= 3) {
                        var a2 = ca.ConstructorArguments[2].Value;
                        if (a2 != null && a2.ToString() == "1") {
                            tn = "get_" + tn;
                        }
                        else if (a2 is CustomAttributeArgument[] arr) {
                            explicitArgTypes = new TypeReference[arr.Length];
                            for (int i = 0; i < arr.Length; i++) explicitArgTypes[i] = arr[i].Value as TypeReference;
                        }
                    }
                    var td = tr != null ? tr.Resolve() : null;
                    if (td == null) continue;

                    foreach (var cm in td.Methods) {
                        if (cm.Name != tn) continue;
                        if (explicitArgTypes != null) {
                            if (cm.Parameters.Count != explicitArgTypes.Length) continue;
                            bool argMatch = true;
                            for (int i = 0; i < explicitArgTypes.Length; i++) {
                                if (explicitArgTypes[i] == null) continue;
                                string expShort = explicitArgTypes[i].Name.Split('`')[0];
                                string curShort = cm.Parameters[i].ParameterType.Name.Split('`')[0];
                                if (!string.Equals(expShort, curShort, StringComparison.Ordinal)) {
                                    argMatch = false;
                                    break;
                                }
                            }
                            if (!argMatch) continue;
                        }

                        string full = td.FullName.Replace('/', '+');
                        string key = full + "|" + cm.Name + "|" + cm.Parameters.Count;
                        string sigKey = pm.Name + "->" + key + "#" + cm.MetadataToken.ToInt32().ToString("x");
                        if (!seen.Add(sigKey)) continue;

                        if (!methodMap.TryGetValue(key, out var entries) || entries.Count == 0) {
                            Console.WriteLine("  [BIN_ERR] No VA found for " + key + " on " + pm.Name);
                            unresolvedVas++;
                            continue;
                        }

                        var selected = new List<MethodVaEntry>();
                        if (entries.Count > 1 && cm.Parameters.Count > 0) {
                            for (int ei = 0; ei < entries.Count; ei++) {
                                bool ok = true;
                                for (int pi = 0; pi < cm.Parameters.Count; pi++) {
                                    string shortName = cm.Parameters[pi].ParameterType.Name.Split('`')[0];
                                    if (entries[ei].ParamTypes[pi].IndexOf(shortName, StringComparison.Ordinal) < 0) {
                                        ok = false;
                                        break;
                                    }
                                }
                                if (ok) selected.Add(entries[ei]);
                            }
                        }
                        if (selected.Count == 0) selected.AddRange(entries);

                        foreach (var entry in selected) {
                            checkedCount++;
                            ulong va = entry.Va;
                            long fo = pe.MapVirtualAddressToRaw(va);
                            byte[] slice = new byte[24];
                            Array.Copy(gaBytes, fo, slice, 0, 24);
                            var dec = Decoder.Create(64, new ByteArrayCodeReader(slice), va);
                            var insns = new List<string>();
                            int off = 0;
                            bool hasRet6 = false;
                            bool hasJcc6 = false;
                            while (off < 14) {
                                var ins = dec.Decode();
                                if (ins.Length <= 0) break;
                                insns.Add("+0x" + off.ToString("x") + ":" + ins.ToString());
                                if (off < 6) {
                                    byte b0 = slice[off];
                                    if (b0 == 0xC3 || b0 == 0xC2 || b0 == 0xCC) hasRet6 = true;
                                    if ((b0 >= 0x70 && b0 <= 0x7F) || b0 == 0xEB || b0 == 0xE3) hasJcc6 = true;
                                }
                                off += ins.Length;
                            }
                            int share = vaCounts[va];
                            if (share > 1) {
                                Console.WriteLine("  [BIN_ERR] ICF shared stub (x" + share + "): " + pm.Name + " -> " + key + " @ 0x" + va.ToString("x") + " | " + string.Join("; ", insns));
                                icfShared++;
                            }
                            if (hasRet6) {
                                Console.WriteLine("  [BIN_ERR] RET/INT3 in first 6 bytes: " + pm.Name + " -> " + key + " @ 0x" + va.ToString("x") + " | " + string.Join("; ", insns));
                                retIn6++;
                            }
                            if (hasJcc6) {
                                Console.WriteLine("  [BIN_ERR] Dobby jcc/jmp short in first 6 bytes (Pitfall 15.8): " + pm.Name + " -> " + key + " @ 0x" + va.ToString("x") + " | " + string.Join("; ", insns));
                                jccIn6++;
                            }
                        }
                    }
                }
            }
        }

        Console.WriteLine("BINARY_HARMONY_TARGETS_CHECKED=" + checkedCount);
        Console.WriteLine("BINARY_ICF_SHARED_TARGETS=" + icfShared);
        Console.WriteLine("BINARY_RET_IN_FIRST_6B=" + retIn6);
        Console.WriteLine("BINARY_DOBBY_JCC_IN_6B=" + jccIn6);
        Console.WriteLine("BINARY_UNRESOLVED_VAS=" + unresolvedVas);
        return icfShared + retIn6 + jccIn6 + unresolvedVas;
    }
}
'@
        Add-Type -IgnoreWarnings -WarningAction SilentlyContinue -TypeDefinition $gateCode -ReferencedAssemblies @(
            (Join-Path $coreDir "LibCpp2IL.dll"),
            (Join-Path $coreDir "AssetRipper.Primitives.dll"),
            (Join-Path $coreDir "Iced.dll"),
            (Join-Path $coreDir "Mono.Cecil.dll"),
            "netstandard",
            "System.Console",
            "System.Runtime",
            "System.Collections"
        )
    }
    $binViolations = [ZedTitanBinaryHarmonyGate]::Verify($gameRoot, $outDll)
    if ($binViolations -gt 0) {
        Write-Error "BINARY_HARMONY_GATE_FAILED ($binViolations violations)"
        exit 1
    }
    Write-Host "BINARY_HARMONY_GATE_PASSED (0 violations)" -ForegroundColor Green
}
else {
    Write-Error "BINARY_HARMONY_GATE_FAILED (missing LibCpp2IL/Iced/GameAssembly/global-metadata)"
    exit 1
}
