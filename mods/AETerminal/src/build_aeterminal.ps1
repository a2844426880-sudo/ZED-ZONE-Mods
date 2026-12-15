# ASCII-only Roslyn build script for AETerminal (zero .NET SDK required)
param(
    [string]$OutDllOverride = "",
    [string[]]$DefineConstants = @()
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
$outDir   = Join-Path $gameRoot "Mods\AETerminal"
$defaultOutDll = Join-Path $outDir "AETerminal.dll"

$zedRunning = $null -ne (Get-Process ZEDZONE -ErrorAction SilentlyContinue)
$useOverride = -not [string]::IsNullOrWhiteSpace($OutDllOverride)

if ($zedRunning -and -not $useOverride) {
    Write-Error "ZEDZONE.exe is currently running! Close the game before building AETerminal.dll, or pass -OutDllOverride."
    exit 1
}

$outDll = if ($useOverride) { $OutDllOverride } else { $defaultOutDll }
$outDllParent = Split-Path -Parent $outDll
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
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

Get-ChildItem (Join-Path $gameRoot "BepInEx\interop\*.dll") | ForEach-Object { Add-Ref $_.FullName }

$csFiles = Get-ChildItem $srcDir -Filter "*.cs" | Sort-Object Name
if ($csFiles.Count -eq 0) {
    Write-Error "No .cs files found in $srcDir"
    exit 1
}

$parseOpts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::Latest)
if ($DefineConstants -and $DefineConstants.Count -gt 0) {
    $parseOpts = $parseOpts.WithPreprocessorSymbols($DefineConstants)
}
$trees = [System.Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
foreach ($f in $csFiles) {
    $text = [System.IO.File]::ReadAllText($f.FullName, [System.Text.Encoding]::UTF8)
    $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text, $parseOpts, $f.FullName, [System.Text.Encoding]::UTF8))
}

$compOpts = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).
    WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release).
    WithAllowUnsafe($true).
    WithPlatform([Microsoft.CodeAnalysis.Platform]::X64)

$comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create("AETerminal", $trees.ToArray(), $refs, $compOpts)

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
    if (Test-Path $outDll) { Remove-Item $outDll -Force -ErrorAction SilentlyContinue }
    Write-Error "Compilation produced $($warnings.Count) warnings (0 warnings required)."
    exit 1
}

Write-Host ("BUILD_SUCCEEDED: {0} ({1} bytes, {2} warnings)" -f $outDll, (Get-Item $outDll).Length, $warnings.Count) -ForegroundColor Green

# Stage-3: Embedded LibCpp2IL + Iced Binary Harmony Safety Gate
Write-Host "==> Running Stage-3 LibCpp2IL + Iced Binary Harmony Gate on $outDll..." -ForegroundColor Cyan
$coreDir = Join-Path $gameRoot "BepInEx\core"
$metaFile = Join-Path $gameRoot "ZEDZONE_Data\il2cpp_data\Metadata\global-metadata.dat"
$gaFile = Join-Path $gameRoot "GameAssembly.dll"
if ((Test-Path $metaFile) -and (Test-Path $gaFile) -and (Test-Path (Join-Path $coreDir "LibCpp2IL.dll")) -and (Test-Path (Join-Path $coreDir "Iced.dll")) -and (Test-Path (Join-Path $coreDir "Mono.Cecil.dll"))) {
    foreach ($depName in @("AssetRipper.Primitives.dll", "LibCpp2IL.dll", "Iced.dll", "Mono.Cecil.dll")) {
        $depPath = Join-Path $coreDir $depName
        if (Test-Path $depPath) { [void][System.Reflection.Assembly]::LoadFrom($depPath) }
    }
    if (-not ([System.Management.Automation.PSTypeName]'AETerminalBinaryHarmonyGate').Type) {
        $gateCode = @'
using System;
using System.IO;
using System.Collections.Generic;
using LibCpp2IL;
using AssetRipper.Primitives;
using Iced.Intel;
using Mono.Cecil;

public static class AETerminalBinaryHarmonyGate {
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
                        else if (a2 != null && a2.ToString() == "2") {
                            tn = "set_" + tn;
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
                                string expShort = explicitArgTypes[i].Name.Split('`')[0].TrimEnd('&');
                                string curShort = cm.Parameters[i].ParameterType.Name.Split('`')[0].TrimEnd('&');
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
                                Console.WriteLine("  [BIN_ERR] Dobby jcc/jmp short in first 6 bytes: " + pm.Name + " -> " + key + " @ 0x" + va.ToString("x") + " | " + string.Join("; ", insns));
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
    $binViolations = [AETerminalBinaryHarmonyGate]::Verify($gameRoot, $outDll)
    if ($binViolations -gt 0) {
        if (Test-Path $outDll) { Remove-Item $outDll -Force -ErrorAction SilentlyContinue }
        Write-Error "BINARY_HARMONY_GATE_FAILED ($binViolations violations)"
        exit 1
    }
    Write-Host "BINARY_HARMONY_GATE_PASSED (0 violations)" -ForegroundColor Green
}
else {
    if (Test-Path $outDll) { Remove-Item $outDll -Force -ErrorAction SilentlyContinue }
    Write-Error "BINARY_HARMONY_GATE_FAILED (missing LibCpp2IL/Iced/Mono.Cecil/GameAssembly/global-metadata)"
    exit 1
}
