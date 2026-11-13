<#
.SYNOPSIS
    Builds the Turbo Skimmer release zip: release-artifacts\TurboSkimmer-<version>-win-x64.zip.

.DESCRIPTION
    Run it from cmd or PowerShell in the repository root (Windows PowerShell 5.1 or newer):

        powershell -NoProfile -ExecutionPolicy Bypass -File scripts\release\package.ps1

    Steps:
      1. Check that dotnet exists. Read the version from Directory.Build.props.
      2. Delete the old artifacts of this version in release-artifacts\.
      3. Run the tests of both test projects (Release). A failed test or a project with zero tests fails.
      4. Publish TurboSkimmer.exe to a temp folder: self-contained, one file, win-x64.
      5. Check that the publish folder holds only TurboSkimmer.exe.
      6. Check that the exe starts as a self-contained app (it needs no installed .NET runtime).
      7. Run "TurboSkimmer.exe --version" and "TurboSkimmer.exe --self-test --report <file>".
      8. Zip TurboSkimmer.exe and README.md. Print the zip path and size.

    Every native command has its exit code checked. Any failure stops the script with exit code 1.
    The script deletes its temp folder at the end, also after a failure.

.NOTES
    Publish settings (T12 measurement, 2026-11-14, Windows 11, SDK 10.0.203, 6 self-test runs per variant):

      Compression  ReadyToRun  exe size  start (--version)  first pipeline (OCR+layout+render, cold)
      off          off         191 MB     55 ms             408 ms
      on           off          78 MB    135 ms             406 ms
      off          on          248 MB     76 ms             323 ms   <- used
      on           on           95 MB    412 ms             347 ms

    ReadyToRun gives the fastest first overlay, because less code needs the JIT on the first hotkey press.
    Compression makes every start slower: the runtime unpacks each assembly when it loads it. The zip
    compresses the exe anyway. WPF does not support trimming, so the publish does not trim.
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
        $process = Start-Process -FilePath $Exe -ArgumentList $argumentString -PassThru -NoNewWindow `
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

function Invoke-Publish([string] $PublishDir) {
    # --artifacts-path keeps the publish build out of the bin and obj folders of the source tree.
    Invoke-Native -FilePath 'dotnet' -Arguments @(
        'publish', $AppProject, '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true',
        '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:DebugType=none',
        '-p:PublishReadyToRun=true', '-p:EnableCompressionInSingleFile=false',
        '--artifacts-path', (Join-Path $WorkDir 'build'), '-o', $PublishDir, '--nologo', '--disable-build-servers')

    $items = @(Get-ChildItem -LiteralPath $PublishDir -Force)
    $names = @($items | ForEach-Object { $_.Name })
    if ($items.Count -ne 1 -or $names[0] -ne $ExeName -or $items[0].PSIsContainer) {
        throw "The publish folder must hold only $ExeName. It holds: $($names -join ', ')"
    }

    $exe = $items[0].FullName
    Write-Host ('{0}: {1:N1} MB' -f $ExeName, ($items[0].Length / 1MB))
    return $exe
}

function Test-SelfContained([string] $Exe, [hashtable] $Environment) {
    # The .NET host trace says how the exe starts. A framework-dependent exe needs an installed .NET runtime.
    $trace = Join-Path $WorkDir 'host-trace.txt'
    $traceEnvironment = $Environment.Clone()
    $traceEnvironment['COREHOST_TRACE'] = '1'
    $traceEnvironment['COREHOST_TRACEFILE'] = $trace
    $run = Invoke-Exe -Exe $Exe -Arguments @('--version') -Environment $traceEnvironment
    if ($run.ExitCode -ne 0) { throw "$ExeName --version (with a host trace) failed with exit code $($run.ExitCode)." }
    if (-not (Test-Path -LiteralPath $trace)) { throw "The .NET host wrote no trace to $trace." }

    $text = [IO.File]::ReadAllText($trace)
    if ($text -notmatch 'Executing as a self-contained app') {
        throw "$ExeName does not start as a self-contained app. It would need an installed .NET runtime. Host trace: $trace"
    }

    $bundled = ([regex]::Matches($text, 'found in bundle')).Count
    Write-Host "The exe starts as a self-contained app ($bundled assemblies from the bundle)."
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
        $zipPath = Join-Path $ArtifactsDir "TurboSkimmer-$version-win-x64.zip"
        $report = Join-Path $ArtifactsDir "TurboSkimmer-$version-self-test.txt"

        Write-Step "Delete old artifacts of version $version"
        New-Item -ItemType Directory -Path $WorkDir | Out-Null
        Remove-OldArtifacts @($zipPath, $report)

        Write-Step 'Run the tests (Release)'
        Invoke-Tests

        Write-Step 'Publish TurboSkimmer.exe (self-contained, single file, win-x64)'
        $exe = Invoke-Publish (Join-Path $WorkDir 'publish')

        # The single-file exe unpacks the WPF native DLLs on start. Keep them in the temp folder of this script,
        # so the checks leave nothing in %TEMP%\.net.
        $runEnvironment = @{ 'DOTNET_BUNDLE_EXTRACT_BASE_DIR' = (Join-Path $WorkDir 'extract') }

        Write-Step 'Check that the exe is self-contained'
        Test-SelfContained $exe $runEnvironment

        Write-Step 'Run the published exe: --version'
        Test-Version $exe $version $runEnvironment

        Write-Step 'Run the published exe: --self-test'
        Invoke-SelfTest $exe $report $runEnvironment

        Write-Step 'Make the zip'
        New-ReleaseZip $exe $zipPath
        $size = (Get-Item -LiteralPath $zipPath).Length
        Write-Host ('Zip:  {0} ({1:N1} MB, {2} bytes)' -f $zipPath, ($size / 1MB), $size)
        Write-Host "Self-test report: $report"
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
        Remove-Item -LiteralPath $WorkDir -Recurse -Force -ErrorAction SilentlyContinue
        if (Test-Path -LiteralPath $WorkDir) { Write-Host "Could not delete the temp folder $WorkDir. Delete it by hand." }
    }
}

exit $exitCode
