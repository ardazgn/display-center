<#
.SYNOPSIS
    Tests Display Center and builds the release packages.

.DESCRIPTION
    Publishes DisplayCenter.exe and DisplayCenter.Probe.exe as self-contained, single-file win-x64
    programs, checks that both start with simulated monitors, and packs each into its own zip with a
    SHA-256 file. Each zip holds the program, the licence and THIRD-PARTY-NOTICES.txt, which is written
    from the licence files of the packages and runtime packs that went into that program, and from the
    fixed texts in build\notices for what those do not say.
    Runs in Windows PowerShell 5.1 and later. Needs the .NET SDK named in global.json.

.PARAMETER Output
    Folder for the results. Default: %USERPROFILE%\.build\display-center-publish (outside the source
    tree). The script replaces the "package" subfolder and the zips of the same version; it deletes
    nothing else there.

.PARAMETER Version
    Version to stamp into the programs and the zip names. Default: the one in Directory.Build.props.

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

# A fixed text from build\notices.
function Read-Notice {
    param([string]$Name)
    return (Get-Content (Join-Path $PSScriptRoot "notices\$Name") -Raw -Encoding UTF8).TrimEnd()
}

# Which runtime packs the program contains, which decides what has to be said about Microsoft's own files.
# build\notices\microsoft-*.txt name those files. This stops the build when that may no longer be true.
function Get-RuntimePacks {
    param($Deps)

    $core = 'Microsoft.NETCore.App.Runtime.win-x64'
    $desktop = 'Microsoft.WindowsDesktop.App.Runtime.win-x64'
    $expected = @{
        'coreclr.dll'                 = $core
        'PresentationNative_cor3.dll' = $desktop
        'vcruntime140_cor3.dll'       = $desktop
        'wpfgfx_cor3.dll'             = $desktop
        'D3DCompiler_47_cor3.dll'     = $desktop
    }

    $packs = @()
    foreach ($target in $Deps.targets.PSObject.Properties) {
        foreach ($library in $target.Value.PSObject.Properties) {
            $name = ($library.Name -split '/')[0]
            $isPack = $name -like 'runtimepack.*'
            $name = $name -replace '^runtimepack\.', ''
            if ($isPack) {
                if ($name -ne $core -and $name -ne $desktop) {
                    throw "New runtime pack $name. Check its licence and update build\notices and this script."
                }

                $packs += $name
            }

            $native = $library.Value.PSObject.Properties['native']
            if (-not $native) { continue }
            foreach ($file in $native.Value.PSObject.Properties) {
                $leaf = ($file.Name -split '/')[-1]
                if ($expected.ContainsKey($leaf) -and $expected[$leaf] -ne $name) {
                    throw "$leaf came from $name, not from $($expected[$leaf]). Update build\notices and this script."
                }
            }
        }
    }

    return @($packs | Sort-Object -Unique)
}

# The licence files of everything that was bundled into a program, taken from the restored packages.
# The list of what was bundled is the .deps.json that goes into the single file.
function Write-Notices {
    param([string]$Project, [string]$Destination)

    $query = @('msbuild', $Project, '-p:Configuration=Release', '-p:RuntimeIdentifier=win-x64')
    $properties = (& $script:dotnet @query '-getProperty:IntermediateOutputPath,AssemblyName,NuGetPackageRoot' |
            Out-String | ConvertFrom-Json).Properties
    if ($LASTEXITCODE -ne 0) { throw "Could not read the properties of $Project." }
    $intermediate = $properties.IntermediateOutputPath
    if (-not [IO.Path]::IsPathRooted($intermediate)) {
        $intermediate = Join-Path (Split-Path -Parent (Join-Path $root $Project)) $intermediate
    }

    $deps = Get-Content (Join-Path $intermediate "$($properties.AssemblyName).deps.json") -Raw | ConvertFrom-Json

    $rule = '=' * 100
    $text = New-Object Text.StringBuilder
    $null = $text.AppendLine("Third-party notices for $($properties.AssemblyName).exe")
    $null = $text.AppendLine()
    $null = $text.AppendLine('The program is a single file that also contains the components below. The texts are copied from the')
    $null = $text.AppendLine('files in the NuGet packages and runtime packs it was built from, unless another source is named.')
    $packs = Get-RuntimePacks $deps
    $hasDesktop = $packs -contains 'Microsoft.WindowsDesktop.App.Runtime.win-x64'
    $null = $text.AppendLine().AppendLine((Read-Notice 'microsoft-runtime.txt'))
    if ($hasDesktop) { $null = $text.AppendLine((Read-Notice 'microsoft-desktop.txt')) }
    $seen = @{}
    foreach ($library in $deps.libraries.PSObject.Properties) {
        if ($library.Value.type -eq 'project') { continue }
        $name, $packageVersion = $library.Name -split '/'
        $name = $name -replace '^runtimepack\.', ''
        $folder = Join-Path $properties.NuGetPackageRoot (Join-Path $name.ToLowerInvariant() $packageVersion)
        [xml]$nuspec = Get-Content (Join-Path $folder "$($name.ToLowerInvariant()).nuspec") -Raw -Encoding UTF8
        $metadata = $nuspec.package.metadata

        $null = $text.AppendLine().AppendLine($rule).AppendLine("$name $packageVersion")
        foreach ($field in 'copyright', 'license', 'licenseUrl', 'projectUrl') {
            $node = $metadata.SelectSingleNode("*[local-name()='$field']")
            if ($node) { $null = $text.AppendLine("${field}: $($node.InnerText)") }
        }

        $null = $text.AppendLine($rule)
        # Culture-invariant: with Turkish regional settings "LICENSE" would not match "license".
        $options = [Text.RegularExpressions.RegexOptions]'IgnoreCase, CultureInvariant'
        $files = @(Get-ChildItem $folder -File |
                Where-Object { [regex]::IsMatch($_.Name, '^(licen[sc]e|third-?party-?notices)(\.(txt|md))?$', $options) } |
                Sort-Object Name)
        if (-not ($files | Where-Object { [regex]::IsMatch($_.Name, '^licen', $options) })) {
            $null = $text.AppendLine()
            $null = $text.AppendLine('This package contains no licence file. What it declares is listed above.')
            $repository = $metadata.SelectSingleNode("*[local-name()='repository']")
            if ($repository -and $repository.url -eq 'https://github.com/dotnet/dotnet') {
                $null = $text.AppendLine("It is built from $($repository.url), as is the .NET runtime, whose licence text is above.")
            }
        }

        foreach ($file in $files) {
            $hash = (Get-FileHash $file.FullName -Algorithm SHA256).Hash
            $null = $text.AppendLine().AppendLine("--- $($file.Name) ---").AppendLine()
            if ($seen.ContainsKey($hash)) {
                $null = $text.AppendLine("The same text as $($seen[$hash]).")
            }
            else {
                $seen[$hash] = "$($file.Name) of $name $packageVersion"
                $null = $text.AppendLine((Get-Content $file.FullName -Raw -Encoding UTF8).TrimEnd())
            }
        }
    }

    # WPF and Windows Forms have notices that their runtime pack does not carry.
    if ($hasDesktop) {
        foreach ($part in @(@('wpf', 'wpf.txt'), @('winforms', 'winforms.txt'))) {
            $null = $text.AppendLine().AppendLine($rule)
            $null = $text.AppendLine("https://github.com/dotnet/$($part[0]), THIRD-PARTY-NOTICES.TXT at tag v10.0.0")
            $null = $text.AppendLine($rule).AppendLine()
            $null = $text.AppendLine((Read-Notice $part[1]))
        }
    }

    Set-Content -Path $Destination -Value $text.ToString() -Encoding UTF8
}

# Packs a folder into a zip and writes the hash beside it.
function New-Package {
    param([string]$Folder, [string]$Zip)

    if (Test-Path $Zip) { Remove-Item $Zip -Force }
    # A virus scanner can still hold a program that has just run, so try again for a moment.
    for ($attempt = 1; ; $attempt++) {
        try {
            Compress-Archive -Path (Join-Path $Folder '*') -DestinationPath $Zip -CompressionLevel Optimal -Force
            break
        }
        catch {
            if ($attempt -ge 10) { throw }
            Start-Sleep -Seconds 2
        }
    }

    $hash = (Get-FileHash $Zip -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $(Split-Path -Leaf $Zip)" | Set-Content "$Zip.sha256" -Encoding Ascii

    Write-Host ''
    Get-ChildItem $Folder | ForEach-Object { Write-Host ('{0,-40} {1,8:N1} MB' -f $_.Name, ($_.Length / 1MB)) }
    Write-Host ('{0,-40} {1,8:N1} MB' -f (Split-Path -Leaf $Zip), ((Get-Item $Zip).Length / 1MB))
    Write-Host "SHA-256 $hash"
}

function Test-Package {
    param([string]$AppFolder, [string]$ProbeFolder)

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
        $code = Start-AndWait (Join-Path $AppFolder 'DisplayCenter.exe') @('--snapshot', "`"$snapshots`"")
        $timer.Stop()
        $failure = Join-Path $snapshots 'error.txt'
        if (Test-Path $failure) { throw "The snapshot run failed: $(Get-Content $failure -Raw)" }
        if ($code -ne 0) { throw "DisplayCenter.exe --snapshot exited with code $code." }
        $images = @(Get-ChildItem $snapshots -Filter *.png).Count
        if ($images -eq 0) { throw 'The snapshot run produced no images.' }
        Write-Host ("DisplayCenter.exe rendered {0} images in {1:N1} s." -f $images, $timer.Elapsed.TotalSeconds)

        $listing = Join-Path $scratch 'probe.txt'
        $code = Start-AndWait (Join-Path $ProbeFolder 'DisplayCenter.Probe.exe') @('--demo') $listing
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

    $programs = @(
        @{ Name = 'DisplayCenter'; Project = $app },
        @{ Name = 'DisplayCenter.Probe'; Project = $probe }
    )
    foreach ($program in $programs) {
        $folder = Join-Path $package $program.Name
        New-Item -ItemType Directory -Path $folder -Force | Out-Null
        Invoke-Dotnet (@('publish', $program.Project, '--output', $folder, "-p:Version=$Version") + $publishArguments)
        if (-not (Test-Path (Join-Path $folder "$($program.Name).exe"))) { throw "$($program.Name).exe was not published." }

        Copy-Item (Join-Path $root 'LICENSE') (Join-Path $folder 'LICENSE.txt')
        Write-Notices $program.Project (Join-Path $folder 'THIRD-PARTY-NOTICES.txt')
    }

    if (-not $SkipSmokeTest) {
        Test-Package (Join-Path $package 'DisplayCenter') (Join-Path $package 'DisplayCenter.Probe')
    }

    foreach ($program in $programs) {
        New-Package (Join-Path $package $program.Name) (Join-Path $Output "$($program.Name)-$Version-win-x64.zip")
    }

    Write-Host ''
    Write-Host "Results in $Output"
}
finally {
    Pop-Location
}
