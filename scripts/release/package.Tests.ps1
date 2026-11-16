<# Run with Windows PowerShell 5.1. No packages, windows, captures or registry writes. #>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\package.ps1"
$WorkDir = Join-Path ([IO.Path]::GetTempPath()) ('TurboSkimmer-package-tests-' + [guid]::NewGuid().ToString('N'))
$ArtifactsDir = Join-Path $WorkDir 'artifacts'
New-Item -ItemType Directory -Path $WorkDir | Out-Null
$script:Checks = 0

function Assert-True([bool] $Condition, [string] $Message) {
    if (-not $Condition) { throw $Message }
    $script:Checks++
}

function Assert-Fails([scriptblock] $Action, [string] $Expected) {
    $message = ''
    try { & $Action } catch { $message = $_.Exception.Message }
    Assert-True ($message -like "*$Expected*") "Expected failure '$Expected', got '$message'."
}

# Exercise validators with controlled process output, including misleading host traces.
# The release command also checks these conditions against each real published exe.
$script:Trace = ''
$script:ExitCode = 0
$script:StdOut = '0.2.2'
$script:ReportText = "Result: PASS`n"
$script:WriteReport = $true
function Invoke-Exe {
    param([string] $Exe, [string[]] $Arguments, [hashtable] $Environment = @{})
    if ($Environment.ContainsKey('DOTNET_HOST_TRACEFILE')) {
        [IO.File]::WriteAllText($Environment['DOTNET_HOST_TRACEFILE'], $script:Trace)
    }
    if ($Arguments[0] -eq '--self-test' -and $script:WriteReport) {
        [IO.File]::WriteAllText($Arguments[2], $script:ReportText)
    }
    return [pscustomobject]@{ ExitCode = $script:ExitCode; StdOut = $script:StdOut; StdErr = ''; Seconds = 0 }
}

try {
    Assert-Fails { Invoke-Native -FilePath $env:ComSpec -Arguments @('/c', 'exit', '7') } 'exit code 7'

    $script:Trace = 'Executing as a self-contained app'
    Test-HostMode 'fixture.exe' @{} $true
    Assert-Fails { Test-HostMode 'fixture.exe' @{} $false } 'does not start as a framework-dependent app'
    $script:Trace = "Executing as a framework-dependent app`nChose FX version [C:\dotnet\shared\Microsoft.WindowsDesktop.App\10.0.7]"
    Test-HostMode 'fixture.exe' @{} $false
    Assert-Fails { Test-HostMode 'fixture.exe' @{} $true } 'does not start as a self-contained app'
    $script:Trace = $script:Trace.Replace('10.0.7', '11.0.0')
    Assert-Fails { Test-HostMode 'fixture.exe' @{} $false } 'did not resolve Microsoft.WindowsDesktop.App 10.x'
    $script:Trace = "Executing as a framework-dependent app`nConsidering Microsoft.WindowsDesktop.App 10.0.7"
    Assert-Fails { Test-HostMode 'fixture.exe' @{} $false } 'did not resolve Microsoft.WindowsDesktop.App 10.x'

    Test-Version 'fixture.exe' '0.2.2' @{}
    Assert-Fails { Test-Version 'fixture.exe' '0.2.3' @{} } "Expected '0.2.3'"
    $script:ExitCode = 1
    Assert-Fails { Test-Version 'fixture.exe' '0.2.2' @{} } 'failed with exit code 1'
    $script:ExitCode = 0

    $report = Join-Path $WorkDir 'self-test.txt'
    Invoke-SelfTest 'fixture.exe' $report @{}
    $script:WriteReport = $false
    Assert-Fails { Invoke-SelfTest 'fixture.exe' $report @{} } 'wrote no report'
    $script:WriteReport = $true
    $script:ReportText = "Result: PASS`nResult: FAIL`n"
    Assert-Fails { Invoke-SelfTest 'fixture.exe' $report @{} } "does not end with 'Result: PASS'"
    $script:ExitCode = 1
    $script:ReportText = "Result: PASS`n"
    Assert-Fails { Invoke-SelfTest 'fixture.exe' $report @{} } 'failed with exit code 1'
    $script:ExitCode = 0
    Assert-Fails { Measure-SelfTest 'fixture.exe' $report 'missing-times' } 'has no pipeline timings'

    $exe = Join-Path $WorkDir 'TurboSkimmer.exe'
    $Readme = Join-Path $WorkDir 'README.md'
    [IO.File]::WriteAllBytes($exe, [byte[]](1, 2, 3, 4))
    [IO.File]::WriteAllText($Readme, 'Release fixture')
    $zipPath = Join-Path $WorkDir 'release.zip'
    New-ReleaseZip $exe $zipPath
    $zip = [IO.Compression.ZipFile]::OpenRead($zipPath)
    try {
        Assert-True ($zip.Entries.Count -eq 2) 'The zip must contain exactly two files.'
        Assert-True ($zip.GetEntry('TurboSkimmer.exe').Length -eq 4) 'The exe must keep its bytes.'
        Assert-True ($null -ne $zip.GetEntry('README.md')) 'The zip must contain README.md.'
    }
    finally { $zip.Dispose() }

    New-Item -ItemType Directory -Path $ArtifactsDir | Out-Null
    $old = Join-Path $ArtifactsDir 'TurboSkimmer-0.2.2-win-x64.zip'
    $other = Join-Path $ArtifactsDir 'TurboSkimmer-0.2.2-beta-win-x64.zip'
    [IO.File]::WriteAllText($old, 'old')
    [IO.File]::WriteAllText($other, 'keep')
    Remove-OldArtifacts @($old)
    Assert-True (-not (Test-Path -LiteralPath $old)) 'The exact old artifact must be removed.'
    Assert-True (Test-Path -LiteralPath $other) 'Other versions must stay.'
    Write-Host "PASS: $script:Checks release-script assertions."
}
finally {
    $resolved = (Resolve-Path -LiteralPath $WorkDir).Path
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if (-not $resolved.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -or
        (Split-Path $resolved -Leaf) -notlike 'TurboSkimmer-package-tests-*') {
        throw "Refuse to delete an unexpected test folder: $resolved"
    }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
