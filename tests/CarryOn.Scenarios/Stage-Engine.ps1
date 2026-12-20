# Stages the Vintage Story assemblies a built scenario assembly needs, into one
# output directory. Dot-source this from run-tests.ps1 / run-versions.ps1:
#
#   . (Join-Path $PSScriptRoot "Stage-Engine.ps1")
#   Stage-EngineDeps -Install $env:VINTAGE_STORY -OutputDir $scenarioOut
#
# Why it exists: every VintageStory reference in the scenario project is
# `<Private>false</Private>` (the engine must be the one that is actually running,
# not a stale copy under test\bin). MSBuild therefore resolves them at compile
# time and copies nothing, so a freshly-built output directory has **no engine
# assemblies at all**. Two failure modes follow, and both are actively
# misleading:
#
#   1. nothing staged  -> "could not find dependent assembly 'VintagestoryAPI,
#      Version=x.y.z'" and the run discovers **zero** tests, which reads as
#      "all green, nothing to do";
#   2. the WRONG version staged -> the engine host boots against a mismatched
#      VintagestoryAPI and every row in every class fails in ~80 ms, which reads
#      as a catastrophic regression.
#
# Neither is a CarryOn defect, so the runners stage the current install's
# assemblies explicitly instead of relying on whatever a previous run left
# behind.
#
# Overwrite-only staging is sufficient while consecutive stages come from the
# same engine line, but a sweep that alternates engines across the VS 1.23 API
# fork needs more: whatever differs between the two installs' file sets or
# contents stays behind, and a mixed output dir (one engine's dll beside the
# other's pdb) kills the server boot with an opaque TypeInitializationException
# in LoggerBase..cctor (observed: a 1.23.0-pre.4 pdb over a 1.22.7 dll). So
# each stage first removes exactly the files the previous stage recorded in a
# manifest, then copies, then byte-verifies the dll+pdb pair the boot actually
# loads - a copy that silently failed fails HERE, with a readable message.
function Stage-EngineDeps {
    param(
        [Parameter(Mandatory = $true)][string]$Install,
        [Parameter(Mandatory = $true)][string]$OutputDir
    )

    if (-not (Test-Path -LiteralPath $Install)) {
        Write-Error "VintageStory install '$Install' does not exist."
        exit 1
    }
    if (-not (Test-Path -LiteralPath $OutputDir)) {
        New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null
    }

    # Remove exactly what the previous stage left behind (see the header):
    # the manifest records the files that stage copied into this directory;
    # nothing else here (mod assemblies, test host, harness) is ever touched.
    $manifest = Join-Path $OutputDir ".engine-stage-manifest.txt"
    if (Test-Path -LiteralPath $manifest) {
        $stale = @(Get-Content -LiteralPath $manifest | Where-Object { $_ })
        foreach ($name in $stale) {
            $path = Join-Path $OutputDir $name
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
        }
    }

    # Top-level engine assemblies (VintagestoryAPI/Lib/Vintagestory/Server), plus
    # their .pdbs. The pdbs are NOT optional: the game's logger derives source
    # paths from pdb debug info during static initialization, so a VintagestoryAPI.dll
    # without VintagestoryAPI.pdb boots into an opaque TypeInitializationException
    # (NullReferenceException in LoggerBase..cctor). Atlas preflights for this and
    # refuses to start, but the underlying reason is worth stating here.
    Copy-Item -Path (Join-Path $Install "*.dll") -Destination $OutputDir -Force
    Copy-Item -Path (Join-Path $Install "*.pdb") -Destination $OutputDir -Force

    # Lib: the native payloads (libSkiaSharp, cairo, OpenTK) plus the managed
    # third-party assemblies the mod resolves at runtime. Missing natives do not
    # fail at load - they fail in a finalizer, aborting the whole test run.
    Copy-Item -Path (Join-Path $Install "Lib\*.dll") -Destination $OutputDir -Force

    $apiPdb = Join-Path $OutputDir "VintagestoryAPI.pdb"
    if (-not (Test-Path -LiteralPath $apiPdb)) {
        Write-Error "VintagestoryAPI.pdb was not staged into '$OutputDir' from '$Install'."
        exit 1
    }

    # The two gameplay mods the scenarios instantiate real block entities from.
    foreach ($mod in @("VSEssentials.dll", "VSSurvivalMod.dll")) {
        $path = Join-Path $Install "Mods\$mod"
        if (Test-Path -LiteralPath $path) {
            Copy-Item -LiteralPath $path -Destination (Join-Path $OutputDir $mod) -Force
        } else {
            Write-Error "'$mod' not found under '$Install\Mods'."
            exit 1
        }
    }

    # Record what this stage owns, so the next stage can remove exactly this
    # set before copying its own (engines differ in file sets and contents;
    # overwrite alone leaves the previous engine's files behind).
    $stagedNames = @(
        (Get-ChildItem -Path (Join-Path $Install "*.dll") -File | ForEach-Object Name)
        (Get-ChildItem -Path (Join-Path $Install "*.pdb") -File | ForEach-Object Name)
        (Get-ChildItem -Path (Join-Path $Install "Lib\*.dll") -File | ForEach-Object Name)
    ) + @("VSEssentials.dll", "VSSurvivalMod.dll")
    Set-Content -LiteralPath $manifest -Value $stagedNames

    # Byte-verify the pair the boot actually loads: a copy that silently
    # failed must fail here with a readable message, not inside the game's
    # static initialization (the LoggerBase..cctor TypeInitializationException
    # a mismatched or missing pdb produces is opaque at the failure site).
    foreach ($name in @("VintagestoryAPI.dll", "VintagestoryAPI.pdb")) {
        $srcHash = (Get-FileHash -LiteralPath (Join-Path $Install $name)).Hash
        $outHash = (Get-FileHash -LiteralPath (Join-Path $OutputDir $name)).Hash
        if ($srcHash -ne $outHash) {
            Write-Error "'$name' staged into '$OutputDir' is not byte-identical to the copy in '$Install' - the boot would mix engines. Delete it and re-stage."
            exit 1
        }
    }

    # Guard the pair against external re-staging: a test session brokered by
    # the VS Code C# Dev Kit (or any process carrying a different engine's
    # environment) has been observed overwriting the freshly staged,
    # byte-verified VintagestoryAPI.pdb with ITS engine's copy while a run
    # boots - the mixed dll/pdb pair then kills every boot in
    # LoggerBase..cctor (TypeInitializationException, ~100 ms per row), even
    # in a fresh private output directory. The boot only ever READS the pair,
    # so mark both files read-only: a plain file write fails silently
    # against the attribute (verified: with the pair read-only, the
    # previously failing boot sequence passes and the attribute survives).
    # The manifest clean above removes these with Remove-Item -Force, and
    # Copy-Item -Force re-stages over read-only destinations, so the stage
    # cycle is self-consistent.
    foreach ($name in @("VintagestoryAPI.dll", "VintagestoryAPI.pdb")) {
        Set-ItemProperty -LiteralPath (Join-Path $OutputDir $name) -Name IsReadOnly -Value $true
    }

    $staged = (Get-ChildItem -LiteralPath $OutputDir -Filter "*.dll").Count
    Write-Host "  staged engine deps for $(Split-Path $Install -Leaf) into $OutputDir ($staged dlls)"
}
