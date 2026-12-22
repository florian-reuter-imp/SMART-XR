<#
.SYNOPSIS
    Runs the SMART-XR checks on this machine and labels the commit with the
    results. Unity tests run here, not in CI (no Unity licence in CI).

.DESCRIPTION
    Recommended flow:
        1. Commit your work (git add, git commit).
        2. powershell -ExecutionPolicy Bypass -File tools\check-local.ps1 -Unity EditMode,PlayMode -Amend
        3. git push

    What it does:
      - Repository checks: tools/check-repo.py, tools/check-publication.py,
        tools/modul-pruefen.py --alle.
      - Optionally Unity in batch mode (-Unity EditMode,PlayMode,Windows),
        then reads the NUnit result files and lists every failure by name.
      - Prints two commit trailers, for example:
            Checks: repo ok; EditMode 361/361; PlayMode 13/15 (2 skipped); Unity 6000.3.11f1
            Checks-Tree: 4b825dc642cb6eb9a060e54bf8d69288fbee4904
        Checks-Tree is the git tree of HEAD, i.e. exactly the content that
        was checked. Amending a commit keeps its tree, so the label stays
        valid after -Amend.

    The working tree must match HEAD (apart from the paths listed as
    "dirty:" in tools/checks-known.txt); otherwise the checked content is
    not what is committed, and the script stops. -AllowDirty runs anyway but
    then writes no Checks-Tree.

    Expected failures (a test that needs data you do not have, a check that
    is known to fail in this repository) are listed in tools/checks-known.txt.
    They are still reported, marked "known", and do not fail the run.

    Results and Unity logs: SMARTXR-Unity/Logs/check-local/ (ignored by git).

.PARAMETER Unity
    Comma list of Unity steps: EditMode, PlayMode, Windows. Empty: no Unity.

.PARAMETER UnityPath
    Unity.exe. Default: the Unity Hub folder for the version in
    SMARTXR-Unity/ProjectSettings/ProjectVersion.txt.

.PARAMETER Amend
    Adds (or replaces) the trailers on HEAD with git commit --amend. Only
    when HEAD is not on any remote branch yet, the index has no staged
    changes and the working tree was clean.

.PARAMETER Note
    Stores the trailers as a git note under refs/notes/checks instead
    (for commits that are already pushed). Push it with
    git push origin refs/notes/checks.

.PARAMETER InstallHook
    Installs tools/pre-push.sh as the git pre-push hook and exits. The hook
    warns when the pushed commit carries no matching Checks-Tree. It blocks
    only with SMARTXR_CHECKS_STRICT=1.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\check-local.ps1

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\check-local.ps1 -Unity EditMode,PlayMode -Amend

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\check-local.ps1 -InstallHook
#>

[CmdletBinding()]
param(
    # Comma list as a string, because "powershell -File" passes no arrays.
    [string]$Unity = '',
    [string]$UnityPath = '',
    [string]$Project = 'SMARTXR-Unity',
    [string]$Known = 'tools/checks-known.txt',
    [string]$Python = 'python',
    [switch]$SkipRepoChecks,
    [switch]$AllowDirty,
    [switch]$Amend,
    [switch]$Note,
    [switch]$InstallHook
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2

function Say([string]$t)  { Write-Host $t }
function Head([string]$t) { Write-Host ''; Write-Host "== $t" -ForegroundColor Cyan }
function Fail([string]$t) { Write-Host "STOP: $t" -ForegroundColor Red; exit 2 }

# Native programs write notes to stderr (git: CRLF warnings). In Windows
# PowerShell 5.1 that becomes an error under 'Stop', hence 'Continue' here.
function Invoke-Native([string]$exe, [string[]]$a) {
    $eap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $old = [Console]::OutputEncoding
    [Console]::OutputEncoding = [System.Text.Encoding]::UTF8
    try { $out = & $exe @a 2>&1 | ForEach-Object { "$_" } }
    finally { [Console]::OutputEncoding = $old; $ErrorActionPreference = $eap }
    return @($out)
}

function Invoke-Git([string[]]$a) {
    $eap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $old = [Console]::OutputEncoding
    [Console]::OutputEncoding = [System.Text.Encoding]::UTF8
    try { $out = & git -C $Root -c core.quotepath=off @a 2>$null }
    finally { [Console]::OutputEncoding = $old; $ErrorActionPreference = $eap }
    $script:GitCode = $LASTEXITCODE
    return @($out | Where-Object { $_ -ne $null -and $_ -ne '' })
}

# ---------------------------------------------------------------------------
# Repository, configuration
# ---------------------------------------------------------------------------
$Root = Split-Path (Split-Path $MyInvocation.MyCommand.Path -Parent) -Parent
$top = @(Invoke-Git @('rev-parse', '--show-toplevel'))
if ($GitCode -ne 0 -or $top.Count -eq 0) { Fail "$Root is not a git repository" }

if ($InstallHook) {
    $src = Join-Path $Root 'tools\pre-push.sh'
    if (-not (Test-Path -LiteralPath $src)) { Fail "missing $src" }
    $hooks = @(Invoke-Git @('rev-parse', '--git-path', 'hooks'))[0]
    if (-not [System.IO.Path]::IsPathRooted($hooks)) { $hooks = Join-Path $Root $hooks }
    if (-not (Test-Path -LiteralPath $hooks)) { New-Item -ItemType Directory -Path $hooks -Force | Out-Null }
    $dst = Join-Path $hooks 'pre-push'
    if (Test-Path -LiteralPath $dst) {
        $same = ([System.IO.File]::ReadAllText($dst) -eq [System.IO.File]::ReadAllText($src))
        if (-not $same) {
            $bak = $dst + '.before-check-local'
            Copy-Item -LiteralPath $dst -Destination $bak -Force
            Say "existing hook saved as $bak"
        }
    }
    # LF line endings, or sh in Git for Windows trips over the CR.
    $t = [System.IO.File]::ReadAllText($src) -replace "`r`n", "`n"
    [System.IO.File]::WriteAllText($dst, $t, (New-Object System.Text.UTF8Encoding($false)))
    Say "pre-push hook installed: $dst"
    Say 'It warns when the pushed commit has no matching Checks-Tree trailer; SMARTXR_CHECKS_STRICT=1 makes it block.'
    exit 0
}

if ($Amend -and $Note) { Fail 'use either -Amend or -Note' }

$steps = @($Unity.Split(',') | ForEach-Object { $_.Trim() } | Where-Object { $_ })
foreach ($s in $steps) {
    if (@('EditMode', 'PlayMode', 'Windows') -notcontains $s) { Fail "unknown Unity step: $s (EditMode, PlayMode, Windows)" }
}

$ProjDir = Join-Path $Root $Project
$OutDir = Join-Path $ProjDir 'Logs\check-local'
if (-not (Test-Path -LiteralPath $OutDir)) { New-Item -ItemType Directory -Path $OutDir -Force | Out-Null }

# tools/checks-known.txt: "test: <pattern>", "check: <name>", "dirty: <path>".
$KnownTests = @(); $KnownChecks = @(); $KnownDirty = @()
$kf = Join-Path $Root ($Known -replace '/', '\')
if (Test-Path -LiteralPath $kf) {
    foreach ($line in [System.IO.File]::ReadAllLines($kf)) {
        $l = ($line -replace '#.*$', '').Trim()
        if (-not $l) { continue }
        if ($l -notmatch '^(test|check|dirty)\s*:\s*(.+)$') { Say "  ignored line in ${Known}: $line"; continue }
        $v = $Matches[2].Trim()
        switch ($Matches[1]) {
            'test'  { $KnownTests += $v }
            'check' { $KnownChecks += $v }
            'dirty' { $KnownDirty += $v }
        }
    }
}

function Test-Like([string]$s, [string[]]$patterns) {
    foreach ($p in $patterns) { if ($s -like $p) { return $true } }
    return $false
}

# ---------------------------------------------------------------------------
# What is being checked
# ---------------------------------------------------------------------------
Head 'Working state'

$head = @(Invoke-Git @('rev-parse', '--verify', '-q', 'HEAD'))
if ($head.Count -eq 0) { Fail 'no commit yet; commit first, then check' }
$head = $head[0]
$tree = @(Invoke-Git @('rev-parse', 'HEAD^{tree}'))[0]
$branch = @(Invoke-Git @('rev-parse', '--abbrev-ref', 'HEAD'))
Say ("HEAD {0} on {1}, tree {2}" -f $head.Substring(0, 10), ($branch -join ''), $tree)

function Get-Dirty {
    $r = @()
    foreach ($l in @(Invoke-Git @('status', '--porcelain', '--untracked-files=all'))) {
        $p = $l.Substring(3)
        if ($p -match ' -> ') { $p = ($p -split ' -> ')[1] }
        $p = $p.Trim('"')
        if (-not (Test-Like $p $KnownDirty)) { $r += "$($l.Substring(0, 2)) $p" }
    }
    return ,$r
}
$dirtyBefore = Get-Dirty
$clean = ($dirtyBefore.Count -eq 0)
if (-not $clean) {
    Say 'The working tree differs from HEAD:'
    $dirtyBefore | Select-Object -First 20 | ForEach-Object { Say "    $_" }
    if ($dirtyBefore.Count -gt 20) { Say ("    ... and {0} more" -f ($dirtyBefore.Count - 20)) }
    if (-not $AllowDirty) {
        Fail 'commit (or stash) first, so that the result belongs to a commit. -AllowDirty runs anyway, without Checks-Tree.'
    }
    Say 'Running anyway (-AllowDirty). The result will carry no Checks-Tree.'
}
if ($KnownDirty.Count -gt 0) { Say ("Ignored when dirty: {0}" -f ($KnownDirty -join ', ')) }
# Say no to -Amend now, not after half an hour of Unity.
if ($Amend -or $Note) {
    if (-not $clean) { Fail '-Amend and -Note need a clean working tree' }
}
if ($Amend) {
    $onRemote = @(Invoke-Git @('branch', '-r', '--contains', 'HEAD'))
    if ($onRemote.Count -gt 0) { Fail ("HEAD is already on {0}; use -Note instead of -Amend" -f ($onRemote -join ', ').Trim()) }
}

# ---------------------------------------------------------------------------
# Repository checks
# ---------------------------------------------------------------------------
$repoFailed = @(); $repoKnown = @(); $repoRan = 0
if (-not $SkipRepoChecks) {
    Head 'Repository checks'
    $env:PYTHONIOENCODING = 'utf-8'
    foreach ($c in @(
            @('check-repo', 'check-repo.py'),
            @('check-publication', 'check-publication.py'),
            @('modul-pruefen', 'modul-pruefen.py', '--alle'))) {
        $name = $c[0]
        $tool = Join-Path $Root ('tools\' + $c[1])
        if (-not (Test-Path -LiteralPath $tool)) { Say "  $name : not present, skipped"; continue }
        $rest = @(); if ($c.Count -gt 2) { $rest = $c[2..($c.Count - 1)] }
        $out = Invoke-Native $Python (@('-I', $tool) + $rest)
        $code = $LASTEXITCODE
        $repoRan++
        [System.IO.File]::WriteAllLines((Join-Path $OutDir "$name.txt"), [string[]]$out)
        if ($code -eq 0) { Say "  $name : ok"; continue }
        if (Test-Like $name $KnownChecks) {
            $repoKnown += $name
            Say "  $name : failed (exit $code), known"
        } else {
            $repoFailed += $name
            Say "  $name : FAILED (exit $code)"
            $out | Select-Object -Last 15 | ForEach-Object { Say "      $_" }
        }
    }
}

# ---------------------------------------------------------------------------
# Unity
# ---------------------------------------------------------------------------
$unityVersion = ''
$unityParts = @()
$unityFailed = @()      # names of unexpected failures, for the summary
$unityError = $false

function Read-Results([string]$label, [string]$xml) {
    if (-not (Test-Path -LiteralPath $xml)) {
        $script:unityError = $true
        $script:unityFailed += "$label (no result file)"
        return "$label no results"
    }
    [xml]$x = [System.IO.File]::ReadAllText($xml)
    $cases = @($x.SelectNodes('//test-case'))
    $total = $cases.Count
    $passed = @($cases | Where-Object { $_.result -eq 'Passed' }).Count
    $skipped = @($cases | Where-Object { $_.result -eq 'Skipped' -or $_.result -eq 'Inconclusive' })
    $failed = @($cases | Where-Object { $_.result -eq 'Failed' })
    $fk = @(); $fu = @()
    foreach ($f in $failed) {
        $short = $f.name -replace '\(.*$', ''
        if ((Test-Like $f.fullname $KnownTests) -or (Test-Like $short $KnownTests)) { $fk += $short } else { $fu += $short }
        $m = $f.SelectSingleNode('failure/message'); $t = ''
        if ($m) { $t = ($m.InnerText.Trim() -replace '\s+', ' ') }
        if ($t.Length -gt 160) { $t = $t.Substring(0, 160) + '...' }
        Say ("    FAILED {0}{1}: {2}" -f $f.fullname, $(if ($fk -contains $short) { ' (known)' } else { '' }), $t)
    }
    foreach ($s in $skipped) {
        $m = $s.SelectSingleNode('reason/message'); $t = ''
        if ($m) { $t = ($m.InnerText.Trim() -replace '\s+', ' ') }
        if ($t.Length -gt 120) { $t = $t.Substring(0, 120) + '...' }
        Say ("    skipped {0}: {1}" -f $s.fullname, $t)
    }
    $script:unityFailed += $fu
    $extra = @()
    if ($skipped.Count -gt 0) { $extra += "$($skipped.Count) skipped" }
    if ($fu.Count -gt 0) { $extra += ("{0} failed: {1}" -f $fu.Count, ($fu -join ', ')) }
    if ($fk.Count -gt 0) { $extra += ("{0} failed known: {1}" -f $fk.Count, ($fk -join ', ')) }
    $s = "$label $passed/$total"
    if ($extra.Count -gt 0) { $s += ' (' + ($extra -join ', ') + ')' }
    return $s
}

if ($steps.Count -gt 0) {
    Head 'Unity'
    $pv = Join-Path $ProjDir 'ProjectSettings\ProjectVersion.txt'
    if (-not (Test-Path -LiteralPath $pv)) { Fail "no Unity project at $ProjDir" }
    $m = Select-String -LiteralPath $pv -Pattern '^m_EditorVersion:\s*(\S+)' | Select-Object -First 1
    $unityVersion = $m.Matches[0].Groups[1].Value
    if (-not $UnityPath) {
        $UnityPath = Join-Path $env:ProgramFiles "Unity\Hub\Editor\$unityVersion\Editor\Unity.exe"
        # Unity Hub may install elsewhere (Preferences > Installs).
        $sec = Join-Path $env:APPDATA 'UnityHub\secondaryInstallPath.json'
        if (-not (Test-Path -LiteralPath $UnityPath) -and (Test-Path -LiteralPath $sec)) {
            $p = ([System.IO.File]::ReadAllText($sec)).Trim().Trim('"')
            if ($p) { $UnityPath = Join-Path $p "$unityVersion\Editor\Unity.exe" }
        }
    }
    if (-not (Test-Path -LiteralPath $UnityPath)) { Fail "Unity $unityVersion not found: $UnityPath (use -UnityPath)" }
    Say "Unity $unityVersion : $UnityPath"

    # An editor that has the project open holds Temp\UnityLockfile.
    $lock = Join-Path $ProjDir 'Temp\UnityLockfile'
    if (Test-Path -LiteralPath $lock) {
        try { $fs = [System.IO.File]::Open($lock, 'Open', 'ReadWrite', 'None'); $fs.Close() }
        catch { Fail "the project is open in a Unity editor ($lock). Close it first." }
    }

    foreach ($step in $steps) {
        $log = Join-Path $OutDir ("unity-{0}.log" -f $step.ToLower())
        $xml = Join-Path $OutDir ("tests-{0}.xml" -f $step.ToLower())
        if (Test-Path -LiteralPath $xml) { Remove-Item -LiteralPath $xml -Force }
        switch ($step) {
            'Windows' { $a = @('-quit', '-buildTarget', 'Win64', '-executeMethod', 'SmartXrBuild.Windows') }
            default   { $a = @('-runTests', '-testPlatform', $step, '-testResults', "`"$xml`"") }
        }
        $all = @('-batchmode', '-projectPath', "`"$ProjDir`"", '-logFile', "`"$log`"") + $a
        Say ''
        Say "Unity ${step} ... (log: $log)"
        $t0 = Get-Date
        $p = Start-Process -FilePath $UnityPath -ArgumentList $all -Wait -PassThru -NoNewWindow
        $min = [math]::Round(((Get-Date) - $t0).TotalMinutes, 1)
        $cs = 0
        if (Test-Path -LiteralPath $log) { $cs = @(Select-String -LiteralPath $log -Pattern 'error CS\d+').Count }
        Say ("  exit {0}, {1} min, {2} compiler errors" -f $p.ExitCode, $min, $cs)
        if ($step -eq 'Windows') {
            if ($p.ExitCode -eq 0) { $unityParts += 'Windows build ok' }
            else { $unityParts += 'Windows build FAILED'; $unityFailed += 'Windows build'; $unityError = $true }
            continue
        }
        $part = Read-Results $step $xml
        # Exit 2 means "tests failed", which the result file already says.
        if ($p.ExitCode -ne 0 -and $p.ExitCode -ne 2) { $unityError = $true; $part += " (Unity exit $($p.ExitCode))" }
        $unityParts += $part
        Say "  $part"
    }
}

# ---------------------------------------------------------------------------
# Summary and trailers
# ---------------------------------------------------------------------------
Head 'Summary'

$parts = @()
if ($SkipRepoChecks -or $repoRan -eq 0) { $parts += 'repo not run' }
elseif ($repoFailed.Count -gt 0) { $parts += ('repo FAILED: ' + ($repoFailed -join ', ')) }
elseif ($repoKnown.Count -gt 0) { $parts += ('repo ok (known: ' + ($repoKnown -join ', ') + ')') }
else { $parts += 'repo ok' }
if ($steps.Count -gt 0) { $parts += $unityParts; $parts += "Unity $unityVersion" }
else { $parts += 'Unity not run' }

$ok = ($repoFailed.Count -eq 0 -and $unityFailed.Count -eq 0 -and -not $unityError)

$dirtyAfter = Get-Dirty
$changed = @($dirtyAfter | Where-Object { $dirtyBefore -notcontains $_ })
if ($changed.Count -gt 0) {
    Say 'Changed in the working tree during the run (not part of the label; review, then commit or discard):'
    $changed | Select-Object -First 20 | ForEach-Object { Say "    $_" }
}

$trailers = @('Checks: ' + ($parts -join '; '))
if ($clean) { $trailers += "Checks-Tree: $tree" }
[System.IO.File]::WriteAllLines((Join-Path $OutDir 'trailers.txt'), [string[]]$trailers)

Say ''
foreach ($t in $trailers) { Write-Host $t -ForegroundColor $(if ($ok) { 'Green' } else { 'Yellow' }) }
Say ''
if ($ok) { Say 'Result: all checks passed (known failures excepted).' }
else {
    Say 'Result: FAILURES'
    foreach ($f in $repoFailed + $unityFailed) { Say "    $f" }
}

# ---------------------------------------------------------------------------
# Label the commit
# ---------------------------------------------------------------------------
if ($Amend -or $Note) {
    if (-not $clean) { Fail 'the working tree was not clean, nothing labelled' }
    $now = @(Invoke-Git @('rev-parse', 'HEAD'))[0]
    if ($now -ne $head) { Fail 'HEAD moved during the run, nothing labelled' }
}

if ($Amend) {
    $onRemote = @(Invoke-Git @('branch', '-r', '--contains', 'HEAD'))
    if ($onRemote.Count -gt 0) {
        Fail ("HEAD is already on {0}; amending would rewrite pushed history. Use -Note, or paste the trailers into your next commit." -f ($onRemote -join ', ').Trim())
    }
    [void]@(Invoke-Git @('diff', '--cached', '--quiet'))
    if ($GitCode -ne 0) { Fail 'there are staged changes; -Amend would commit them. Unstage or commit them first.' }
    # Old Checks trailers out, new ones in. (trailer.ifexists=replace is no
    # help: git treats "Checks" as matching "Checks-Tree".)
    $msg = @(Invoke-Native 'git' @('-C', $Root, 'log', '-1', '--format=%B', 'HEAD') |
        Where-Object { $_ -notmatch '^Checks(-Tree)?:\s' })
    $msgFile = Join-Path $OutDir 'commit-message.txt'
    [System.IO.File]::WriteAllText($msgFile, (($msg -join "`n").TrimEnd() + "`n"), (New-Object System.Text.UTF8Encoding($false)))
    $ta = @('-C', $Root, 'interpret-trailers', '--in-place')
    foreach ($t in $trailers) { $ta += @('--trailer', $t) }
    $o = Invoke-Native 'git' ($ta + @($msgFile))
    if ($LASTEXITCODE -ne 0) { $o | ForEach-Object { Say "    $_" }; Fail 'git interpret-trailers failed' }
    $o = Invoke-Native 'git' @('-C', $Root, 'commit', '--amend', '--cleanup=whitespace', '-F', $msgFile)
    if ($LASTEXITCODE -ne 0) { $o | ForEach-Object { Say "    $_" }; Fail 'git commit --amend failed' }
    $new = @(Invoke-Git @('rev-parse', 'HEAD'))[0]
    Say ("HEAD amended: {0} -> {1} (tree unchanged: {2})" -f $head.Substring(0, 10), $new.Substring(0, 10), (@(Invoke-Git @('rev-parse', 'HEAD^{tree}'))[0] -eq $tree))
} elseif ($Note) {
    $o = Invoke-Native 'git' @('-C', $Root, 'notes', '--ref=checks', 'add', '-f', '-m', ($trailers -join "`n"), 'HEAD')
    if ($LASTEXITCODE -ne 0) { $o | ForEach-Object { Say "    $_" }; Fail 'git notes failed' }
    Say 'Stored as git note (refs/notes/checks). Push with: git push origin refs/notes/checks'
} else {
    Say 'Not labelled. To add the trailers to HEAD (not yet pushed): run again with -Amend,'
    Say "or paste them into the commit message. Saved in $(Join-Path $OutDir 'trailers.txt')."
}

if ($ok) { exit 0 } else { exit 1 }
