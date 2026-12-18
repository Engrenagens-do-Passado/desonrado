# Desonrado opening checks

The local mission list names the tower, the prison and the sewers. The opening check follows those entries and distinguishes a package reference from a timed mission transition.

## Build and run the synthetic tests

Use the .NET 9 SDK and a sibling checkout of [Demake Harness](https://github.com/Engrenagens-do-Passado/demake-harness). Run the commands from the game project's root in PowerShell. Set `$work` to a fresh private directory outside both repositories. In Sweet Storage environments, use the absolute path returned by your lease. The tests do not need a game installation.

~~~powershell
$project = (Get-Location).Path
$env:TEMP = $env:TMP = $env:TMPDIR = $work
$env:DOTNET_PROCESSOR_COUNT = '1'
dotnet build "tests/OpeningEvidence/OpeningEvidence.Tests.csproj" -c Release -m:1 --disable-build-servers --artifacts-path "$work/sdk"
$tool = "$work/sdk/bin/OpeningEvidence/release/OpeningEvidence.dll"
dotnet "$work/sdk/bin/OpeningEvidence.Tests/release/OpeningEvidence.Tests.dll" "$work/synthetic"
~~~

For a different checkout layout, add `"-p:Ue3HarnessRoot=$harnessRoot"` to the build and use that checkout's CLI project below. The project references the shared C# library in `helengine.demake.unreal3`.

## Check a local installation

~~~powershell
dotnet build ../demake-harness/src/Ue3Harness/Ue3Harness.csproj -c Release -m:1 --disable-build-servers --artifacts-path "$work/shared"
$harness = "$work/shared/bin/Ue3Harness/release/ue3-harness.dll"
dotnet $harness steam --app 205100
~~~

Set `$installation` to the absolute installation directory from the manifest. Check that the download is complete. Use a new output path for every run. A table scan with exit code 2 has gaps. Review the inventory before running the game-specific checks.

~~~powershell
dotnet $harness acervo --modo tabelas --raiz $project --alvos "$project/settings/source.json" --destino "$work/tables"
$inventory = "$work/tables/dishonored.files.jsonl"
dotnet $tool $installation $inventory "$project/settings/opening-evidence.json" "$work/opening.json"
~~~

## Reading the results

The rule file selects the Tower, Prison and Sewers families. It also lists configuration paths and search terms. The tool reads these files as strict UTF-8, records line numbers and hashes, and reports unmatched rules. It checks the inventory hash and verifies each selected package and expanded table against its recorded proof. Rebuild the inventory to include new files.

`ImportedPackages` covers direct root imports. `EventCandidates` includes `Sequence` and classes containing `SeqAct` or `SeqEvent`. Mission declarations and event names cannot establish the route taken or its timing. Serialized links and streaming behavior require separate checks.

Exit code 2 is expected while event and timing coverage is incomplete, even if every table passes. Code 1 indicates a failure and 3 means no packages matched. The tests exercise path containment, configuration provenance, ancestry, direct imports, filters, missing proof, changed sources and incompatible versions.

Keep personal reports, game files, inputs, recordings and build artifacts out of Git.
