<#
.SYNOPSIS
    Tests Display Center and builds the release package.

.DESCRIPTION
    Publishes DisplayCenter.exe and DisplayCenter.Probe.exe as self-contained, single-file win-x64
    programs, checks that both start with simulated monitors, and packs them into a zip with a SHA-256
    file. Runs in Windows PowerShell 5.1 and later. Needs the .NET SDK named in global.json.

.PARAMETER Output
    Folder for the results. Default: %USERPROFILE%\.build\display-center-publish (outside the source
    tree). The script replaces the "package" subfolder and the zip of the same version; it deletes
    nothing else there.

.PARAMETER Version
    Version to stamp into the programs and the zip name. Default: the one in Directory.Build.props.

.PARAMETER SkipTests
    Do not run the tests first.

.PARAMETER SkipSmokeTest
    Do not start the published programs afterwards.
#>
[CmdletBinding()]
param(
    [string]$Output = (Join-Path $env:USERPROFILE '.build\display-center-publish'),
    [string]$Version,
    [switch]$SkipTests,
    [switch]$SkipSmokeTest
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$app = 'src\DisplayCenter.App\DisplayCenter.App.csproj'
$probe = 'tools\DisplayCenter.Probe\DisplayCenter.Probe.csproj'

# Kept here, not in the project files: a normal build stays a normal framework-dependent build.
# No trimming: WPF does not support it. No ReadyToRun for our own code: it made the exe about 19 MB
# larger and did not make it start faster (the .NET and WPF libraries are precompiled already).
$publishArguments = @(
    '--configuration', 'Release',
    '--runtime', 'win-x64',
    '--self-contained',
    '-p:PublishSingleFile=true',
    '-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:EnableCompressionInSingleFile=true',
    '-p:DebugType=none',
    '-p:DebugSymbols=false'
)

function Find-Dotnet {
    $command = Get-Command dotnet -CommandType Application -ErrorAction SilentlyContinue |
        Select-Object -First 1
    if ($command) { return $command.Source }
    $installed = Join-Path $env:ProgramFiles 'dotnet\dotnet.exe'
    if (Test-Path $installed) { return $installed }
    throw 'The .NET SDK was not found. Install the version named in global.json.'
}

function Invoke-Dotnet {
    param([string[]]$Arguments)
    & $script:dotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($Arguments[0]) failed with exit code $LASTEXITCODE." }
}

# Starts a program, waits for it and returns its exit code. A window application does not set
# $LASTEXITCODE, so it cannot be called with "&".
function Start-AndWait {
    param([string]$Path, [string[]]$Arguments, [string]$StandardOutput)
    $options = @{ FilePath = $Path; ArgumentList = $Arguments; PassThru = $true }
    if ($StandardOutput) {
        $options.RedirectStandardOutput = $StandardOutput
        $options.NoNewWindow = $true
    }

    $process = Start-Process @options
    $null = $process.Handle  # Without this, ExitCode can come back empty.
    if (-not $process.WaitForExit(300000)) {
        $process.Kill()
        throw "$Path did not finish within five minutes."
    }

    return $process.ExitCode
}

function Test-Package {
    param([string]$Folder)

    $scratch = Join-Path ([IO.Path]::GetTempPath()) ('DisplayCenter-smoke-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $scratch | Out-Null
    $demoBefore = $env:DISPLAYCENTER_DEMO
    $dryRunBefore = $env:DISPLAYCENTER_DRY_RUN
    try {
        # Simulated monitors only, and no writes even if something were wrong with that.
        $env:DISPLAYCENTER_DEMO = '1'
        $env:DISPLAYCENTER_DRY_RUN = '1'

        # Renders every screen, so WPF and its native libraries have to load from the single file.
        $snapshots = Join-Path $scratch 'snapshots'
        $timer = [Diagnostics.Stopwatch]::StartNew()
        $code = Start-AndWait (Join-Path $Folder 'DisplayCenter.exe') @('--snapshot', "`"$snapshots`"")
        $timer.Stop()
        $failure = Join-Path $snapshots 'error.txt'
        if (Test-Path $failure) { throw "The snapshot run failed: $(Get-Content $failure -Raw)" }
        if ($code -ne 0) { throw "DisplayCenter.exe --snapshot exited with code $code." }
        $images = @(Get-ChildItem $snapshots -Filter *.png).Count
        if ($images -eq 0) { throw 'The snapshot run produced no images.' }
        Write-Host ("DisplayCenter.exe rendered {0} images in {1:N1} s." -f $images, $timer.Elapsed.TotalSeconds)

        $listing = Join-Path $scratch 'probe.txt'
        $code = Start-AndWait (Join-Path $Folder 'DisplayCenter.Probe.exe') @('--demo') $listing
        if ($code -ne 0) { throw "DisplayCenter.Probe.exe --demo exited with code $code." }
        Write-Host 'DisplayCenter.Probe.exe listed the simulated monitors.'
    }
    finally {
        $env:DISPLAYCENTER_DEMO = $demoBefore
        $env:DISPLAYCENTER_DRY_RUN = $dryRunBefore
        Remove-Item $scratch -Recurse -Force -ErrorAction SilentlyContinue
    }
}

$dotnet = Find-Dotnet
# A relative -Output means relative to where the caller is, not to the repository.
$Output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)

Push-Location $root  # global.json is looked up from the current folder.
try {
    if (-not $Version) {
        $Version = (& $dotnet msbuild $app -getProperty:Version)
        if ($LASTEXITCODE -ne 0) { throw 'Could not read the version from the project.' }
        $Version = "$Version".Trim()
    }

    if ($Version -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$') {
        throw "'$Version' is not a version such as 1.2.3 or 1.2.3-beta.1."
    }

    if (-not $SkipTests) {
        Invoke-Dotnet @('test', '--solution', 'DisplayCenter.slnx', '--configuration', 'Release')
    }

    $package = Join-Path $Output 'package'
    if (Test-Path $package) { Remove-Item $package -Recurse -Force }
    New-Item -ItemType Directory -Path $package -Force | Out-Null

    foreach ($project in $app, $probe) {
        Invoke-Dotnet (@('publish', $project, '--output', $package, "-p:Version=$Version") + $publishArguments)
    }

    foreach ($name in 'DisplayCenter.exe', 'DisplayCenter.Probe.exe') {
        if (-not (Test-Path (Join-Path $package $name))) { throw "$name was not published." }
    }

    Copy-Item (Join-Path $root 'LICENSE') (Join-Path $package 'LICENSE.txt')

    if (-not $SkipSmokeTest) { Test-Package $package }

    $zip = Join-Path $Output "DisplayCenter-$Version-win-x64.zip"
    if (Test-Path $zip) { Remove-Item $zip -Force }
    # A virus scanner can still hold a program that has just run, so try again for a moment.
    for ($attempt = 1; ; $attempt++) {
        try {
            Compress-Archive -Path (Join-Path $package '*') -DestinationPath $zip -CompressionLevel Optimal -Force
            break
        }
        catch {
            if ($attempt -ge 10) { throw }
            Start-Sleep -Seconds 2
        }
    }

    $hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $(Split-Path -Leaf $zip)" | Set-Content "$zip.sha256" -Encoding Ascii

    Write-Host ''
    Get-ChildItem $package | ForEach-Object { Write-Host ('{0,-26} {1,8:N1} MB' -f $_.Name, ($_.Length / 1MB)) }
    Write-Host ('{0,-26} {1,8:N1} MB' -f (Split-Path -Leaf $zip), ((Get-Item $zip).Length / 1MB))
    Write-Host "SHA-256 $hash"
    Write-Host "Results in $Output"
}
finally {
    Pop-Location
}
