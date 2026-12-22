<#
.SYNOPSIS
    Builds the local robot library from Daniella Tola's urdf_files_dataset:
    clone (pinned), open in Unity, materials, import, anchor, check, tests,
    optionally a bundle for builds.

.DESCRIPTION
    Every Unity step runs in batch mode with its own log and its exit code is
    checked; the script stops at the first step that fails and says which log
    to read. It can be run again: the clone is reused, and -SkipExisting keeps
    prefabs that are already imported.

    The Unity project must NOT be open in the Editor while this runs (Unity
    allows one instance per project).

    The robot geometry belongs to its authors. Nothing this script produces
    (Assets/Robots/**, RobotImportLogs/, RobotLibraryBundles/) may be
    committed to a public repository; see docs/Roboter-holen.md.

.PARAMETER ProjectPath
    The Unity project. Default: found from where this script lives. It sits
    in Assets/SmartXR.RobotImport/Tools~/ (the ~ keeps Unity from importing
    it), so the project is the first folder above it that has
    ProjectSettings/ProjectVersion.txt.

.PARAMETER UrdfRoot
    Your own robot: a folder with one or more URDF files and their meshes,
    inside or outside the project. A folder outside is copied to
    Assets/Robots/Own/<name>. Default steps then: Import, Anchor, Check.

.PARAMETER UrdfFile
    Your own robot as a single .urdf file (its package folder is used).

.PARAMETER UnityPath
    Unity.exe. Default: the Hub install of the version in ProjectVersion.txt.

.PARAMETER DatasetCommit
    Commit of the dataset to check out. Default: the licence-checked state
    from docs/Licensing.md.

.PARAMETER UrdfFilter
    Only URDFs whose path contains one of these parts, separated by ';'.
    Example: 'abbIrb120.urdf;kuka_kr10_support/urdf/kr10r1100sixx.urdf'

.PARAMETER Limit
    At most this many robot names (0 = all).

.PARAMETER Axis
    Mesh axis for the URDF importer: auto (default; y, and z where the
    geometric check says the meshes are turned), y, z, or both (import
    every robot with both and record both scores).

.PARAMETER Steps
    Which steps to run, in this order: Clone, Open, Materials, Import,
    Anchor, Check, Tests, Bundle. Default: all but Bundle.

.PARAMETER BundleTarget
    Build a bundle for this platform (Windows, Android). Adds the Bundle step.

.PARAMETER BundleFilter
    Only these robot names go into the bundle (';' separated).

.EXAMPLE
    # from the Unity project folder
    & '.\Assets\SmartXR.RobotImport\Tools~\roboterbibliothek-holen.ps1' -UrdfFilter 'abbIrb120.urdf;kuka_kr10_support/urdf/kr10r1100sixx.urdf;fetch.urdf'

.EXAMPLE
    & '.\Assets\SmartXR.RobotImport\Tools~\roboterbibliothek-holen.ps1' -BundleTarget Windows

.EXAMPLE
    # your own robot, from anywhere on disk
    & '.\Assets\SmartXR.RobotImport\Tools~\roboterbibliothek-holen.ps1' -UrdfRoot D:\my_robot_description
#>

[CmdletBinding()]
param(
    [string]$ProjectPath,
    [string]$UrdfRoot = '',
    [string]$UrdfFile = '',
    [string]$UnityPath,
    [string]$DatasetUrl = 'https://github.com/Daniella1/urdf_files_dataset.git',
    [string]$DatasetCommit = '81f4cdac42c3a51ba88833180db5bf3697988c87',
    [string]$UrdfFilter = '',
    [int]$Limit = 0,
    [string[]]$Steps = @('Clone', 'Open', 'Materials', 'Import', 'Anchor', 'Check', 'Tests'),
    [switch]$SkipExisting,
    [ValidateSet('', 'auto', 'y', 'z', 'both')][string]$Axis = '',
    [string]$BundleTarget = '',
    [string]$BundleFilter = '',
    [string]$BundleOut = '',
    [int]$MinFreeGB = 25,
    [string]$LogDir
)

$ErrorActionPreference = 'Stop'
$started = Get-Date

function Write-Step([string]$text) { Write-Host ''; Write-Host "== $text" -ForegroundColor Cyan }
function Fail([string]$text) { Write-Host "FAILED: $text" -ForegroundColor Red; exit 1 }

# ---------------------------------------------------------------- project
if (-not $ProjectPath) {
    for ($d = $PSScriptRoot; $d; $d = Split-Path $d -Parent) {
        if (Test-Path (Join-Path $d 'ProjectSettings\ProjectVersion.txt')) { $ProjectPath = $d; break }
    }
    if (-not $ProjectPath) { Fail "no Unity project above $PSScriptRoot; pass -ProjectPath." }
}
$ProjectPath = (Resolve-Path $ProjectPath).Path
$versionFile = Join-Path $ProjectPath 'ProjectSettings\ProjectVersion.txt'
if (-not (Test-Path $versionFile)) { Fail "$ProjectPath is not a Unity project (no ProjectSettings\ProjectVersion.txt)." }
$version = ((Select-String -Path $versionFile -Pattern 'm_EditorVersion: (.+)').Matches[0].Groups[1].Value).Trim()

if (-not $UnityPath) { $UnityPath = "C:\Program Files\Unity\Hub\Editor\$version\Editor\Unity.exe" }
if (-not (Test-Path $UnityPath)) { Fail "Unity $version not found at $UnityPath. Install it with the Unity Hub or pass -UnityPath." }

# Your own robot: no dataset, and the materials are done by the import step.
$own = [bool]($UrdfRoot -or $UrdfFile)
if ($own -and -not $PSBoundParameters.ContainsKey('Steps')) { $Steps = @('Import', 'Anchor', 'Check') }

if ($BundleTarget -and ($Steps -notcontains 'Bundle')) { $Steps += 'Bundle' }

if (-not $LogDir) { $LogDir = Join-Path $ProjectPath ('RobotImportLogs\run-' + $started.ToString('yyyyMMdd-HHmmss')) }
New-Item -ItemType Directory -Force -Path $LogDir | Out-Null

$repoDir = Join-Path $ProjectPath 'Assets\Robots\repo'
$report  = 'RobotImportLogs/robot-library-import.json'

Write-Host "Project:  $ProjectPath"
Write-Host "Unity:    $UnityPath"
Write-Host "Dataset:  $DatasetUrl @ $DatasetCommit"
Write-Host "Steps:    $($Steps -join ', ')"
Write-Host "Logs:     $LogDir"

# ---------------------------------------------------------------- checks
$drive = (Get-Item $ProjectPath).PSDrive
$freeGB = [math]::Floor($drive.Free / 1GB)
Write-Host "Free:     $freeGB GB on $($drive.Name):"
if ($freeGB -lt $MinFreeGB) { Fail "only $freeGB GB free, at least $MinFreeGB GB are needed (dataset ~2 GB, import output ~4 GB, Library ~5 GB)." }

$lock = Join-Path $ProjectPath 'Temp\UnityLockfile'
if (Test-Path $lock) {
    try { $s = [IO.File]::Open($lock, 'Open', 'ReadWrite', 'None'); $s.Close() }
    catch { Fail "the project is open in a Unity Editor. Close it first; batch mode needs the project to itself." }
}

# ---------------------------------------------------------------- Unity runner
function Invoke-Unity([string]$name, [string[]]$arguments, [switch]$Graphics) {
    $log = Join-Path $LogDir "$name.log"
    $all = @('-batchmode')
    if (-not $Graphics) { $all += '-nographics' }
    $all += @('-projectPath', "`"$ProjectPath`"", '-logFile', "`"$log`"") + $arguments
    Write-Host "Unity $($arguments -join ' ')"
    $t = Get-Date
    $p = Start-Process -FilePath $UnityPath -ArgumentList $all -Wait -PassThru -NoNewWindow
    $minutes = [math]::Round(((Get-Date) - $t).TotalMinutes, 1)
    $errors = @()
    if (Test-Path $log) { $errors = @(Select-String -Path $log -Pattern 'error CS\d+' | Select-Object -First 5) }
    Write-Host "  exit $($p.ExitCode) after $minutes min, log: $log"
    if ($errors.Count -gt 0) {
        $errors | ForEach-Object { Write-Host "  $($_.Line)" -ForegroundColor Red }
        Fail "${name}: the project has compile errors."
    }
    return $p.ExitCode
}

# git writes progress to stderr. Windows PowerShell 5.1 turns that into
# errors once stderr is redirected, and with 'Stop' the script would end
# after a successful fetch. So git runs with 'Continue' and its output is
# passed through as plain text; only the exit code decides.
function Invoke-Git([string[]]$arguments, [switch]$Quiet) {
    $old = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $out = & git -c core.longpaths=true @arguments 2>&1 | ForEach-Object { "$_" }
    } finally {
        $ErrorActionPreference = $old
    }
    if (-not $Quiet) { $out | ForEach-Object { Write-Host "  $_" } }
    if ($LASTEXITCODE -ne 0) {
        if ($Quiet) { return $null }
        Fail "git $($arguments -join ' ') returned $LASTEXITCODE"
    }
    return $out
}

# ---------------------------------------------------------------- Clone
if ($Steps -contains 'Clone') {
    Write-Step 'Clone the dataset (pinned)'
    if (-not (Get-Command git -ErrorAction SilentlyContinue)) { Fail 'git is required.' }

    if ((Test-Path (Join-Path $repoDir 'urdf_files')) -and -not (Test-Path (Join-Path $repoDir '.git'))) {
        Write-Host "$repoDir exists but is no git clone; using it as it is (commit unknown)." -ForegroundColor Yellow
    } else {
        # Also picks up a clone that was interrupted: init is harmless on an
        # existing repository, and fetching one commit by its hash needs no
        # branch and no remote.
        New-Item -ItemType Directory -Force -Path $repoDir | Out-Null
        $head = Invoke-Git @('-C', $repoDir, 'rev-parse', '--verify', '--quiet', 'HEAD') -Quiet
        if ($head -and ("$head".Trim() -eq $DatasetCommit)) {
            Write-Host "already at $DatasetCommit"
        } else {
            $t = Get-Date
            Invoke-Git @('-C', $repoDir, 'init', '--quiet') | Out-Null
            Invoke-Git @('-C', $repoDir, 'fetch', '--depth', '1', $DatasetUrl, $DatasetCommit) | Out-Null
            Invoke-Git @('-C', $repoDir, 'checkout', '--quiet', '--force', 'FETCH_HEAD') | Out-Null
            Write-Host "fetched and checked out in $([math]::Round(((Get-Date) - $t).TotalMinutes, 1)) min"
        }
    }
    $n = @(Get-ChildItem -Path (Join-Path $repoDir 'urdf_files') -Recurse -Filter *.urdf -File).Count
    Write-Host "$n URDF files"
}

# ---------------------------------------------------------------- Unity steps
if ($Steps -contains 'Open') {
    Write-Step 'Open the project once (imports the dataset; the first time 20 to 60 min)'
    $code = Invoke-Unity '1-open' @('-quit')
    if ($code -ne 0) { Fail "opening the project returned $code" }
}

if ($Steps -contains 'Materials') {
    Write-Step 'Materials: extract embedded legacy materials, convert to URP'
    $code = Invoke-Unity '2-materials' @('-executeMethod', 'SmartXR.RobotImport.RobotLibraryBatch.PrepareMaterials')
    if ($code -ne 0) { Fail "materials step returned $code" }
}

if ($Steps -contains 'Import') {
    Write-Step 'Import URDF -> prefabs'
    $a = @('-executeMethod', 'SmartXR.RobotImport.RobotLibraryBatch.Import', '-report', $report)
    if ($UrdfFilter) { $a += @('-urdfFilter', "`"$UrdfFilter`"") }
    if ($UrdfRoot) { $a += @('-urdfRoot', "`"$UrdfRoot`"") }
    if ($UrdfFile) { $a += @('-urdfFile', "`"$UrdfFile`"") }
    if ($Limit -gt 0) { $a += @('-limit', "$Limit") }
    if ($SkipExisting) { $a += '-skipExisting' }
    if ($Axis) { $a += @('-axis', $Axis) }
    $code = Invoke-Unity '3-import' $a
    if ($code -ne 0) { Fail "import returned $code (2 = stopped early, 3 = nothing imported)" }
}

if ($Steps -contains 'Anchor') {
    Write-Step 'Anchor: one immovable articulation root per prefab'
    $code = Invoke-Unity '4-anchor' @('-executeMethod', 'SmartXR.RobotImport.RobotLibraryBatch.Anchor')
    if ($code -ne 0) { Fail "anchoring returned ${code}: some prefab cannot be anchored, see the log" }
}

if ($Steps -contains 'Check') {
    Write-Step 'Check: bodies, joints, meshes, materials, one root, report vs folder'
    $code = Invoke-Unity '5-check' @('-executeMethod', 'SmartXR.RobotImport.RobotLibraryBatch.Check', '-report', $report)
    if ($code -ne 0) { Fail "check returned $code, see RobotImportLogs\robot-library-check.json" }
}

if ($Steps -contains 'Tests') {
    Write-Step 'PlayMode tests: catalogue (A6) and pedestal physics (A7)'
    $xml = Join-Path $LogDir 'tests.xml'
    $code = Invoke-Unity '6-tests' @('-runTests', '-testPlatform', 'PlayMode',
        '-assemblyNames', 'SmartXR.RobotImport.Tests', '-testResults', "`"$xml`"") -Graphics
    if ($code -ne 0) { Fail "tests returned $code (2 = tests failed), results: $xml" }
}

if ($Steps -contains 'Bundle') {
    Write-Step "Bundle for $BundleTarget"
    $a = @('-executeMethod', 'SmartXR.RobotImport.RobotLibraryBatch.Bundle')
    if ($BundleTarget) { $a += @('-bundleTarget', $BundleTarget) }
    if ($BundleFilter) { $a += @('-bundleFilter', "`"$BundleFilter`"") }
    if ($BundleOut) { $a += @('-bundleOut', "`"$BundleOut`"") }
    $code = Invoke-Unity '7-bundle' $a -Graphics
    if ($code -ne 0) { Fail "bundle build returned $code" }
}

# ---------------------------------------------------------------- summary
Write-Step 'Summary'
$reportFile = Join-Path $ProjectPath $report
# An own import writes robot-library-import-<folder>.json; show the newest.
$newest = Get-ChildItem -Path (Join-Path $ProjectPath 'RobotImportLogs') -Filter 'robot-library-import*.json' -ErrorAction SilentlyContinue |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
if ($newest) { $reportFile = $newest.FullName }
if (Test-Path $reportFile) {
    $r = Get-Content $reportFile -Raw | ConvertFrom-Json
    Write-Host "URDFs found $($r.urdfsFound), selected $($r.urdfsSelected), names $($r.namesSelected)"
    Write-Host "imported $($r.imported), failed $($r.failed), duplicate sources skipped $($r.skippedDuplicates), kept $($r.skippedExisting)"
    Write-Host "rest pose moved into the joint limits: $($r.robotsWithRestPoseClamped) robots"
    if ($r.renamed.Count -gt 0) {
        Write-Host "renamed (generic file names, prefab is <package>_<name>):"
        $r.renamed | ForEach-Object { Write-Host "  $_" }
    }
    Write-Host "dataset commit $($r.datasetCommit)"
    Write-Host "report: $reportFile"
}
Write-Host ("done in {0} min" -f [math]::Round(((Get-Date) - $started).TotalMinutes, 1)) -ForegroundColor Green
exit 0
