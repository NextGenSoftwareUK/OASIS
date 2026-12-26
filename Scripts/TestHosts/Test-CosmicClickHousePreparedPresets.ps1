#Requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
Set-Location $root
$results = Join-Path $root 'TestResults/ClickHousePublicSourceCurrent'
$project = 'ONODE/TestProjects/NextGenSoftware.OASIS.API.ONODE.WebAPI.TestHarness/NextGenSoftware.OASIS.API.ONODE.WebAPI.TestHarness.csproj'
# The common planner accepts only query inputs. Preserve the publisher's full
# audit review and export its two public input fields without changing either.
$review = Get-Content -LiteralPath (Join-Path $results 'prepared-review.json') -Raw | ConvertFrom-Json
$inputs = @{ profiles=$review.profiles; examples=$review.examples } | ConvertTo-Json -Depth 64 -Compress
$inputPath = Join-Path $results 'prepared-query-inputs.json'
if (Test-Path -LiteralPath $inputPath) {
    if ((Get-Content -LiteralPath $inputPath -Raw) -cne $inputs) { throw 'Retained prepared query inputs differ.' }
}
else {
    $stream = [IO.File]::Open($inputPath, [IO.FileMode]::CreateNew)
    try { $stream.Write([Text.Encoding]::UTF8.GetBytes($inputs)); $stream.Flush($true) }
    finally { $stream.Dispose() }
}
& (Join-Path $PSScriptRoot 'Invoke-WithProviderBuildLease.ps1') -Owner 'cosmic-clickhouse-prepared' -Operation {
    dotnet build $project --no-restore /m:2 /nr:false /p:UseSharedCompilation=false -v:q -clp:ErrorsOnly *> (Join-Path $results 'prepared-build.log')
    if ($LASTEXITCODE) { throw 'Prepared-preset consumer build failed.' }
    dotnet run --project $project --no-build --no-restore -- review-prepared-batch $inputPath 1 *> (Join-Path $results 'prepared-presets.log')
    if ($LASTEXITCODE) { throw 'Prepared presets failed actual shipping compiler/capability planning.' }
}
