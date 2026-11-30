# Compiles src\*.cs into out\BlackBox.dll with the Roslyn compiler bundled in PowerShell 7.
# Usage: pwsh -File build.ps1 [-Install]   (-Install copies the DLL + viewer into SPT; game must be closed)
param([switch]$Install, [string]$Spt = 'F:\SPT-Installer')
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$ca = "$PSHOME\Microsoft.CodeAnalysis.dll"; $cs = "$PSHOME\Microsoft.CodeAnalysis.CSharp.dll"
Add-Type -IgnoreWarnings -WarningAction SilentlyContinue -ReferencedAssemblies $ca, $cs, 'System.Collections', 'System.Collections.Immutable', 'System.Linq', 'System.Runtime', 'System.IO', 'netstandard' -TypeDefinition @'
using System; using System.IO; using System.Linq; using System.Collections.Generic;
using Microsoft.CodeAnalysis; using Microsoft.CodeAnalysis.CSharp;
public static class BBBuild {
  public static string[] Run(string[] sources, string[] refDirs, string outPath) {
    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var refs = new List<MetadataReference>();
    foreach (var d in refDirs) foreach (var f in Directory.GetFiles(d, "*.dll"))
      if (seen.Add(Path.GetFileName(f))) { try { refs.Add(MetadataReference.CreateFromFile(f)); } catch {} }
    var opts = new CSharpParseOptions(LanguageVersion.CSharp9);
    var trees = sources.Select(s => CSharpSyntaxTree.ParseText(File.ReadAllText(s), opts, s));
    var comp = CSharpCompilation.Create(Path.GetFileNameWithoutExtension(outPath), trees, refs,
      new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release));
    var result = comp.Emit(outPath);
    return result.Diagnostics.Where(x => x.Severity >= DiagnosticSeverity.Warning).Select(x => x.ToString()).ToArray();
  }
}
'@ 3>$null
New-Item -ItemType Directory -Force "$here\out" | Out-Null
$dll = "$here\out\BlackBox.dll"
$diag = [BBBuild]::Run((Get-ChildItem "$here\src" -Filter *.cs).FullName,
  @("$Spt\EscapeFromTarkov_Data\Managed", "$Spt\BepInEx\core"), $dll)
$diag | ForEach-Object { $_ }
if ($diag -match ': error ') { Remove-Item $dll -ErrorAction SilentlyContinue; throw 'Build failed' }
Copy-Item "$here\viewer\viewer.html" "$here\out\viewer.html" -Force
"Built $dll"
if ($Install) {
  $dest = "$Spt\BepInEx\plugins\BlackBox"
  New-Item -ItemType Directory -Force $dest | Out-Null
  Copy-Item "$here\out\BlackBox.dll", "$here\out\viewer.html" $dest -Force
  "Installed to $dest"
}
