# Checks edge_release_test_steps.ps1 with a stand-in for the dotnet command; nothing is built.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'edge_release_test_steps.ps1')

$results = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $results | Out-Null
$script:nextExitCode = 0
$script:writeReport = $true
$script:calls = 0
function dotnet {
    $script:calls++
    if ($script:writeReport) {
        $name = @($args | Where-Object { $_ -match '^trx;LogFileName=' })[0].Substring('trx;LogFileName='.Length)
        Set-Content -LiteralPath (Join-Path $results $name) -Value '<TestRun />'
    }
    $global:LASTEXITCODE = $script:nextExitCode
}
function Get-TestArguments([string]$Name) {
    return @('test', 'x.csproj', '--logger', "trx;LogFileName=$Name.trx", '--results-directory', $results)
}
function Assert-Throws([scriptblock]$Action, [string]$Pattern) {
    try { & $Action } catch {
        if ($_.Exception.Message -notmatch $Pattern) { throw "Unexpected error: $($_.Exception.Message)" }
        return
    }
    throw "Expected an error matching '$Pattern'."
}

try {
    Invoke-DotNetTest (Get-TestArguments 'passes')
    Assert-NoFailedTestSteps

    # A failed test step is recorded and the next step still runs.
    $script:nextExitCode = 1
    Invoke-DotNetTest (Get-TestArguments 'fails')
    $script:nextExitCode = 0
    Invoke-DotNetTest (Get-TestArguments 'after-failure')
    if ($script:calls -ne 3) { throw 'The step after a failed test step did not run.' }
    Assert-Throws { Assert-NoFailedTestSteps } '^1 release test step.*fails\.trx'

    # A script step that throws is recorded as well, and both failures are reported.
    Invoke-IndependentTestStep 'script step' { throw 'conductor test failed' }
    Assert-Throws { Assert-NoFailedTestSteps } '^2 release test step.*fails\.trx.*conductor test failed'

    # No report means the project did not build: stop at once.
    $script:nextExitCode = 1
    $script:writeReport = $false
    Assert-Throws { Invoke-DotNetTest (Get-TestArguments 'no-build') } 'before any test ran'

    # An old report can never stand in for a run, and a step without a report is refused.
    Assert-Throws { Invoke-DotNetTest (Get-TestArguments 'fails') } 'already exists'
    Assert-Throws { Invoke-DotNetTest @('test', 'x.csproj') } 'exactly one TRX report'
}
finally {
    Remove-Item -LiteralPath $results -Recurse -Force
}
$global:LASTEXITCODE = 0
Write-Host 'Edge release test step checks passed.'
