# Test steps of the Edge release validation. One failed test step must not hide the results of the
# independent steps after it, so failures are collected and Assert-NoFailedTestSteps ends the run.
# A build failure still stops at once: a test project that does not build leaves no report.
$script:failedTestSteps = [Collections.Generic.List[string]]::new()

function Add-FailedTestStep {
    param([Parameter(Mandatory)][string]$Message)
    $script:failedTestSteps.Add($Message)
    Write-Host "::error::$Message"
}

function Invoke-DotNetTest {
    param([Parameter(Mandatory)][string[]]$Arguments)
    $logger = @($Arguments | Where-Object { $_ -match '^trx;LogFileName=' })
    $resultsIndex = [Array]::IndexOf($Arguments, '--results-directory')
    if ($logger.Count -ne 1 -or $resultsIndex -lt 0 -or $resultsIndex + 1 -ge $Arguments.Count) {
        throw 'A release test step must name exactly one TRX report and its results directory.'
    }
    $reportName = $logger[0].Substring('trx;LogFileName='.Length)
    $report = Join-Path $Arguments[$resultsIndex + 1] $reportName
    if (Test-Path -LiteralPath $report) { throw "Test report '$reportName' already exists; each step needs its own report." }
    & dotnet @Arguments
    $exitCode = $LASTEXITCODE
    if ($exitCode -eq 0) { return }
    if (!(Test-Path -LiteralPath $report -PathType Leaf)) {
        throw "dotnet $($Arguments -join ' ') failed with exit code $exitCode before any test ran."
    }
    Add-FailedTestStep "Test step '$reportName' failed with exit code $exitCode."
}

function Invoke-IndependentTestStep {
    param([Parameter(Mandatory)][string]$Name, [Parameter(Mandatory)][scriptblock]$Step)
    try { & $Step }
    catch { Add-FailedTestStep "Test step '$Name' failed: $($_.Exception.Message)" }
}

function Assert-NoFailedTestSteps {
    if ($script:failedTestSteps.Count -gt 0) {
        throw "$($script:failedTestSteps.Count) release test step(s) failed: $($script:failedTestSteps -join ' ')"
    }
}
