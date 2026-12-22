<#
.SYNOPSIS
    Checks a fresh clone of SMART-XR and optionally fetches the robot dataset.

.DESCRIPTION
    The repository deliberately does not contain everything you may want:
    Unity's XR samples and the URDF robot dataset are published by others
    under their own terms. This script checks the prerequisites, tells you
    what to import by hand, and with -Robots clones the dataset.

    It changes nothing that already exists and can be run any number of times.

.PARAMETER Robots
    Clone the URDF dataset (about 1.8 GB download, about 4 GB after the
    import) at the pinned commit. The import itself runs afterwards, see the
    hint at the end.

.EXAMPLE
    .\setup.ps1

.EXAMPLE
    .\setup.ps1 -Robots
#>

[CmdletBinding()]
param(
    [switch]$Robots
)

$ErrorActionPreference = 'Stop'
$root  = $PSScriptRoot
$unity = Join-Path $root 'SMARTXR-Unity'

$script:Problems = @()
$script:Actions  = @()

function Write-Head([string]$text) {
    Write-Host ''
    Write-Host $text -ForegroundColor Cyan
    Write-Host ('-' * $text.Length) -ForegroundColor Cyan
}

function Write-Ok([string]$text)   { Write-Host "  [ok]   $text" -ForegroundColor Green }
function Write-Info([string]$text) { Write-Host "  [info] $text" }

function Write-Miss([string[]]$lines) {
    Write-Host "  [!]    $($lines[0])" -ForegroundColor Yellow
    if ($lines.Count -gt 1) {
        foreach ($l in $lines[1..($lines.Count - 1)]) {
            Write-Host "         $l" -ForegroundColor Yellow
        }
    }
    $script:Problems += $lines[0]
}

# ---------------------------------------------------------------------
Write-Head 'Prerequisites'

$hasGit = [bool](Get-Command git -ErrorAction SilentlyContinue)
if ($hasGit) {
    Write-Ok ("git found (" + ((git --version) -replace 'git version ', '') + ")")
} else {
    Write-Miss @('git is missing. Without git the robot dataset cannot be fetched.')
}

$projectVersion = Join-Path $unity 'ProjectSettings\ProjectVersion.txt'
if (Test-Path $projectVersion) {
    $m = Select-String -Path $projectVersion -Pattern 'm_EditorVersion: (.+)'
    Write-Info ("The project expects Unity " + $m.Matches.Groups[1].Value.Trim())
} else {
    Write-Miss @('ProjectVersion.txt not found.',
                 'Is setup.ps1 in the root folder of the repository?')
}

# ---------------------------------------------------------------------
Write-Head 'XR samples and rig'

# The rig ships with the repository; it is a variant of a sample prefab and
# works as soon as these four samples are imported.
$rig     = Join-Path $unity 'Assets\Resources\showcase\rig.prefab'
$needed  = @(
    @('XR Interaction Toolkit', '3.5.1', 'Starter Assets'),
    @('XR Interaction Toolkit', '3.5.1', 'XR Interaction Simulator'),
    @('XR Interaction Toolkit', '3.5.1', 'Hands Interaction Demo'),
    @('XR Hands', '1.7.3', 'HandVisualizer')
)
$missing = @($needed | Where-Object {
    -not (Test-Path -LiteralPath (Join-Path $unity ("Assets\Samples\{0}\{1}\{2}" -f $_[0], $_[1], $_[2]))) })
if (-not (Test-Path $rig)) {
    Write-Info 'The rig file Assets\Resources\showcase\rig.prefab is missing (it is part of the repository).'
    $script:Actions += 'Restore it with git, or in Unity: menu SMART-XR > Showcase > Register rig.'
}
if ($missing.Count -eq 0) {
    Write-Ok 'Unity''s XR samples are imported; the showcase rig is complete.'
} else {
    Write-Info 'Unity''s XR samples are not imported yet (they are not part of this repository).'
    Write-Info 'Until then the showcase runs with a plain camera instead of the XR rig.'
    $list = ($missing | ForEach-Object { "{0} > Samples: {2}" -f $_[0], $_[1], $_[2] }) -join '; '
    $script:Actions += "In Unity, Package Manager: $list. The rig then works without further steps."
}

# ---------------------------------------------------------------------
Write-Head 'Robot dataset (URDF, optional)'

$repoDir = Join-Path $unity 'Assets\Robots\repo'
if (Test-Path (Join-Path $repoDir 'urdf_files')) {
    Write-Ok 'The dataset is already there.'
} elseif (-not $Robots) {
    Write-Info 'Not fetched. Two robots ship with the project; run .\setup.ps1 -Robots for the full library.'
} elseif (-not $hasGit) {
    Write-Miss @('The dataset cannot be fetched without git.')
} else {
    Write-Info 'Cloning urdf_files_dataset by Daniella Tola (MIT licence) into Assets\Robots\repo, at the pinned commit.'
    & (Join-Path $unity 'Assets\SmartXR.RobotImport\Tools~\roboterbibliothek-holen.ps1') -ProjectPath $unity -Steps Clone -MinFreeGB 5
    if ($LASTEXITCODE -eq 0) {
        Write-Ok 'Dataset fetched.'
        $script:Actions += 'Build the library with the project NOT open in the editor: & ''.\SMARTXR-Unity\Assets\SmartXR.RobotImport\Tools~\roboterbibliothek-holen.ps1'' -Steps Open,Materials,Import,Anchor,Check'
    } else {
        Write-Miss @('The clone failed.')
    }
}

# ---------------------------------------------------------------------
Write-Head 'Result'

if ($script:Problems.Count -eq 0) {
    Write-Host '  Nothing missing. Open SMARTXR-Unity in Unity.' -ForegroundColor Green
} else {
    Write-Host "  $($script:Problems.Count) item(s) need your attention:" -ForegroundColor Yellow
    foreach ($p in $script:Problems) { Write-Host "    - $p" -ForegroundColor Yellow }
}

if ($script:Actions.Count -gt 0) {
    Write-Host ''
    Write-Host '  Next:' -ForegroundColor Cyan
    foreach ($a in $script:Actions) { Write-Host "    - $a" }
}

Write-Host ''
