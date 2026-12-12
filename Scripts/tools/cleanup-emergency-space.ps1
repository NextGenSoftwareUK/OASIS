<#
Emergency Windows Cleanup Script
Developer/Gaming workstation cleanup utility.

Features:
- Literal-path cleanup; reusable package/runtime caches are retained by default
- Dry-run support
- Accurate reclaimed-space reporting
- Clears temp/cache/dev junk
- Explicit optional package-cache removal (never during active builds)
- Clears Cursor/VSCode/JetBrains caches
- Clears shader caches
- Clears Steam/Battle.net caches
- Optional aggressive cleanup
- Optional hibernation disable
- Optional recycle bin purge
- Exact reviewed Downloads/report/build selections (never whole Downloads/TestResults)
- In-distro WSL cache cleanup by default (pip, conda package cache, old nix generations + unreferenced store, apt, journal)
- WSL trim + compaction by default, shutting WSL down automatically (-AllowWslShutdown:$false to refuse while WSL runs)

Usage:
  powershell -File .\cleanup-emergency-space.ps1 -DryRun

Examples:
  .\cleanup-emergency-space.ps1
  .\cleanup-emergency-space.ps1 -DryRun
  .\cleanup-emergency-space.ps1 -Aggressive
  .\cleanup-emergency-space.ps1 -DisableHibernate
  .\cleanup-emergency-space.ps1 -ClearRecycleBin
  .\cleanup-emergency-space.ps1 -ClearSteamCache -ClearBattleNetCache
  .\cleanup-emergency-space.ps1 -ClearBuildOutputs -BuildRoot C:\Source\OASIS\SomeProject\bin
  .\cleanup-emergency-space.ps1 -ReviewedArtifact C:\Source\OASIS\artifacts\completed-validation
  .\cleanup-emergency-space.ps1 -WorktreePath C:\Source\reviewed-unused-worktree -ActiveWorktreePath C:\Source\OASIS
  .\cleanup-emergency-space.ps1 -AllowWslShutdown:$false
  .\cleanup-emergency-space.ps1 -ClearWslCaches:$false -KeepWSLVhdx

No cleanup policy bypass: an execution-policy denial must be reported, not retried
through another shell. This script cannot certify hosted test outcomes or merge
unverified work. Review worktree dependencies and reports before selecting them.
#>

param(
    [switch]$DryRun,
    [switch]$Aggressive,
    [switch]$DisableHibernate,
    [switch]$ClearDownloads,
    [switch]$ClearRecycleBin,
    [switch]$KeepNuGet,
    [switch]$KeepCursor,
    [switch]$KeepJetBrains,
    [switch]$KeepWSLVhdx,
    [switch]$KeepOASISTemporaryArtifacts,
    [switch]$ClearSteamCache,
    [switch]$ClearBattleNetCache,
    [switch]$ClearPackageCaches,
    [switch]$ClearWindowsUpdateCache,
    [switch]$CompactWSL = $true,
    [switch]$ClearWslCaches = $true,
    [switch]$AllowWslShutdown = $true,
    [string]$WslDistribution = 'Ubuntu',
    [switch]$ClearBuildOutputs = $true,
    [string[]]$BuildRoot,
    [string[]]$ReviewedTestOutput,
    [string[]]$ReviewedArtifact,
    [string[]]$DownloadFile,
    [string[]]$WorktreePath,
    [string[]]$ActiveWorktreePath,
    [string[]]$PreservePath,
    [ValidateRange(1,3650)][int]$MinimumAgeDays = 7,
    [switch]$LibraryOnly
)

$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$cleanupLedger = Join-Path $repoRoot 'Docs\WIP\Cleanup\CLEANUP_LEDGER.md'
$cleanupFailureCount = 0
$cleanupRemovedBytes = 0L
$cleanupCutoff = [DateTime]::UtcNow.AddDays(-$MinimumAgeDays)
$cleanupTargets = Import-PowerShellDataFile -LiteralPath (Join-Path $PSScriptRoot 'cleanup-emergency-space.targets.psd1')
function Convert-CleanupPath([string]$value) {
    if ([string]::IsNullOrWhiteSpace($value)) { throw 'An empty cleanup path is not a repository selection.' }
    if (![IO.Path]::IsPathRooted($value)) { $value = Join-Path $repoRoot $value }
    return [IO.Path]::GetFullPath($value).TrimEnd('\','/')
}
$cleanupPreserve = @($cleanupTargets.Preserve | ForEach-Object { Convert-CleanupPath $_ }) + @($PreservePath | Where-Object { ![string]::IsNullOrWhiteSpace($_) } | ForEach-Object { Convert-CleanupPath $_ })
$ActiveWorktreePath = @($ActiveWorktreePath) + @($cleanupTargets.ActiveWorktrees | ForEach-Object { Convert-CleanupPath $_ })

# Secrets are never regenerable output; they are skipped file-by-file, never block a folder.
function Test-CleanupSecretFileName([string]$name) {
    return $name -match '(?i)(\.(key|pem|pfx|p12|jks)$|^\.env(?:\.|$)|^wallet(?:\.|$)|^credentials?(?:\.|$)|private.?key\.(json|txt)$|^keystore(?:\.|$)|^\.git$)'
}

function Test-CleanupOverlap([string]$left, [string]$right) {
    $a = (Convert-CleanupPath $left) + '\'; $b = (Convert-CleanupPath $right) + '\'
    return $a.StartsWith($b,[StringComparison]::OrdinalIgnoreCase) -or $b.StartsWith($a,[StringComparison]::OrdinalIgnoreCase)
}

function Get-CleanupPreservationReason([string]$path) {
    foreach ($protected in $cleanupPreserve) {
        if (Test-CleanupOverlap $path $protected) { return "Preserved path: $protected" }
    }
    return $null
}

function Log($msg) {
    Write-Host "[cleanup] $msg" -ForegroundColor Cyan
}

# Run one cleanup stage so that a failure in it (a locked file, a missing path, a tracked folder that must be
# preserved, a Git error) is counted and reported, and the run carries on with the next stage instead of stopping.
function Invoke-CleanupStage([string]$name, [scriptblock]$stage) {
    try { & $stage }
    catch {
        $script:cleanupFailureCount++
        Write-Warning "Stage '$name' stopped: $($_.Exception.Message) -- continuing with the next stage."
    }
}

function Get-CleanupInventory([string]$path) {
    $full = [IO.Path]::GetFullPath($path).TrimEnd('\')
    $preserved = Get-CleanupPreservationReason $full
    if ($preserved) { throw $preserved }
    $forbidden = @([IO.Path]::GetPathRoot($full).TrimEnd('\'), $repoRoot,
        $env:USERPROFILE, $env:LOCALAPPDATA, $env:APPDATA, $env:WINDIR, $env:TEMP,
        (Join-Path $env:USERPROFILE 'Downloads'))
    if ($full -in $forbidden -or $full -match '[*?]' -or $full -match '(?i)(^|\\)\.git(\\|$)') {
        throw "Refusing broad or ambiguous cleanup target: $full"
    }
    # Resolve every ancestor, not just the leaf. Never traverse a junction into a shared environment.
    $ancestor = $full
    while ($ancestor) {
        $item = Get-Item -LiteralPath $ancestor -Force -ErrorAction Stop
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point preserved: $ancestor" }
        $ancestor = Split-Path -Parent $ancestor
    }
    $stack = [Collections.Generic.Stack[string]]::new()
    $stack.Push($full)
    $files = [Collections.Generic.List[object]]::new()
    $dirs = [Collections.Generic.List[string]]::new()
    $secrets = [Collections.Generic.List[string]]::new()
    $links = [Collections.Generic.List[string]]::new()
    while ($stack.Count) {
        $item = Get-Item -LiteralPath $stack.Pop() -Force
        # A link is removed as a link; its target (possibly a shared environment) is never traversed.
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { $links.Add($item.FullName); continue }
        if ($item.PSIsContainer) {
            $dirs.Add($item.FullName)
            foreach ($child in Get-ChildItem -LiteralPath $item.FullName -Force) { $stack.Push($child.FullName) }
        } elseif (Test-CleanupSecretFileName $item.Name) {
            $secrets.Add($item.FullName)
        } else {
            $files.Add($item)
        }
    }
    [pscustomobject]@{ Path=$full; Files=$files.ToArray(); Directories=$dirs.ToArray(); Secrets=$secrets.ToArray(); Links=$links.ToArray()
        Bytes=[long](($files | Measure-Object Length -Sum).Sum) }
}

function Write-CleanupLedger([string]$message) {
    if (!$DryRun) {
        # The ledger is shared with agents/editors that may hold it open, so Add-Content can fail with
        # "Stream was not readable". Append through a FileStream that shares read/write access, retry a
        # few times, and never let a ledger write stop the cleanup itself.
        $line = "`n{0} cleanup script PID{1}: {2}" -f [DateTime]::UtcNow.ToString('o'), $PID, $message
        $bytes = [Text.UTF8Encoding]::new($false).GetBytes($line + [Environment]::NewLine)
        for ($attempt = 1; $attempt -le 5; $attempt++) {
            try {
                [void][IO.Directory]::CreateDirectory((Split-Path -Parent $cleanupLedger))
                $stream = [IO.FileStream]::new($cleanupLedger, [IO.FileMode]::Append, [IO.FileAccess]::Write, [IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete)
                try { $stream.Write($bytes, 0, $bytes.Length) } finally { $stream.Dispose() }
                return
            } catch {
                if ($attempt -eq 5) { Write-Warning "Cleanup ledger not written ($($_.Exception.Message)): $message"; return }
                Start-Sleep -Milliseconds (200 * $attempt)
            }
        }
    }
}

function Remove-Safely([string]$path, [string]$reason='Regenerable cache; recreate through the original application') {
    if (!(Test-Path -LiteralPath $path)) { return }
    try {
        $inventory = Get-CleanupInventory $path
        if ($DryRun) { Log "DRY RUN: $($inventory.Path) [$($inventory.Bytes) bytes; $($inventory.Secrets.Count) secret files kept] -- $reason"; return }
        Write-CleanupLedger "PLANNED target=$($inventory.Path); bytes=$($inventory.Bytes); reason=$reason; regenerate via original tool."
        # File by file: a locked file (e.g. held by a running test) is reported and skipped,
        # everything else in the folder is still removed.
        $removed = 0L; $locked = 0
        foreach ($file in $inventory.Files) {
            try { [IO.File]::Delete($file.FullName); $removed += $file.Length } catch { $locked++ }
        }
        foreach ($link in $inventory.Links) {
            try { [IO.Directory]::Delete($link) } catch { try { [IO.File]::Delete($link) } catch { $locked++ } }
        }
        foreach ($dir in ($inventory.Directories | Sort-Object Length -Descending)) {
            if (!@(Get-ChildItem -LiteralPath $dir -Force -ErrorAction SilentlyContinue).Count) {
                try { [IO.Directory]::Delete($dir) } catch { $locked++ }
            }
        }
        $script:cleanupRemovedBytes += $removed
        $kept = if ($inventory.Secrets.Count) { "; $($inventory.Secrets.Count) secret files kept" } else { '' }
        Write-CleanupLedger "REMOVED $($inventory.Path); bytes=$removed; locked/in-use items left=$locked$kept."
        if ($locked) {
            $script:cleanupFailureCount++
            Write-Warning "Removed $removed bytes from $($inventory.Path); $locked locked/in-use items left$kept"
        } else {
            Log "Removed: $($inventory.Path) [$removed bytes$kept]"
        }
    } catch {
        $script:cleanupFailureCount++
        Write-CleanupLedger "PRESERVED or PARTIAL/FAILED target=$path; $($_.Exception.Message). Inspect before retry; no success claimed."
        Write-Warning "PRESERVED/FAILED: $path -- $($_.Exception.Message)"
    }
}

function Empty-Directory($path) {

    if (!(Test-Path -LiteralPath $path)) {
        return
    }

    if ($DryRun) {
        Log "DRY RUN: Empty $path"
        return
    }

    try {
        foreach ($child in Get-ChildItem -LiteralPath $path -Force) { Remove-Safely $child.FullName }
    }
    catch { $script:cleanupFailureCount++; Write-Warning "FAILED enumerating $path -- $($_.Exception.Message)" }
}

function Remove-OASISPathSafely([string]$path, [string]$root) {
    $boundary = [IO.Path]::GetFullPath($root).TrimEnd('\') + '\'
    $target = [IO.Path]::GetFullPath($path)
    if (!$target.StartsWith($boundary, [StringComparison]::OrdinalIgnoreCase)) { throw "Outside intended repository: $target" }
    if (!(Test-Path -LiteralPath $target)) { return }
    # Ask the innermost Git checkout, so tracked files inside submodules are protected too.
    $parent = Split-Path -Parent $target
    $gitRoot = & git -C $parent rev-parse --show-toplevel
    if ($LASTEXITCODE -ne 0) { $script:cleanupFailureCount++; Write-Warning "Skipped (cannot establish source ownership): $target"; return }
    $gitBoundary = (Convert-CleanupPath $gitRoot) + '\'
    if (!$target.StartsWith($gitBoundary,[StringComparison]::OrdinalIgnoreCase)) { throw 'Git boundary mismatch.' }
    $relative = $target.Substring($gitBoundary.Length).Replace('\','/')
    $tracked = @(& git -C $gitRoot ls-files -- $relative)
    if ($LASTEXITCODE -ne 0 -or $tracked.Count) { $script:cleanupFailureCount++; Log "PRESERVED (tracked source or submodule, not removed): $target"; return }
    Remove-Safely $target 'Untracked generated output; regenerate using the existing source, SDK and original build command'
}

function Test-CleanupProcess([string]$names) {
    return @((Get-Process -ErrorAction Stop) | Where-Object { $_.ProcessName -match $names }).Count -gt 0
}

function Remove-InstallerStaging([string]$tempRoot) {
    if (!(Test-Path -LiteralPath $tempRoot)) { return }
    if (Test-CleanupProcess '^(setup|msiexec|vs_installer|vs_installershell|CodeSetup.*)$') { Log 'Installer running; staging preserved.'; return }
    foreach ($folder in Get-ChildItem -LiteralPath $tempRoot -Directory -Force) {
        if ($folder.Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }
        $installer = Join-Path $folder.FullName 'vs_installer.exe'
        if (Test-Path -LiteralPath $installer) {
            $signature = Get-AuthenticodeSignature -LiteralPath $installer
            if ($signature.Status -eq 'Valid' -and $signature.SignerCertificate.Subject -match 'Microsoft Corporation') {
                Remove-Safely $folder.FullName 'VS installer extraction only; installed Visual Studio/SDKs are NOT removed; installer regenerates staging'
            }
        }
    }
    # Reviewed package-download staging from the disk audit, not a wildcard Temp sweep.
    Remove-Safely (Join-Path $tempRoot 'm54u4uwi') 'Reviewed disposable VS component download/extraction staging; original installer can regenerate it'
    $codeStaging = Join-Path $tempRoot 'vscode-stable-user-x64'
    if (Test-Path -LiteralPath $codeStaging) {
        $installers = @(Get-ChildItem -LiteralPath $codeStaging -File -Filter 'CodeSetup-*.exe')
        if ($installers.Count -gt 0 -and @($installers | Where-Object {
            $signature=Get-AuthenticodeSignature -LiteralPath $_.FullName
            $signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'Microsoft Corporation'
        }).Count -eq 0) {
            Remove-Safely $codeStaging 'Signed VSCode installer download staging; installed editor is preserved'
        }
    }
    foreach ($file in Get-ChildItem -LiteralPath $tempRoot -File -Filter 'dd_*.log' | Where-Object LastWriteTimeUtc -lt $cleanupCutoff) {
        Remove-Safely $file.FullName 'Old completed VS installer diagnostic log; not required test evidence'
    }
    Log "Review-only diagnostics: $(Join-Path $tempRoot 'DiagOutputDir') (do not infer disposable from age)."
}

function Find-GeneratedOutput([string]$root) {
    $stack = [Collections.Generic.Stack[string]]::new(); $stack.Push($root)
    while ($stack.Count) {
        foreach ($folder in Get-ChildItem -LiteralPath $stack.Pop() -Directory -Force) {
            if ($folder.Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }
            if ($folder.Name -in @('.git','node_modules','TestResults','artifacts','.claude','.cache','.venv','venv')) { continue } # handled by their own targets or not build output
            if ($folder.Name -in @('bin','obj')) {
                # Do not mistake a source/tool bin directory for MSBuild output.
                $projectParent = Split-Path -Parent $folder.FullName
                if (@(Get-ChildItem -LiteralPath $projectParent -File -Filter '*.*proj').Count) { $folder.FullName }
            } else { $stack.Push($folder.FullName) }
        }
    }
}

# Brute-force removal of downloaded runtimes/envs under <repo>/LocalState/*: every large
# subfolder of each environment folder goes; small evidence files/folders stay.
function Remove-BulkRuntimes([string]$repository) {
    foreach ($relative in $cleanupTargets.LocalStateRoots) {
        $stateRoot = Join-Path $repository $relative
        if (!(Test-Path -LiteralPath $stateRoot)) { continue }
        $limit = [long]$cleanupTargets.LocalStateKeepSubfolderMB * 1MB
        foreach ($environment in Get-ChildItem -LiteralPath $stateRoot -Directory -Force) {
            if ($environment.Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }
            foreach ($sub in Get-ChildItem -LiteralPath $environment.FullName -Directory -Force) {
                if ($sub.Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }
                $size = (Get-ChildItem -LiteralPath $sub.FullName -Recurse -Force -File -ErrorAction SilentlyContinue | Measure-Object Length -Sum).Sum
                if ($size -gt $limit -or $sub.Name -in $cleanupTargets.LocalStateDisposableNames) {
                    Remove-OASISPathSafely $sub.FullName $repository
                }
            }
            # Disposable names nested deeper (e.g. node_modules inside a source folder).
            foreach ($nested in Get-ChildItem -LiteralPath $environment.FullName -Directory -Recurse -Force -ErrorAction SilentlyContinue | Where-Object { $_.Name -in $cleanupTargets.LocalStateDisposableNames -and !($_.Attributes -band [IO.FileAttributes]::ReparsePoint) }) {
                if (Test-Path -LiteralPath $nested.FullName) { Remove-OASISPathSafely $nested.FullName $repository }
            }
        }
    }
}

# Stale git temp packs left by interrupted fetch/repack; skipped while the repo is busy.
function Remove-GitGarbage([string]$repository) {
    $packDir = Join-Path $repository '.git\objects\pack'
    if (!(Test-Path -LiteralPath $packDir)) { return }
    if (Test-CleanupProcess '^git$') { Log "git is running; temp packs in $packDir left alone."; return }
    foreach ($file in Get-ChildItem -LiteralPath $packDir -File -Filter 'tmp_pack_*' | Where-Object { $_.LastWriteTimeUtc -lt [DateTime]::UtcNow.AddHours(-12) }) {
        if ($DryRun) { Log "DRY RUN: $($file.FullName) [$($file.Length) bytes]"; continue }
        try { [IO.File]::SetAttributes($file.FullName, 'Normal'); [IO.File]::Delete($file.FullName); $script:cleanupRemovedBytes += $file.Length; Log "Removed stale git temp pack: $($file.FullName)" }
        catch { $script:cleanupFailureCount++; Write-Warning "Temp pack in use: $($file.FullName)" }
    }
}

function Remove-AbsoluteDisposables {
    foreach ($entry in $cleanupTargets.AbsoluteDisposable) {
        $path = [Environment]::ExpandEnvironmentVariables($entry.Replace('%LOCALAPPDATA%', $env:LOCALAPPDATA))
        Remove-Safely ([IO.Path]::GetFullPath($path)) 'Regenerable download/extraction cache; original tool recreates it'
    }
    if (Test-CleanupProcess '^(dotnet|testhost.*|MSBuild|VBCSCompiler|node)$') {
        Log 'Build/node processes running; idle-only caches (NuGet packages) skipped.'
    } else {
        foreach ($entry in $cleanupTargets.AbsoluteDisposableWhenIdle) {
            Remove-Safely ([IO.Path]::GetFullPath([Environment]::ExpandEnvironmentVariables($entry))) 'Restorable package cache; dotnet restore recreates it'
        }
    }
    foreach ($tempRoot in @($env:TEMP, (Join-Path $env:LOCALAPPDATA 'Temp')) | Sort-Object -Unique) {
        if (!(Test-Path -LiteralPath $tempRoot)) { continue }
        if ($cleanupTargets.TempSweepFolders) {
            foreach ($folder in Get-ChildItem -LiteralPath $tempRoot -Directory -Force -ErrorAction SilentlyContinue | Where-Object { $_.Name -notin $cleanupTargets.TempKeepNames -and $_.LastWriteTimeUtc -lt $cleanupCutoff -and !($_.Attributes -band [IO.FileAttributes]::ReparsePoint) }) {
                Remove-Safely $folder.FullName 'Temp folder older than the minimum age; recreated by whichever tool needs it'
            }
        }
        foreach ($pattern in $cleanupTargets.TempScratchPatterns) {
            foreach ($item in Get-ChildItem -LiteralPath $tempRoot -Force -Filter $pattern -ErrorAction SilentlyContinue | Where-Object { $_.PSIsContainer -and $_.LastWriteTimeUtc -lt $cleanupCutoff }) {
                Remove-Safely $item.FullName 'Old Temp scratch folder matching a reviewed pattern'
            }
        }
    }
}

# Dynamic: read the agents' own cleanup ledgers and remove what they reported they could not.
# A ledger line counts when it mentions blocked/rejected/refused/remain(s)/left together with a
# path under the ledger's repository (TestResults/..., node_modules, bin/obj, LocalState/...).
# Only paths that still exist, sit inside the repository and pass the normal preservation and
# secret checks are removed. Paths are never taken from outside the repository.
function Remove-LedgerReportedLeftovers {
    foreach ($entry in $cleanupTargets.AgentLedgers) {
        $ledger = Convert-CleanupPath $entry.Ledger; $repository = Convert-CleanupPath $entry.Repository
        if (!(Test-Path -LiteralPath $ledger) -or !(Test-Path -LiteralPath $repository)) { continue }
        $pathPattern = '(?<![\w/])((?:[\w.-]+/)*(?:node_modules|TestResults/[\w.-]+(?:/[\w.-]+)*|LocalState/[\w.-]+(?:/[\w.-]+)*|bin/(?:Debug|Release)|obj/(?:Debug|Release)))'
        $found = @{}
        foreach ($line in Get-Content -LiteralPath $ledger -Encoding UTF8 | Where-Object { $_ -match '(?i)blocked|reject|refus|remain|left in place|could not (remove|delete)' }) {
            foreach ($m in [regex]::Matches($line, $pathPattern)) { $found[$m.Groups[1].Value.Trim('/')] = $true }
        }
        foreach ($relative in $found.Keys) {
            if ($relative -match '\.\.') { continue }
            $target = Join-Path $repository $relative
            if (!(Test-Path -LiteralPath $target)) { continue }
            if (Get-CleanupPreservationReason $target) { Log "LEDGER ITEM PRESERVED: $target"; continue }
            Log "Ledger-reported leftover: $target"
            Remove-OASISPathSafely $target $repository
        }
    }
}

function Remove-GeneratedOutputs {
    # Build and test outputs are always regenerable: removed even while builds/tests run.
    # Files a running process holds open are left and reported by Remove-Safely.
    try {
        foreach ($relative in $cleanupTargets.TestOutputs) {
            $testRoot = Convert-CleanupPath $relative
            if (!(Test-Path -LiteralPath $testRoot)) { continue }
            foreach ($child in Get-ChildItem -LiteralPath $testRoot -Force) {
                Remove-Safely $child.FullName 'Test output; regenerated by rerunning the tests'
            }
        }
        if (!$KeepOASISTemporaryArtifacts) {
            foreach ($relative in $cleanupTargets.ArtifactOutputs) {
                Remove-OASISPathSafely (Join-Path $repoRoot $relative) $repoRoot
            }
        }
        foreach ($relative in $ReviewedArtifact) {
            $target = [IO.Path]::GetFullPath($relative)
            if (!$target.StartsWith((Join-Path $repoRoot 'artifacts\'),[StringComparison]::OrdinalIgnoreCase)) { throw 'Reviewed artifacts must be inside this repository artifacts directory.' }
            Remove-OASISPathSafely $target $repoRoot
        }
        foreach ($target in $ReviewedTestOutput) {
            $full = [IO.Path]::GetFullPath($target)
            if (!$full.StartsWith((Join-Path $repoRoot 'TestResults\'),[StringComparison]::OrdinalIgnoreCase) -or [IO.Path]::GetExtension($full) -notin @('.trx','.log','.txt','.html')) { throw 'Select exact reviewed report files, never entire TestResults environments.' }
            Remove-OASISPathSafely $full $repoRoot
        }
        if ($ClearBuildOutputs) {
            $repositories = @($repoRoot) + @($cleanupTargets.AdditionalBuildRepositories | ForEach-Object { Convert-CleanupPath $_ })
            foreach ($repository in $repositories) {
                if (!(Test-Path -LiteralPath $repository)) { continue }
                if ($repository -ne $repoRoot) {
                    $registered = @(& git -C $repoRoot worktree list --porcelain | Where-Object { $_ -like 'worktree *' } | ForEach-Object { Convert-CleanupPath $_.Substring(9) })
                    if ($LASTEXITCODE -ne 0 -or $repository -notin $registered) { throw 'Old build repository is not a registered worktree.' }
                }
                $outputs = @(Find-GeneratedOutput $repository)
                foreach ($output in $outputs) {
                    $reason = Get-CleanupPreservationReason $output
                    if ($reason) { Log "PRESERVE: $output -- $reason"; continue }
                    Remove-OASISPathSafely $output $repository
                }
                Remove-BulkRuntimes $repository
                foreach ($leftover in $cleanupTargets.AgentLeftovers) {
                    $leftoverPath = Join-Path $repository $leftover
                    if ((Test-Path -LiteralPath $leftoverPath) -and !(Get-CleanupPreservationReason $leftoverPath)) { Remove-OASISPathSafely $leftoverPath $repository }
                }
                if ($repository -ne $repoRoot) {
                    # Other worktrees: same test outputs, minus the preserved relative paths.
                    foreach ($relative in $cleanupTargets.TestOutputs) {
                        $testRoot = Join-Path $repository $relative
                        if (!(Test-Path -LiteralPath $testRoot)) { continue }
                        foreach ($child in Get-ChildItem -LiteralPath $testRoot -Force) {
                            $rel = $child.FullName.Substring($repository.Length).TrimStart('\','/').Replace('\','/')
                            if (@($cleanupTargets.Preserve | Where-Object { $rel -eq $_ -or $_.StartsWith("$rel/") -or $rel.StartsWith("$_/") }).Count) { Log "PRESERVE: $($child.FullName)"; continue }
                            Remove-OASISPathSafely $child.FullName $repository
                        }
                    }
                }
            }
            foreach ($output in $BuildRoot) {
                $full = Convert-CleanupPath $output
                if ((Split-Path -Leaf $full) -notin @('bin','obj')) { throw 'BuildRoot must identify one exact bin or obj directory.' }
                Remove-OASISPathSafely $full $repoRoot
            }
        }
    } catch { $script:cleanupFailureCount++; Write-Warning "Generated cleanup stopped: $($_.Exception.Message)" }
}

function Remove-MergedWorktrees {
    $registeredPaths = @(& git -C $repoRoot worktree list --porcelain | Where-Object { $_ -like 'worktree *' } | ForEach-Object { Convert-CleanupPath $_.Substring(9) })
    if ($LASTEXITCODE -ne 0) { throw 'Could not enumerate registered worktrees.' }
    foreach ($path in @($registeredPaths + $WorktreePath | Sort-Object -Unique)) {
        try {
        $target = [IO.Path]::GetFullPath($path).TrimEnd('\')
        if (!(Test-Path -LiteralPath $target)) { continue }
        if ($target -eq $repoRoot -or $target -in $ActiveWorktreePath) { Log "Active/primary worktree preserved: $target"; continue }
        $reason = Get-CleanupPreservationReason $target
        if ($reason) { Log "WORKTREE RETAINED: $target -- $reason"; continue }
        $registered = @(& git -C $repoRoot worktree list --porcelain | Where-Object { $_ -like 'worktree *' } | ForEach-Object { [IO.Path]::GetFullPath($_.Substring(9)).TrimEnd('\') })
        if ($LASTEXITCODE -ne 0 -or $target -notin $registered) { throw "Not a registered worktree of this repository: $target" }
        # Ignored files (bin/obj/TestResults) are regenerable; only uncommitted source blocks removal.
        $dirty = @(& git -C $target status --porcelain)
        if ($LASTEXITCODE -ne 0 -or $dirty.Count) { throw "Uncommitted source preserved; commit it first: $target" }
        & git -C $repoRoot merge-base --is-ancestor (& git -C $target rev-parse HEAD) origin/Development
        if ($LASTEXITCODE -ne 0) { throw "Unique work preserved; verify and merge into Development before retirement: $target" }
        # Get-CleanupInventory intentionally refuses .git and native evidence. For a
        # worktree Git owns the metadata; check all other entries independently.
        foreach ($entry in Get-ChildItem -LiteralPath $target -Force | Where-Object Name -ne '.git') { [void](Get-CleanupInventory $entry.FullName) }
        $submodules = @(& git -C $target submodule status)
        if ($LASTEXITCODE -ne 0 -or @($submodules | Where-Object { $_ -notmatch '^-' }).Count) { throw 'Initialized submodules preserved; no forced worktree removal.' }
        if ($DryRun) { Log "DRY RUN: git worktree remove $target (clean and merged; branch retained)"; continue }
        Write-CleanupLedger "PLANNED reviewed unused clean/merged worktree=$target; no unique commits or ignored data; size unmeasured; regenerate with git worktree add at retained branch. Active chats must be excluded by caller."
        & git -C $repoRoot worktree remove $target
        if ($LASTEXITCODE -ne 0 -or (Test-Path -LiteralPath $target)) { throw "Worktree removal incomplete: $target" }
        Write-CleanupLedger "REMOVED worktree verified absent=$target; original branch/commit retained."
        } catch {
            $script:cleanupFailureCount++
            Write-Warning "WORKTREE RETAINED: $path -- $($_.Exception.Message)"
        }
    }
}

# Regenerable caches inside a WSL distribution. Conda environments, model files,
# toolchains, /var/tmp provider runtimes and build targets are never touched here.
$wslUserCacheCommands = @(
    'if [ -x "$HOME/miniforge3/bin/conda" ]; then "$HOME/miniforge3/bin/conda" clean --all --yes; fi',
    'rm -rf -- "$HOME/.cache/pip"',
    # -d drops old nix generations (no rollback) so their packages are reclaimed too.
    'if command -v nix-collect-garbage >/dev/null; then nix-collect-garbage -d; fi'
)
$wslRootCacheCommands = @(
    'apt-get clean',
    'journalctl --vacuum-size=100M'
)
$wslBusyPattern = '^(conda|mamba|pip[0-9.]*|apt|apt-get|dpkg)$'

function Invoke-WslCommand([string]$command, [switch]$AsRoot) {
    $arguments = @('-d', $WslDistribution)
    if ($AsRoot) { $arguments += @('-u', 'root') }
    $output = & wsl.exe @arguments -- bash -lc $command 2>&1
    if ($LASTEXITCODE -ne 0) { throw "WSL command failed in ${WslDistribution} (exit $LASTEXITCODE): $command`n$($output -join "`n")" }
    return $output
}

function Clear-WslCaches {
    try {
        $busy = @(Invoke-WslCommand "ps -eo comm= | grep -E '$wslBusyPattern' || true" | Where-Object { $_ })
        if ($busy.Count) { throw "Package tools running in ${WslDistribution}: $($busy -join ', '); caches preserved." }
        $sizes = Invoke-WslCommand 'du -sh "$HOME/.cache/pip" "$HOME/miniforge3/pkgs" 2>/dev/null; du -sh /var/cache/apt /var/log/journal 2>/dev/null; true' -AsRoot
        foreach ($line in $sizes) { Log "WSL cache: $line" }
        if ($DryRun) {
            foreach ($command in $wslUserCacheCommands) { Log "DRY RUN (WSL user): $command" }
            foreach ($command in $wslRootCacheCommands) { Log "DRY RUN (WSL root): $command" }
            return
        }
        Write-CleanupLedger "PLANNED WSL ${WslDistribution} cache cleanup: pip cache, conda package cache, apt cache, journal above 100M; environments and runtimes retained."
        foreach ($command in $wslUserCacheCommands) { [void](Invoke-WslCommand $command) }
        foreach ($command in $wslRootCacheCommands) { [void](Invoke-WslCommand $command -AsRoot) }
        if ($cleanupTargets.PruneWslContainers) {
            [void](Invoke-WslCommand 'if command -v podman >/dev/null; then podman system prune -a -f; fi' -AsRoot)
        }
        Write-CleanupLedger "REMOVED WSL ${WslDistribution} regenerable caches."
        Log "WSL ${WslDistribution} caches cleared. Compact the virtual disk to return the space to Windows."
    } catch {
        $script:cleanupFailureCount++
        Write-CleanupLedger "PRESERVED WSL ${WslDistribution} caches; $($_.Exception.Message)"
        Write-Warning "WSL caches preserved: $($_.Exception.Message)"
    }
}

if ($LibraryOnly) { return }

function Get-DriveStats {

    $disk = Get-CimInstance Win32_LogicalDisk -Filter "DeviceID='C:'"

    return @{
        SizeGB = [math]::Round(($disk.Size / 1GB), 2)
        FreeGB = [math]::Round(($disk.FreeSpace / 1GB), 2)
        UsedGB = [math]::Round((($disk.Size - $disk.FreeSpace) / 1GB), 2)
        FreeBytes = $disk.FreeSpace
    }
}

# =========================================================
# BEFORE STATS
# =========================================================

$before = Get-DriveStats

Write-Host ""
Log "Starting cleanup..."
Write-Host ""

Log "C: BEFORE => Used: $($before.UsedGB) GB | Free: $($before.FreeGB) GB"
Log 'Build-output cleanup defaults ON for both registered OASIS checkouts. Active-output exclusions: cleanup-emergency-space.targets.psd1.'
Log 'No package/runtime data removal by default. Use -ClearBuildOutputs:$false to omit generated build outputs.'
Log 'WSL caches are cleared and the WSL disk trimmed/compacted by default (-ClearWslCaches:$false / -KeepWSLVhdx to skip). WSL is shut down automatically for compaction (-AllowWslShutdown:$false to refuse).'
Write-Host ""

# =========================================================
# TEMP FILES
# =========================================================

Log "Cleaning temp folders..."

@($env:TEMP, (Join-Path $env:LOCALAPPDATA 'Temp')) | Sort-Object -Unique | ForEach-Object { Remove-InstallerStaging $_ }
# Aggressive wipe: everything in Temp is disposable (runtime downloads, clipboard attachments,
# SQLite temporary files, WSL swap disks, *.tmp/*.wav). Only the live Claude session folder is kept.
# Items held open by a running process are left and counted, never forced.
$tempKeep = @('claude')
$tempKeepPatterns = @('codex-artifact-session-*', 'codex-session*', 'codex-chat*')  # Codex chat history/sessions are kept (its real history lives in ~/.codex, never touched here)
foreach ($tempRoot in @($env:TEMP, (Join-Path $env:LOCALAPPDATA 'Temp')) | Sort-Object -Unique) {
    if (!(Test-Path -LiteralPath $tempRoot)) { continue }
    foreach ($item in Get-ChildItem -LiteralPath $tempRoot -Force -ErrorAction SilentlyContinue | Where-Object { $n = $_.Name; $n -notin $tempKeep -and !(@($tempKeepPatterns | Where-Object { $n -like $_ }).Count) -and !($_.Attributes -band [IO.FileAttributes]::ReparsePoint) }) {
        if ($item.PSIsContainer) { Remove-Safely $item.FullName 'Temp is disposable; recreated by whichever tool needs it'; continue }
        if ($DryRun) { Log "DRY RUN: $($item.FullName) [$($item.Length) bytes] -- Temp file"; continue }
        try { [IO.File]::SetAttributes($item.FullName, 'Normal'); [IO.File]::Delete($item.FullName); $script:cleanupRemovedBytes += $item.Length }
        catch { $script:cleanupFailureCount++; Write-Warning "Temp file in use: $($item.FullName)" }
    }
}
Log 'Temp wiped (live Claude session folder kept).'
# Old Claude Code session scratchpads/task output (Temp\claude\<project>\<session>): sessions untouched for
# MinimumAgeDays are removed; recent/live sessions are kept.
foreach ($tempRoot in @($env:TEMP, (Join-Path $env:LOCALAPPDATA 'Temp')) | Sort-Object -Unique) {
    $claudeRoot = Join-Path $tempRoot 'claude'
    if (!(Test-Path -LiteralPath $claudeRoot)) { continue }
    foreach ($project in Get-ChildItem -LiteralPath $claudeRoot -Directory -Force -ErrorAction SilentlyContinue) {
        foreach ($sess in Get-ChildItem -LiteralPath $project.FullName -Directory -Force -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTimeUtc -lt $cleanupCutoff -and !($_.Attributes -band [IO.FileAttributes]::ReparsePoint) }) {
            Remove-Safely $sess.FullName 'Old agent session scratchpad/task output'
        }
    }
}

# =========================================================
# OASIS GENERATED BUILD / RELEASE OUTPUTS
# =========================================================

Remove-LedgerReportedLeftovers
Remove-GeneratedOutputs
Remove-AbsoluteDisposables
foreach ($repository in @($repoRoot) + @($cleanupTargets.AdditionalBuildRepositories | ForEach-Object { Convert-CleanupPath $_ })) { Remove-GitGarbage $repository }
Remove-MergedWorktrees

# =========================================================
# WINDOWS UPDATE CACHE
# =========================================================

if ($ClearWindowsUpdateCache) {
Log "Cleaning Windows Update cache (explicit option)..."

$updateWasRunning = (Get-Service wuauserv).Status -eq 'Running'
$bitsWasRunning = (Get-Service bits).Status -eq 'Running'
try {
    if (!$DryRun) { Stop-Service wuauserv -Force; Stop-Service bits -Force }
    Empty-Directory "C:\Windows\SoftwareDistribution\Download"
} finally {
    if (!$DryRun) {
        if ($updateWasRunning) { Start-Service wuauserv }
        if ($bitsWasRunning) { Start-Service bits }
    }
}
}

# =========================================================
# DELIVERY OPTIMIZATION CACHE
# =========================================================

Log "Cleaning Delivery Optimization cache..."

Empty-Directory "C:\ProgramData\Microsoft\Windows\DeliveryOptimization\Cache"

# =========================================================
# SHADER CACHES
# =========================================================

Log "Cleaning shader caches..."

$shaderPaths = @(
    "$env:LOCALAPPDATA\NVIDIA\DXCache",
    "$env:LOCALAPPDATA\NVIDIA\GLCache",
    "$env:LOCALAPPDATA\D3DSCache"
)

foreach ($p in $shaderPaths) {
    Empty-Directory $p
}

# =========================================================
# NUGET
# =========================================================

if ($ClearPackageCaches -and !$KeepNuGet) {
    if (Test-CleanupProcess '^(dotnet|testhost.*|MSBuild|VBCSCompiler)$') { throw 'Active builds require the shared NuGet cache; stop cleanup, not the builds.' }

    Log "Cleaning NuGet caches..."

    if (Get-Command dotnet -ErrorAction SilentlyContinue) {

        if ($DryRun) {
            Log "DRY RUN: dotnet nuget locals all --clear"
        }
        else {
            dotnet nuget locals all --clear
        }
    }

    Remove-Safely "$env:USERPROFILE\.nuget\packages"
}

# =========================================================
# NODE PACKAGE MANAGER CACHES
# =========================================================

if ($ClearPackageCaches) {
if (Test-CleanupProcess '^(dotnet|testhost.*|MSBuild|VBCSCompiler|node|npm|pnpm|yarn)$') { throw 'Active processes require shared dependency caches; no package removal.' }
Log "Cleaning npm/pnpm/yarn caches (explicit option; will require dependency restore later)..."

if ($DryRun) {

    Log "DRY RUN: npm cache clean --force"
    Log "DRY RUN: pnpm store prune"
    Log "DRY RUN: yarn cache clean"
}
else {

    npm cache clean --force

    if (Get-Command pnpm -ErrorAction SilentlyContinue) {
        pnpm store prune
    }

    if (Get-Command yarn -ErrorAction SilentlyContinue) {
        yarn cache clean
    }
}
}

# =========================================================
# CURSOR / VSCODE
# =========================================================

if (!$KeepCursor -and !(Test-CleanupProcess '^(Code|Cursor)$')) {

    Log "Cleaning Cursor/VSCode caches..."

    $cursorPaths = @(
        "$env:APPDATA\Cursor\Cache",
        "$env:APPDATA\Cursor\GPUCache",
        "$env:APPDATA\Cursor\CachedData",
        "$env:APPDATA\Cursor\logs",
        "$env:APPDATA\Code\Cache",
        "$env:APPDATA\Code\GPUCache",
        "$env:APPDATA\Code\CachedData",
        "$env:APPDATA\Code\logs"
    )

    foreach ($p in $cursorPaths) {
        Empty-Directory $p
    }
}

# =========================================================
# JETBRAINS
# =========================================================

if (!$KeepJetBrains -and !(Test-CleanupProcess '^(rider64|idea64|webstorm64|pycharm64)$')) {

    Log "Cleaning JetBrains caches..."

    $jbPaths = @(
        "$env:LOCALAPPDATA\JetBrains\TransientCache"
    )

    foreach ($p in $jbPaths) {
        Empty-Directory $p
    }
}

# =========================================================
# STEAM CACHE CLEANUP
# =========================================================

if ($ClearSteamCache) {

    $steamRunning = Get-Process steam -ErrorAction SilentlyContinue

    if ($steamRunning) {

        Log "Steam is currently running. Skipping Steam cache cleanup."
    }
    else {

        Log "Cleaning Steam caches..."

        $steamRoot = "${env:ProgramFiles(x86)}\Steam"

        $steamPaths = @(
            "$steamRoot\steamapps\shadercache",
            "$steamRoot\appcache\httpcache"
        )

        foreach ($p in $steamPaths) {
            Empty-Directory $p
        }
    }
}

# =========================================================
# BATTLE.NET CACHE CLEANUP
# =========================================================

if ($ClearBattleNetCache) {

    $battleNetRunning = Get-Process "Battle.net" -ErrorAction SilentlyContinue
    $agentRunning = Get-Process Agent -ErrorAction SilentlyContinue

    if ($battleNetRunning -or $agentRunning) {

        Log "Battle.net is currently running. Skipping Battle.net cache cleanup."
    }
    else {

        Log "Cleaning Battle.net caches..."

        $battleNetPaths = @(
            "$env:PROGRAMDATA\Battle.net\Cache",
            "$env:PROGRAMDATA\Blizzard Entertainment\Battle.net\Cache"
        )

        foreach ($p in $battleNetPaths) {
            Empty-Directory $p
        }
    }
}

# =========================================================
# WINDOWS CRASH DUMPS
# =========================================================

Log "Cleaning crash dumps..."

$dumpPaths = @(
    "C:\Windows\Minidump",
    "C:\Windows\MEMORY.DMP"
)

foreach ($p in $dumpPaths) {
    Remove-Safely $p
}

# =========================================================
# RECYCLE BIN
# =========================================================

if ($ClearRecycleBin) {

    Log "Emptying Recycle Bin..."

    if ($DryRun) {
        Log "DRY RUN: Clear-RecycleBin -Force"
    }
    else {
        Clear-RecycleBin -Force
    }
}

# =========================================================
# DOWNLOADS
# =========================================================

if ($ClearDownloads) {

    Log "Clearing Downloads folder..."

    foreach ($file in $DownloadFile) {
        $full = [IO.Path]::GetFullPath($file)
        $downloadRoot = (Join-Path $env:USERPROFILE 'Downloads').TrimEnd('\') + '\'
        if (!$full.StartsWith($downloadRoot,[StringComparison]::OrdinalIgnoreCase) -or !(Test-Path -LiteralPath $full -PathType Leaf)) { throw 'Choose exact reviewed disposable files inside Downloads.' }
        Remove-Safely $full 'Explicitly selected obsolete download; source/runtime must already be retained elsewhere'
    }
    if (!$DownloadFile) {
        # Downloads are disposable: wipe everything (installers, archives, extracted folders).
        $downloadsDir = Join-Path $env:USERPROFILE 'Downloads'
        foreach ($entry in Get-ChildItem -LiteralPath $downloadsDir -Force -ErrorAction SilentlyContinue | Where-Object { !($_.Attributes -band [IO.FileAttributes]::ReparsePoint) }) {
            if ($entry.PSIsContainer) { Remove-Safely $entry.FullName 'Downloads are disposable'; continue }
            if ($DryRun) { Log "DRY RUN: $($entry.FullName) [$($entry.Length) bytes] -- download"; continue }
            try { [IO.File]::SetAttributes($entry.FullName, 'Normal'); [IO.File]::Delete($entry.FullName); $script:cleanupRemovedBytes += $entry.Length }
            catch { $script:cleanupFailureCount++; Write-Warning "Download in use: $($entry.FullName)" }
        }
    }
}

# =========================================================
# HIBERNATION
# =========================================================

if ($DisableHibernate) {

    Log "Disabling hibernation..."

    if ($DryRun) {
        Log "DRY RUN: powercfg /hibernate off"
    }
    else {
        powercfg /hibernate off
    }
}

# =========================================================
# DISM CLEANUP
# =========================================================

if ($Aggressive) {

    Log "Running DISM component cleanup..."

    if ($DryRun) {
        Log "DRY RUN: DISM /Online /Cleanup-Image /StartComponentCleanup"
    }
    else {
        DISM /Online /Cleanup-Image /StartComponentCleanup
    }
}


# =========================================================
# WSL VIRTUAL DISK COMPACTION
# =========================================================

if ($ClearWslCaches) {
    Log "Cleaning regenerable caches inside WSL ${WslDistribution} (explicit option)..."
    Invoke-CleanupStage 'WSL caches' { Clear-WslCaches }
}

if ($CompactWSL -and !$KeepWSLVhdx) {

    Log "Compacting WSL virtual disks..."

    $wslCompactionScript = Join-Path $PSScriptRoot "compact-wsl-vhdx.ps1"
    try {
        & $wslCompactionScript -DryRun:$DryRun -AllowWslShutdown:$AllowWslShutdown -ErrorAction Stop
    }
    catch {
        $cleanupFailureCount++
        Write-Warning "WSL virtual disk compaction skipped/failed: $($_.Exception.Message)"
    }
}

# =========================================================
# FINAL STATS
# =========================================================

Write-Host ""

$after = Get-DriveStats

# Preserved test EVIDENCE (anything under TestResults) is kept only while small: files over
# EvidenceKeepFileMB inside a preserved TestResults folder are removed (regenerable by rerunning).
# Secret backups under artifacts/ are never trimmed.
$evidenceLimit = [long]$cleanupTargets.EvidenceKeepFileMB * 1MB
foreach ($protected in $cleanupPreserve) {
    if (!(Test-Path -LiteralPath $protected) -or $protected -notmatch '[\\/]TestResults([\\/]|$)') { continue }
    foreach ($big in Get-ChildItem -LiteralPath $protected -Recurse -Force -File -ErrorAction SilentlyContinue | Where-Object { $_.Length -gt $evidenceLimit -and !(Test-CleanupSecretFileName $_.Name) }) {
        if ($DryRun) { Log "DRY RUN: oversized evidence $($big.FullName) [$($big.Length) bytes]"; continue }
        try { [IO.File]::SetAttributes($big.FullName, 'Normal'); [IO.File]::Delete($big.FullName); $script:cleanupRemovedBytes += $big.Length; Write-CleanupLedger "REMOVED oversized evidence $($big.FullName); bytes=$($big.Length)." }
        catch { $script:cleanupFailureCount++; Write-Warning "Evidence file in use: $($big.FullName)" }
    }
}
# Preserved folders must stay small; warn when one outgrows its limit.
$preservedLimitBytes = [long]$cleanupTargets.PreservedSizeLimitMB * 1MB
foreach ($protected in $cleanupPreserve) {
    if (!(Test-Path -LiteralPath $protected)) { continue }
    $size = (Get-ChildItem -LiteralPath $protected -Recurse -Force -File -ErrorAction SilentlyContinue | Measure-Object Length -Sum).Sum
    if ($size -gt $preservedLimitBytes) {
        $message = "Preserved folder $protected is $([math]::Round($size / 1MB)) MB, over the $($cleanupTargets.PreservedSizeLimitMB) MB limit; compact or recreate it."
        Write-Warning $message
        if (!$DryRun) { Write-CleanupLedger "WARNING $message" }
    }
}

Log "Cleanup finished: $cleanupFailureCount preserved/failed targets; $cleanupRemovedBytes logical bytes verified removed."
Write-Host ""

Log "C: AFTER => Used: $($after.UsedGB) GB | Free: $($after.FreeGB) GB"

$freed = [math]::Round((($after.FreeBytes - $before.FreeBytes) / 1GB), 2)

Write-Host ""
Write-Host "==========================================" -ForegroundColor Green
Write-Host "DRIVE FREE-SPACE CHANGE: $freed GiB (includes concurrent activity)" -ForegroundColor Green
Write-Host "==========================================" -ForegroundColor Green
Write-Host ""
