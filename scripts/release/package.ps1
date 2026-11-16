<#
.SYNOPSIS
    Builds the portable and requires-dotnet10 release zips from one source version.

.DESCRIPTION
    Run it from cmd or PowerShell in the repository root (Windows PowerShell 5.1 or newer):

        powershell -NoProfile -ExecutionPolicy Bypass -File scripts\release\package.ps1

    Steps:
      1. Check that dotnet exists. Read the version from Directory.Build.props.
      2. Delete the old artifacts of this version in release-artifacts\.
      3. Run the tests of both test projects (Release). A failed test or a project with zero tests fails.
      4. Publish two win-x64 single files: self-contained and framework-dependent.
      5. Check that the publish folder holds only TurboSkimmer.exe.
      6. Check each host mode. The dependent build must resolve WindowsDesktop.App 10.x.
      7. Run "TurboSkimmer.exe --version" and "TurboSkimmer.exe --self-test --report <file>".
      8. Zip each TurboSkimmer.exe with README.md. Print paths, sizes and three-run timing medians.

    Every native command has its exit code checked. Any failure stops the script with exit code 1.
    The script deletes its temp folder at the end, also after a failure.

.NOTES
    T24 measurement, 2026-11-15, Windows 11, SDK 10.0.203, runtime 10.0.7, version 0.2.2:
      Build                 ReadyToRun  exe MiB  zip MiB  first pipeline ms  Speed total ms
      portable              on          248.10   89.34       574                968
      requires-dotnet10     on           26.34    6.51       396                923
      dependent comparison  off          25.90    6.30       430                941

    Times are medians of three fresh processes, each with a fresh extraction folder. The OS cache stays.
    First pipeline = OCR + layout + render of the first 1280x720 self-test page, after OCR warm-up.
    Speed total = the later, warm 2560x1440 pipeline. Neither includes startup, capture or display.
    ReadyToRun stays on for both builds. It reduced the dependent build's first pipeline by 34 ms here.
    Compression stays off (T12 measured slower starts). The zip compresses the exe. WPF does not support trimming.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$RepoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).Path
$AppProject = Join-Path $RepoRoot 'src\TurboSkimmer.App\TurboSkimmer.App.csproj'
$TestProjects = @('TurboSkimmer.Core.Tests', 'TurboSkimmer.Windows.Tests')
$ArtifactsDir = Join-Path $RepoRoot 'release-artifacts'
$Readme = Join-Path $RepoRoot 'README.md'
$ExeName = 'TurboSkimmer.exe'
$ExeTimeoutSeconds = 180
$WorkDir = Join-Path ([IO.Path]::GetTempPath()) ('TurboSkimmer-release-' + [guid]::NewGuid().ToString('N'))

function Write-Step([string] $Text) {
    Write-Host ''
    Write-Host "==> $Text"
}

function Invoke-Native {
    <#
    .SYNOPSIS
        Runs a native command, prints its output and throws on a non-zero exit code.
    .DESCRIPTION
        Windows PowerShell 5.1 turns stderr lines of a native command into errors when the output is redirected.
        With $ErrorActionPreference = 'Stop' one warning line on stderr would stop the script, so this function
        lowers the preference for the call and checks $LASTEXITCODE instead.
    .OUTPUTS
        The output lines as strings, when -Capture is set. Otherwise the lines go to the console.
    #>
    param(
        [Parameter(Mandatory = $true)] [string] $FilePath,
        [Parameter(Mandatory = $true)] [string[]] $Arguments,
        [switch] $Capture
    )

    Write-Host "+ $FilePath $($Arguments -join ' ')"
    $lines = New-Object System.Collections.Generic.List[string]
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & $FilePath @Arguments 2>&1 | ForEach-Object {
            $line = "$_"
            if ($Capture) { $lines.Add($line) } else { Write-Host $line }
        }
        $exitCode = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $previous
    }

    if ($exitCode -ne 0) {
        if ($Capture) { $lines | ForEach-Object { Write-Host $_ } }
        throw "'$FilePath $($Arguments -join ' ')' failed with exit code $exitCode."
    }

    if ($Capture) { return , $lines.ToArray() }
}

function ConvertTo-ArgumentString([string[]] $Arguments) {
    # Start-Process joins its arguments with spaces and does not quote them. Paths here can contain spaces.
    $quoted = foreach ($argument in $Arguments) {
        if ($argument.Contains('"')) { throw "An argument for $ExeName contains a double quote: $argument" }
        if ($argument -match '\s') { '"' + $argument + '"' } else { $argument }
    }
    return ($quoted -join ' ')
}

function Invoke-Exe {
    <#
    .SYNOPSIS
        Runs the published GUI exe, waits at most $ExeTimeoutSeconds and returns its exit code and output.
    .DESCRIPTION
        PowerShell does not wait for a WinExe, so the call uses Start-Process -PassThru. Start-Process -Wait has
        no timeout, so the function waits with WaitForExit and stops the process when the time is over.
    #>
    param(
        [Parameter(Mandatory = $true)] [string] $Exe,
        [Parameter(Mandatory = $true)] [string[]] $Arguments,
        [hashtable] $Environment = @{}
    )

    $stdout = Join-Path $WorkDir ('stdout-' + [guid]::NewGuid().ToString('N') + '.txt')
    $stderr = Join-Path $WorkDir ('stderr-' + [guid]::NewGuid().ToString('N') + '.txt')
    $argumentString = ConvertTo-ArgumentString $Arguments
    Write-Host "+ $Exe $argumentString"

    $saved = @{}
    foreach ($name in $Environment.Keys) {
        $saved[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
        [Environment]::SetEnvironmentVariable($name, $Environment[$name], 'Process')
    }

    try {
        $watch = [Diagnostics.Stopwatch]::StartNew()
        $process = Start-Process -FilePath $Exe -ArgumentList $argumentString -PassThru -WindowStyle Hidden `
            -RedirectStandardOutput $stdout -RedirectStandardError $stderr
        # Windows PowerShell 5.1 loses the exit code unless the script reads the handle while the process runs.
        $null = $process.Handle
        if (-not $process.WaitForExit($ExeTimeoutSeconds * 1000)) {
            Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
            throw "$ExeName $argumentString did not end within $ExeTimeoutSeconds s. The script stopped it."
        }

        $process.WaitForExit()
        $watch.Stop()
    }
    finally {
        foreach ($name in $saved.Keys) {
            [Environment]::SetEnvironmentVariable($name, $saved[$name], 'Process')
        }
    }

    $result = [pscustomobject]@{
        ExitCode = $process.ExitCode
        StdOut   = [IO.File]::ReadAllText($stdout)
        StdErr   = [IO.File]::ReadAllText($stderr)
        Seconds  = $watch.Elapsed.TotalSeconds
    }
    Remove-Item -LiteralPath $stdout, $stderr -Force
    return $result
}

function Get-Version {
    $lines = Invoke-Native -FilePath 'dotnet' -Capture -Arguments @(
        'msbuild', $AppProject, '-nologo', '-nodeReuse:false', '-getProperty:Version', '-p:Configuration=Release')
    $version = ((@($lines | Where-Object { $_.Trim() -ne '' }) | Select-Object -Last 1) + '').Trim()
    if ($version -notmatch '^\d+\.\d+\.\d+([-+][0-9A-Za-z.-]+)?$') {
        throw "The version from Directory.Build.props is not valid: '$version'."
    }

    return $version
}

function Remove-OldArtifacts([string[]] $Paths) {
    if (-not (Test-Path -LiteralPath $ArtifactsDir)) {
        New-Item -ItemType Directory -Path $ArtifactsDir | Out-Null
    }

    # Exact names only: a pattern such as "TurboSkimmer-0.1.0-*" would also delete the files of 0.1.0-beta.
    foreach ($path in $Paths) {
        if (Test-Path -LiteralPath $path) {
            Write-Host "Delete $path"
            Remove-Item -LiteralPath $path -Force
        }
    }
}

function Invoke-Tests {
    foreach ($name in $TestProjects) {
        $project = Join-Path $RepoRoot "tests\$name\$name.csproj"
        $resultsDir = Join-Path $RepoRoot "TestResults\$name"
        $trx = Join-Path $resultsDir "$name.trx"
        if (Test-Path -LiteralPath $trx) { Remove-Item -LiteralPath $trx -Force }

        Invoke-Native -FilePath 'dotnet' -Arguments @(
            'test', $project, '-c', 'Release', '--nologo', '--disable-build-servers',
            '--logger', "trx;LogFileName=$name.trx", '--results-directory', $resultsDir)

        # dotnet test exits 0 when it finds no tests. The TRX counters show how many tests really ran.
        if (-not (Test-Path -LiteralPath $trx)) { throw "$name wrote no test results to $trx." }
        $counters = ([xml](Get-Content -LiteralPath $trx -Raw)).TestRun.ResultSummary.Counters
        $total = [int]$counters.total
        $executed = [int]$counters.executed
        $passed = [int]$counters.passed
        $failed = [int]$counters.failed
        Write-Host "${name}: total=$total executed=$executed passed=$passed failed=$failed"
        if ($executed -eq 0) { throw "$name ran zero tests." }
        if ($failed -gt 0 -or $passed -ne $executed) { throw "$name has $failed failed and $($executed - $passed) not passed tests." }
    }
}

function Invoke-Publish([string] $PublishDir, [bool] $SelfContained, [bool] $ReadyToRun = $true) {
    # --artifacts-path keeps the publish build out of the bin and obj folders of the source tree.
    # SDK 10.0.203 infers self-contained publishing for PublishSingleFile despite --self-contained false.
    $contained = $SelfContained.ToString().ToLowerInvariant()
    Invoke-Native -FilePath 'dotnet' -Arguments @(
        'publish', $AppProject, '-c', 'Release', '-r', 'win-x64', '--self-contained', $contained,
        "-p:SelfContained=$contained", "-p:PublishSelfContained=$contained",
        '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:DebugType=none',
        "-p:PublishReadyToRun=$($ReadyToRun.ToString().ToLowerInvariant())", '-p:EnableCompressionInSingleFile=false',
        '-p:PublishTrimmed=false',
        '--artifacts-path', (Join-Path $PublishDir 'build'), '-o', (Join-Path $PublishDir 'publish'), '--nologo', '--disable-build-servers')

    $items = @(Get-ChildItem -LiteralPath (Join-Path $PublishDir 'publish') -Force)
    $names = @($items | ForEach-Object { $_.Name })
    if ($items.Count -ne 1 -or $names[0] -ne $ExeName -or $items[0].PSIsContainer) {
        throw "The publish folder must hold only $ExeName. It holds: $($names -join ', ')"
    }

    $exe = $items[0].FullName
    Write-Host ('{0}: {1:N1} MB' -f $ExeName, ($items[0].Length / 1MB))
    return $exe
}

function Test-HostMode([string] $Exe, [hashtable] $Environment, [bool] $SelfContained) {
    # The .NET host trace says how the exe starts. A framework-dependent exe needs an installed .NET runtime.
    $trace = Join-Path $WorkDir ('host-trace-' + [guid]::NewGuid().ToString('N') + '.txt')
    $traceEnvironment = $Environment.Clone()
    $traceEnvironment['DOTNET_HOST_TRACE'] = '1'
    $traceEnvironment['DOTNET_HOST_TRACEFILE'] = $trace
    $traceEnvironment['DOTNET_HOST_TRACE_VERBOSITY'] = '4'
    $run = Invoke-Exe -Exe $Exe -Arguments @('--version') -Environment $traceEnvironment
    if ($run.ExitCode -ne 0) { throw "$ExeName --version (with a host trace) failed with exit code $($run.ExitCode)." }
    if (-not (Test-Path -LiteralPath $trace)) { throw "The .NET host wrote no trace to $trace." }

    $text = [IO.File]::ReadAllText($trace)
    $mode = if ($SelfContained) { 'self-contained' } else { 'framework-dependent' }
    $otherMode = if ($SelfContained) { 'framework-dependent' } else { 'self-contained' }
    if ($text -notmatch "Executing as a $mode app" -or $text -match "Executing as a $otherMode app") {
        throw "$ExeName does not start as a $mode app. Host trace: $trace"
    }
    if (-not $SelfContained -and $text -notmatch "Chose FX version \[[^\r\n]*[\\/]Microsoft\.WindowsDesktop\.App[\\/]10\.\d+\.\d+\]") {
        throw "$ExeName did not resolve Microsoft.WindowsDesktop.App 10.x. Host trace: $trace"
    }

    $bundled = ([regex]::Matches($text, 'found in bundle')).Count
    Write-Host "The exe starts as a $mode app ($bundled assemblies from the bundle)."
    Remove-Item -LiteralPath $trace -Force
}

function Test-Version([string] $Exe, [string] $Version, [hashtable] $Environment) {
    $run = Invoke-Exe -Exe $Exe -Arguments @('--version') -Environment $Environment
    $shown = $run.StdOut.Trim()
    Write-Host ('{0} --version: "{1}" (exit code {2}, {3:N1} s)' -f $ExeName, $shown, $run.ExitCode, $run.Seconds)
    if ($run.ExitCode -ne 0) { throw "$ExeName --version failed with exit code $($run.ExitCode). $($run.StdErr)" }
    if ($shown -ne $Version) { throw "$ExeName --version shows '$shown'. Expected '$Version'." }
}

function Invoke-SelfTest([string] $Exe, [string] $Report, [hashtable] $Environment) {
    if (Test-Path -LiteralPath $Report) { Remove-Item -LiteralPath $Report -Force }
    $run = Invoke-Exe -Exe $Exe -Arguments @('--self-test', '--report', $Report) -Environment $Environment
    Write-Host $run.StdOut.TrimEnd()
    if ($run.StdErr.Trim() -ne '') { Write-Host $run.StdErr.TrimEnd() }
    Write-Host ('{0} --self-test: exit code {1}, {2:N1} s' -f $ExeName, $run.ExitCode, $run.Seconds)
    if ($run.ExitCode -eq 2) { throw "$ExeName --self-test found no OCR language on this PC (exit code 2). Add one; see README.md, Troubleshooting." }
    if ($run.ExitCode -ne 0) { throw "$ExeName --self-test failed with exit code $($run.ExitCode). Report: $Report" }
    if (-not (Test-Path -LiteralPath $Report)) { throw "$ExeName --self-test wrote no report to $Report." }

    $lastLine = (@([IO.File]::ReadAllLines($Report) | Where-Object { $_.Trim() -ne '' }) | Select-Object -Last 1) + ''
    if ($lastLine.Trim() -ne 'Result: PASS') { throw "The self-test report does not end with 'Result: PASS': '$lastLine'." }
}

function New-ReleaseZip([string] $Exe, [string] $ZipPath) {
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $entries = [ordered]@{ $ExeName = $Exe; 'README.md' = $Readme }

    $zip = [IO.Compression.ZipFile]::Open($ZipPath, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($name in $entries.Keys) {
            $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $zip, $entries[$name], $name, [IO.Compression.CompressionLevel]::Optimal)
        }
    }
    finally {
        $zip.Dispose()
    }

    # Read the zip back: exactly these two files, with their full sizes.
    $zip = [IO.Compression.ZipFile]::OpenRead($ZipPath)
    try {
        $found = @($zip.Entries | ForEach-Object { $_.FullName })
        if (($found -join '|') -ne (@($entries.Keys) -join '|')) {
            throw "The zip holds '$($found -join ', ')'. Expected '$(@($entries.Keys) -join ', ')'."
        }

        foreach ($entry in $zip.Entries) {
            $expected = (Get-Item -LiteralPath $entries[$entry.FullName]).Length
            if ($entry.Length -ne $expected) { throw "$($entry.FullName) in the zip has $($entry.Length) bytes. Expected $expected." }
        }
    }
    finally {
        $zip.Dispose()
    }
}

function Measure-SelfTest([string] $Exe, [string] $Report, [string] $Label) {
    $first = @()
    $speed = @()
    for ($runNumber = 1; $runNumber -le 3; $runNumber++) {
        # Each process starts with a fresh extraction folder. The OS file cache is not cleared.
        $environment = @{
            'DOTNET_BUNDLE_EXTRACT_BASE_DIR' = (Join-Path $WorkDir ("extract-$Label-$runNumber-" + [guid]::NewGuid().ToString('N')))
            'DOTNET_DISABLE_GUI_ERRORS' = '1'
        }
        Invoke-SelfTest $Exe $Report $environment
        $text = [IO.File]::ReadAllText($Report)
        $pipeline = [regex]::Match($text, 'redrawn; OCR (\d+) ms, layout (\d+) ms, render (\d+) ms')
        $total = [regex]::Match($text, 'Speed, [^\r\n]+total (\d+) ms')
        if (-not $pipeline.Success -or -not $total.Success) { throw 'The self-test report has no pipeline timings.' }
        $first += [int]$pipeline.Groups[1].Value + [int]$pipeline.Groups[2].Value + [int]$pipeline.Groups[3].Value
        $speed += [int]$total.Groups[1].Value
    }
    Write-Host "$Label first pipeline runs (ms): $($first -join ', '); Speed totals (ms): $($speed -join ', ')"
    return [pscustomobject]@{
        FirstPipelineMs = @($first | Sort-Object)[1]
        SpeedTotalMs = @($speed | Sort-Object)[1]
    }
}

function Invoke-Release {
    Write-Step 'Check the tools'
    $dotnet = Get-Command -Name 'dotnet' -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($null -eq $dotnet) {
        throw 'dotnet was not found. Install the .NET SDK 10 (https://dotnet.microsoft.com/download) and open a new command prompt.'
    }

    Write-Host "dotnet: $($dotnet.Source)"
    if (-not (Test-Path -LiteralPath $Readme)) { throw "README.md is missing: $Readme" }
    Push-Location -LiteralPath $RepoRoot
    try {
        # global.json selects the SDK. This fails when no matching SDK is installed.
        Invoke-Native -FilePath 'dotnet' -Arguments @('--version')
        $version = Get-Version
        Write-Host "Turbo Skimmer version: $version"
        $variants = @(
            [pscustomobject]@{ Name = 'portable'; SelfContained = $true },
            [pscustomobject]@{ Name = 'requires-dotnet10'; SelfContained = $false }
        )
        $oldArtifacts = @(
            (Join-Path $ArtifactsDir "TurboSkimmer-$version-win-x64.zip"),
            (Join-Path $ArtifactsDir "TurboSkimmer-$version-self-test.txt")
        )
        foreach ($variant in $variants) {
            $oldArtifacts += Join-Path $ArtifactsDir "TurboSkimmer-$version-win-x64-$($variant.Name).zip"
            $oldArtifacts += Join-Path $ArtifactsDir "TurboSkimmer-$version-$($variant.Name)-self-test.txt"
        }

        Write-Step "Delete old artifacts of version $version"
        New-Item -ItemType Directory -Path $WorkDir | Out-Null
        Remove-OldArtifacts $oldArtifacts

        Write-Step 'Run the tests (Release)'
        Invoke-Tests

        $measurements = foreach ($variant in $variants) {
            $name = $variant.Name
            $zipPath = Join-Path $ArtifactsDir "TurboSkimmer-$version-win-x64-$name.zip"
            $report = Join-Path $ArtifactsDir "TurboSkimmer-$version-$name-self-test.txt"
            Write-Step "Publish $name (single file, win-x64)"
            $exe = Invoke-Publish (Join-Path $WorkDir $name) $variant.SelfContained
            $runEnvironment = @{
                'DOTNET_BUNDLE_EXTRACT_BASE_DIR' = (Join-Path $WorkDir "extract-$name-check")
                'DOTNET_DISABLE_GUI_ERRORS' = '1'
            }
            Write-Step "Check $name host mode and version"
            Test-HostMode $exe $runEnvironment $variant.SelfContained
            Test-Version $exe $version $runEnvironment
            Write-Step "Check and measure $name (three fresh processes)"
            $timing = Measure-SelfTest $exe $report $name
            Write-Step "Make $name zip"
            New-ReleaseZip $exe $zipPath
            $size = (Get-Item -LiteralPath $zipPath).Length
            Write-Host ('Zip: {0} ({1:N1} MiB, {2} bytes)' -f $zipPath, ($size / 1MB), $size)
            Write-Host "Self-test report: $report"
            [pscustomobject]@{
                Build = $name
                ZipMiB = [Math]::Round($size / 1MB, 2)
                ExeMiB = [Math]::Round((Get-Item -LiteralPath $exe).Length / 1MB, 2)
                FirstPipelineMs = $timing.FirstPipelineMs
                SpeedTotalMs = $timing.SpeedTotalMs
            }
        }
        $measurements | Format-Table -AutoSize | Out-Host
    }
    finally {
        Pop-Location
    }
}

# Dot-sourcing (". scripts\release\package.ps1") only loads the functions, so a test can call them one by one.
if ($MyInvocation.InvocationName -eq '.') { return }

$exitCode = 1
try {
    Invoke-Release
    $exitCode = 0
    Write-Step 'Release package done'
}
catch {
    [Console]::Error.WriteLine('')
    [Console]::Error.WriteLine("ERROR: $($_.Exception.Message)")
    [Console]::Error.WriteLine('==> Release package FAILED')
}
finally {
    if (Test-Path -LiteralPath $WorkDir) {
        $resolvedWork = (Resolve-Path -LiteralPath $WorkDir).Path
        $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
        if (-not $resolvedWork.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -or
            (Split-Path $resolvedWork -Leaf) -notlike 'TurboSkimmer-release-*') {
            throw "Refuse to delete an unexpected temp folder: $resolvedWork"
        }
        Remove-Item -LiteralPath $WorkDir -Recurse -Force -ErrorAction SilentlyContinue
        if (Test-Path -LiteralPath $WorkDir) { Write-Host "Could not delete the temp folder $WorkDir. Delete it by hand." }
    }
}

exit $exitCode
