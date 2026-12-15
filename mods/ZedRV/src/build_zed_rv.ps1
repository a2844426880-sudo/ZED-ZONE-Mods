# ASCII-only Roslyn build + Mono.Cecil IL + Stage-3 LibCpp2IL/Iced Binary Harmony Gate for ZedRV
param(
    [string]$OutDllOverride = ""
)
$ErrorActionPreference = "Stop"

$srcDir   = Split-Path -Parent $MyInvocation.MyCommand.Path
$kitRoot   = Split-Path -Parent (Split-Path -Parent $srcDir)
if ($env:ZED_ZONE_DIR -and (Test-Path (Join-Path $env:ZED_ZONE_DIR "BepInEx\core"))) {
    $gameRoot = $env:ZED_ZONE_DIR
} elseif (Test-Path (Join-Path (Split-Path -Parent $kitRoot) "BepInEx\core")) {
    $gameRoot = Split-Path -Parent $kitRoot
} else {
    throw "ZED ZONE directory not found. Set `$env:ZED_ZONE_DIR to your ZED ZONE install folder before running this script."
}
$outDir   = Join-Path $gameRoot "Mods\ZedRV"
$defaultOutDll = Join-Path $outDir "ZedRV.dll"

$outDll = if (-not [string]::IsNullOrWhiteSpace($OutDllOverride)) { $OutDllOverride } else { $defaultOutDll }
$outDllParent = Split-Path -Parent $outDll
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
New-Item -ItemType Directory -Force -Path $outDllParent | Out-Null

# Check actual file lock on target DLL before compiling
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

Get-ChildItem (Join-Path $gameRoot "BepInEx\interop\*.dll") | ForEach-Object { Add-Ref $_.FullName }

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

$comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create("ZedRV", $trees.ToArray(), $refs, $compOpts)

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
if ($warnings.Count -gt 0) {
    Write-Host "=== COMPILATION WARNINGS ===" -ForegroundColor Yellow
    foreach ($w in $warnings) {
        Write-Host $w.ToString() -ForegroundColor Yellow
    }
}

Write-Host ("BUILD_SUCCEEDED: {0} ({1} bytes, {2} warnings)" -f $outDll, (Get-Item $outDll).Length, $warnings.Count) -ForegroundColor Green

# Embedded Mono.Cecil IL & Harmony Safety Gate
Write-Host "==> Running Mono.Cecil IL Safety Gate on $outDll..." -ForegroundColor Cyan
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

        # Check [HarmonyPatch] targets for Nullable<T> params or unresolved methods in Assembly-CSharp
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

Write-Host ("DRAW_TEXTURE_CALLS=" + $drawTextureCalls)
Write-Host ("RECT_OFFSET_NEW=" + $rectOffsetNew)
Write-Host ("MISSING_HIDE_FROM_IL2CPP=" + $missingHideAttr)
Write-Host ("NULLABLE_HARMONY_TARGETS=" + $nullableTargets)
Write-Host ("UNRESOLVED_HARMONY_TARGETS=" + $unresolvedTargets)
Write-Host ("STRIPPED_UNITY_CALLS=" + $strippedUnityCalls)

$totalViolations = $drawTextureCalls + $rectOffsetNew + $missingHideAttr + $nullableTargets + $unresolvedTargets + $strippedUnityCalls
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
    if (-not ([System.Management.Automation.PSTypeName]'ZedRvBinaryHarmonyGate').Type) {
        $gateCode = @'
using System;
using System.IO;
using System.Collections.Generic;
using LibCpp2IL;
using AssetRipper.Primitives;
using Iced.Intel;
using Mono.Cecil;

public static class ZedRvBinaryHarmonyGate {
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
    $binViolations = [ZedRvBinaryHarmonyGate]::Verify($gameRoot, $outDll)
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

$prebuiltAssets = Join-Path (Split-Path -Parent $srcDir) "assets"
if (-not (Test-Path (Join-Path $kitRoot "assets_staging\rv_v1"))) {
    if (Test-Path $prebuiltAssets) {
        New-Item -ItemType Directory -Force -Path (Join-Path $outDir "assets") | Out-Null
        Copy-Item (Join-Path $prebuiltAssets "*") (Join-Path $outDir "assets") -Recurse -Force
        Write-Host "SYNCED_PREBUILT_ASSETS: $prebuiltAssets -> $outDir\assets" -ForegroundColor Cyan
    }
    return
}
# Copy all 61 Stage 2.12 RV sprites from assets_staging\rv_v1 into Mods\ZedRV\assets\sprites
$srcSpriteDir = Join-Path $kitRoot "assets_staging\rv_v1"
$dstSpriteDir = Join-Path $outDir "assets\sprites"
New-Item -ItemType Directory -Force -Path $dstSpriteDir | Out-Null

$requiredSprites = @(
    "rv_remote_item.png",
    "rv_wall_terminal.png",
    "rv_light_exterior.png",
    "rv_light_cutaway.png",
    "rv_light_parked_base.png",
    "rv_light_parked_frontwall.png",
    "rv_light_parked_roof.png",
    "rv_light_door_closed.png",
    "rv_light_door_open.png",
    "rv_light_awning_canopy.png",
    "rv_light_roof_solar.png",
    "rv_light_roof_rail_back.png",
    "rv_light_roof_rail_front.png",
    "rv_light_n_base.png",
    "rv_light_n_frontwall.png",
    "rv_light_n_roof.png",
    "rv_light_n_door_closed.png",
    "rv_light_n_door_open.png",
    "rv_light_n_awning.png",
    "rv_light_n_roof_solar.png",
    "rv_light_n_roof_rail_back.png",
    "rv_light_n_roof_rail_front.png",
    "rv_light_s_base.png",
    "rv_light_s_frontwall.png",
    "rv_light_s_roof.png",
    "rv_light_s_door_closed.png",
    "rv_light_s_door_open.png",
    "rv_light_s_awning.png",
    "rv_light_s_roof_solar.png",
    "rv_light_s_roof_rail_back.png",
    "rv_light_s_roof_rail_front.png",
    "rv_heavy_exterior.png",
    "rv_heavy_expanded_cutaway.png",
    "rv_heavy_parked_base.png",
    "rv_heavy_parked_frontwall.png",
    "rv_heavy_parked_roof.png",
    "rv_heavy_door_closed.png",
    "rv_heavy_door_open.png",
    "rv_heavy_roof_solar.png",
    "rv_heavy_roof_rail_back.png",
    "rv_heavy_roof_rail_front.png",
    "rv_heavy_n_base.png",
    "rv_heavy_n_frontwall.png",
    "rv_heavy_n_roof.png",
    "rv_heavy_n_door_closed.png",
    "rv_heavy_n_door_open.png",
    "rv_heavy_n_roof_solar.png",
    "rv_heavy_n_roof_rail_back.png",
    "rv_heavy_n_roof_rail_front.png",
    "rv_heavy_s_base.png",
    "rv_heavy_s_frontwall.png",
    "rv_heavy_s_roof.png",
    "rv_heavy_s_door_closed.png",
    "rv_heavy_s_door_open.png",
    "rv_heavy_s_roof_solar.png",
    "rv_heavy_s_roof_rail_back.png",
    "rv_heavy_s_roof_rail_front.png",
    "furn_compact_bunk_s.png",
    "furn_compact_bunk_n.png",
    "furn_compact_bunk_e.png",
    "furn_compact_bunk_w.png",
    "furn_folding_bed_s.png", "furn_folding_bed_n.png", "furn_folding_bed_e.png", "furn_folding_bed_w.png",
    "furn_dinette_sofabed_s.png", "furn_dinette_sofabed_n.png", "furn_dinette_sofabed_e.png", "furn_dinette_sofabed_w.png",
    "furn_mini_kitchenette_s.png", "furn_mini_kitchenette_n.png", "furn_mini_kitchenette_e.png", "furn_mini_kitchenette_w.png",
    "furn_mini_fridge_s.png", "furn_mini_fridge_n.png", "furn_mini_fridge_e.png", "furn_mini_fridge_w.png",
    "furn_water_purifier_s.png", "furn_water_purifier_n.png", "furn_water_purifier_e.png", "furn_water_purifier_w.png",
    "furn_woven_rug_s.png", "furn_woven_rug_n.png", "furn_woven_rug_e.png", "furn_woven_rug_w.png",
    "furn_succulent_pot_s.png", "furn_succulent_pot_n.png", "furn_succulent_pot_e.png", "furn_succulent_pot_w.png",
    "furn_wall_locker_s.png", "furn_wall_locker_n.png", "furn_wall_locker_e.png", "furn_wall_locker_w.png",
    "furn_gun_cabinet_s.png", "furn_gun_cabinet_n.png", "furn_gun_cabinet_e.png", "furn_gun_cabinet_w.png",
    "furn_folding_workbench_s.png", "furn_folding_workbench_n.png", "furn_folding_workbench_e.png", "furn_folding_workbench_w.png",
    "furn_inverter_cabinet_s.png", "furn_inverter_cabinet_n.png", "furn_inverter_cabinet_e.png", "furn_inverter_cabinet_w.png",
    "furn_mini_hvac_s.png", "furn_mini_hvac_n.png", "furn_mini_hvac_e.png", "furn_mini_hvac_w.png",
    "furn_amber_sconce_s.png", "furn_amber_sconce_n.png", "furn_amber_sconce_e.png", "furn_amber_sconce_w.png",
    "furn_roof_sandbag_s.png", "furn_roof_sandbag_n.png", "furn_roof_sandbag_e.png", "furn_roof_sandbag_w.png",
    "furn_roof_searchlight_s.png", "furn_roof_searchlight_n.png", "furn_roof_searchlight_e.png", "furn_roof_searchlight_w.png",
    "furn_nordic_rug_s.png", "furn_nordic_rug_n.png", "furn_nordic_rug_e.png", "furn_nordic_rug_w.png",
    "furn_persian_rug_s.png", "furn_persian_rug_n.png", "furn_persian_rug_e.png", "furn_persian_rug_w.png",
    "furn_round_jute_rug_s.png", "furn_round_jute_rug_n.png", "furn_round_jute_rug_e.png", "furn_round_jute_rug_w.png",
    "furn_corridor_runner_rug_s.png", "furn_corridor_runner_rug_n.png", "furn_corridor_runner_rug_e.png", "furn_corridor_runner_rug_w.png",
    "furn_plush_fur_rug_s.png", "furn_plush_fur_rug_n.png", "furn_plush_fur_rug_e.png", "furn_plush_fur_rug_w.png"
)

foreach ($obsoleteName in @("rv_light_3d_atlas.png", "rv_heavy_3d_atlas.png")) {
    $obsoletePath = Join-Path $dstSpriteDir $obsoleteName
    if (Test-Path $obsoletePath) {
        Remove-Item $obsoletePath -Force
        Write-Host ("REMOVED_STALE_SPRITE: {0}" -f $obsoletePath) -ForegroundColor DarkYellow
    }
}

$copiedCount = 0
foreach ($spName in $requiredSprites) {
    $srcPath = Join-Path $srcSpriteDir $spName
    $dstPath = Join-Path $dstSpriteDir $spName
    if (-not (Test-Path $srcPath)) {
        Write-Error "Missing staged RV sprite: $srcPath"
        exit 1
    }
    Copy-Item $srcPath $dstPath -Force
    $copiedCount++
}
Write-Host ("SPRITES_READY: {0}/{1}" -f $copiedCount, $requiredSprites.Count) -ForegroundColor Green

$srcBp = Join-Path $kitRoot "tools\RvPreviewStudio\rv_3d_blueprint.json"
$dstBp = Join-Path $outDir "assets\rv_3d_blueprint.json"
if (-not (Test-Path $srcBp)) {
    Write-Error "Missing 3D RV blueprint JSON: $srcBp"
    exit 1
}
Copy-Item $srcBp $dstBp -Force
$bpLen = (Get-Item $dstBp).Length
if ($bpLen -le 0) {
    Write-Error "Copied 3D RV blueprint JSON is empty: $dstBp"
    exit 1
}
Write-Host ("BLUEPRINT_READY: {0} ({1} bytes)" -f $dstBp, $bpLen) -ForegroundColor Green

$srcHdRv = Join-Path $kitRoot "assets_staging\hd_rv"
$dstHdRv = Join-Path $outDir "assets\hd_rv"
if (-not (Test-Path $srcHdRv)) {
    Write-Error "Missing HD 3D RV staging dir: $srcHdRv"
    exit 1
}
if (Test-Path $dstHdRv) {
    Remove-Item $dstHdRv -Recurse -Force
}
New-Item -ItemType Directory -Path $dstHdRv -Force | Out-Null

$hdModels = @("rv_light", "rv_heavy")
$hdModelOk = 0
$hdTmeshOk = 0
$hdTmeshExpected = 0
$hdPngOk = 0
$hdPngExpected = 0

foreach ($mName in $hdModels) {
    $mSrc = Join-Path $srcHdRv $mName
    $mDst = Join-Path $dstHdRv $mName
    $mfSrc = Join-Path $mSrc "manifest.json"
    if (-not (Test-Path $mfSrc)) {
        Write-Error "Missing HD RV manifest.json: $mfSrc"
        exit 1
    }
    New-Item -ItemType Directory -Path $mDst -Force | Out-Null
    Copy-Item $mfSrc (Join-Path $mDst "manifest.json") -Force
    if ((Get-Item (Join-Path $mDst "manifest.json")).Length -le 0) {
        Write-Error "Empty manifest.json in $mDst"
        exit 1
    }

    $mfJson = Get-Content -Raw -Encoding UTF8 $mfSrc | ConvertFrom-Json
    $nodeProps = @($mfJson.nodes.PSObject.Properties)
    foreach ($np in $nodeProps) {
        $tm = [string]$np.Value
        $hdTmeshExpected++
        $tmSrc = Join-Path $mSrc $tm
        $tmDst = Join-Path $mDst $tm
        if (-not (Test-Path $tmSrc)) {
            Write-Error "Missing HD RV tmesh from manifest: $tmSrc"
            exit 1
        }
        Copy-Item $tmSrc $tmDst -Force
        if ((Get-Item $tmDst).Length -le 16) {
            Write-Error "Invalid/empty HD RV tmesh: $tmDst"
            exit 1
        }
        $hdTmeshOk++
    }

    $texProps = @($mfJson.textures.PSObject.Properties)
    foreach ($tp in $texProps) {
        $pn = [string]$tp.Value
        $hdPngExpected++
        $pnSrc = Join-Path $mSrc $pn
        $pnDst = Join-Path $mDst $pn
        if (-not (Test-Path $pnSrc)) {
            Write-Error "Missing HD RV texture from manifest: $pnSrc"
            exit 1
        }
        Copy-Item $pnSrc $pnDst -Force
        if ((Get-Item $pnDst).Length -le 0) {
            Write-Error "Empty HD RV texture: $pnDst"
            exit 1
        }
        $hdPngOk++
    }
    $hdModelOk++
}

Write-Host ("HD_RV_READY: {0} (models={1}/{2}, tmesh={3}/{4}, png={5}/{6})" -f `
    $dstHdRv, $hdModelOk, $hdModels.Count, $hdTmeshOk, $hdTmeshExpected, $hdPngOk, $hdPngExpected) -ForegroundColor Green

$srcHdFurn = Join-Path $kitRoot "assets_staging\hd_rv_furniture"
$dstHdFurn = Join-Path $outDir "assets\hd_rv_furniture"
$furnManifestSrc = Join-Path $srcHdFurn "manifest.json"
if (-not (Test-Path $furnManifestSrc)) {
    Write-Error "Missing HD RV furniture manifest.json: $furnManifestSrc"
    exit 1
}
if (Test-Path $dstHdFurn) {
    Remove-Item $dstHdFurn -Recurse -Force
}
New-Item -ItemType Directory -Path $dstHdFurn -Force | Out-Null
Copy-Item $furnManifestSrc (Join-Path $dstHdFurn "manifest.json") -Force

$furnAtlasName = "tex_furn_atlas.png"
$furnAtlasSrc = Join-Path $srcHdFurn $furnAtlasName
if (-not (Test-Path $furnAtlasSrc)) {
    Write-Error "Missing HD RV furniture atlas: $furnAtlasSrc"
    exit 1
}
Copy-Item $furnAtlasSrc (Join-Path $dstHdFurn $furnAtlasName) -Force
if ((Get-Item (Join-Path $dstHdFurn $furnAtlasName)).Length -le 0) {
    Write-Error "Empty HD RV furniture atlas: $furnAtlasSrc"
    exit 1
}

$furnJson = Get-Content -Raw -Encoding UTF8 $furnManifestSrc | ConvertFrom-Json
$furnTmeshOk = 0
$furnTmeshExpected = 0
foreach ($itemEntry in $furnJson.items) {
    $nodeList = @($itemEntry.nodes)
    foreach ($nodeName in $nodeList) {
        $nStr = [string]$nodeName
        $fTm = if ($nStr.EndsWith(".tmesh", [System.StringComparison]::OrdinalIgnoreCase)) { $nStr } else { "$nStr.tmesh" }
        $furnTmeshExpected++
        $fSrc = Join-Path $srcHdFurn $fTm
        $fDst = Join-Path $dstHdFurn $fTm
        if (-not (Test-Path $fSrc)) {
            Write-Error "Missing HD furniture tmesh: $fSrc"
            exit 1
        }
        Copy-Item $fSrc $fDst -Force
        if ((Get-Item $fDst).Length -le 16) {
            Write-Error "Invalid/empty HD furniture tmesh: $fDst"
            exit 1
        }
        $furnTmeshOk++
    }
}
Write-Host ("HD_RV_FURNITURE_READY: {0} (tmesh={1}/{2}, atlas=1/1)" -f `
    $dstHdFurn, $furnTmeshOk, $furnTmeshExpected) -ForegroundColor Green

$srcHdTurrets = Join-Path $kitRoot "assets_staging\hd_rv_turrets"
$dstHdTurrets = Join-Path $outDir "assets\hd_rv_turrets"
$turretManifestSrc = Join-Path $srcHdTurrets "manifest.json"
if (-not (Test-Path $turretManifestSrc)) {
    Write-Error "Missing HD RV turrets manifest.json: $turretManifestSrc"
    exit 1
}
if (Test-Path $dstHdTurrets) {
    Remove-Item $dstHdTurrets -Recurse -Force
}
New-Item -ItemType Directory -Path $dstHdTurrets -Force | Out-Null
Copy-Item $turretManifestSrc (Join-Path $dstHdTurrets "manifest.json") -Force

$turretJson = Get-Content -Raw -Encoding UTF8 $turretManifestSrc | ConvertFrom-Json
$turretTmeshOk = 0
$turretTmeshExpected = 0
$turretPngOk = 0
$turretPngExpected = 0
foreach ($tp in $turretJson.turrets.PSObject.Properties) {
    $td = $tp.Value
    $texFile = [string]$td.tex
    $turretPngExpected++
    $texSrc = Join-Path $srcHdTurrets $texFile
    $texDst = Join-Path $dstHdTurrets $texFile
    if (-not (Test-Path $texSrc)) {
        Write-Error "Missing HD turret texture: $texSrc"
        exit 1
    }
    Copy-Item $texSrc $texDst -Force
    if ((Get-Item $texDst).Length -le 0) {
        Write-Error "Empty HD turret texture: $texDst"
        exit 1
    }
    $turretPngOk++

    foreach ($partKey in @("base", "seat", "yaw", "barrel_l", "barrel_r")) {
        $partObj = $td.$partKey
        if ($null -ne $partObj) {
            $nStr = [string]$partObj.node
            $tmName = "$nStr.tmesh"
            $turretTmeshExpected++
            $tSrc = Join-Path $srcHdTurrets $tmName
            $tDst = Join-Path $dstHdTurrets $tmName
            if (-not (Test-Path $tSrc)) {
                Write-Error "Missing HD turret tmesh: $tSrc"
                exit 1
            }
            Copy-Item $tSrc $tDst -Force
            if ((Get-Item $tDst).Length -le 16) {
                Write-Error "Invalid/empty HD turret tmesh: $tDst"
                exit 1
            }
            $turretTmeshOk++
        }
    }
}
Write-Host ("HD_RV_TURRETS_READY: {0} (tmesh={1}/{2}, tex={3}/{4})" -f `
    $dstHdTurrets, $turretTmeshOk, $turretTmeshExpected, $turretPngOk, $turretPngExpected) -ForegroundColor Green

$srcRvUi = Join-Path $kitRoot "assets_staging\rv_ui"
$dstRvUi = Join-Path $outDir "assets\ui"
$expectedUiFiles = @(
    "rv_dash_bg_light.png", "rv_dash_bg_heavy.png",
    "rv_dash_frame_light.png", "rv_dash_frame_heavy.png",
    "rv_dash_tab_light.png", "rv_dash_tab_heavy.png",
    "rv_dash_needle_light.png", "rv_dash_needle_heavy.png",
    "rv_dash_ignition_off.png", "rv_dash_ignition_on.png",
    "rv_dash_lamp_off.png", "rv_dash_lamp_on.png",
    "rv_dash_hazard_off.png", "rv_dash_hazard_on.png",
    "rv_dash_icon_solar.png", "rv_dash_icon_music.png"
)
if (-not (Test-Path $srcRvUi)) {
    Write-Error "Missing RV Dashboard UI staging dir: $srcRvUi"
    exit 1
}
New-Item -ItemType Directory -Path $dstRvUi -Force | Out-Null
$rvUiOk = 0
foreach ($uf in $expectedUiFiles) {
    $uSrc = Join-Path $srcRvUi $uf
    $uDst = Join-Path $dstRvUi $uf
    if (-not (Test-Path $uSrc)) {
        Write-Error "Missing RV UI sprite: $uSrc"
        exit 1
    }
    Copy-Item $uSrc $uDst -Force
    if ((Get-Item $uDst).Length -le 0) {
        Write-Error "Empty RV UI sprite: $uDst"
        exit 1
    }
    $rvUiOk++
}
Write-Host ("RV_UI_READY: {0} ({1}/{2})" -f $dstRvUi, $rvUiOk, $expectedUiFiles.Count) -ForegroundColor Green

$srcRvSfx = Join-Path $kitRoot "assets_staging\rv_sfx"
$dstRvSfx = Join-Path $outDir "assets\sfx"
$expectedSfxFiles = @(
    "sfx_rv_turret_light_1.wav", "sfx_rv_turret_light_2.wav",
    "sfx_rv_turret_light_3.wav", "sfx_rv_turret_light_4.wav",
    "sfx_rv_turret_heavy_1.wav", "sfx_rv_turret_heavy_2.wav",
    "sfx_rv_turret_heavy_3.wav", "sfx_rv_turret_heavy_4.wav"
)
$rvSfxOk = 0
if (Test-Path $srcRvSfx) {
    New-Item -ItemType Directory -Path $dstRvSfx -Force | Out-Null
    foreach ($sf in $expectedSfxFiles) {
        $sSrc = Join-Path $srcRvSfx $sf
        $sDst = Join-Path $dstRvSfx $sf
        if ((Test-Path $sSrc) -and (Get-Item $sSrc).Length -gt 1000) {
            Copy-Item $sSrc $sDst -Force
            $rvSfxOk++
        }
    }
}
if ($rvSfxOk -eq $expectedSfxFiles.Count) {
    Write-Host ("RV_SFX_READY: {0} ({1}/{2})" -f $dstRvSfx, $rvSfxOk, $expectedSfxFiles.Count) -ForegroundColor Green
} else {
    Write-Host ("RV_SFX_PENDING: {0} ({1}/{2})" -f $dstRvSfx, $rvSfxOk, $expectedSfxFiles.Count) -ForegroundColor Yellow
}
