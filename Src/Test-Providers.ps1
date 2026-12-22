<#
.SYNOPSIS
Runs the test suite once with LLBLGen Pro and once with EF Core.

.DESCRIPTION
Sets the Persistence__<Aggregate> environment variables for each run, then runs dotnet test.
The LlbGen run sets every aggregate explicitly, so the result does not depend on AppSettings.json.
The Ef run sets only the aggregates that have an EF Core implementation.
CollectingTests is excluded because it makes live HTTP calls.
Exits with code 1 if either run fails.
#>

$ErrorActionPreference = 'Stop'

$testProject = Join-Path $PSScriptRoot 'TournamentCalendar.Tests\TournamentCalendar.Tests.csproj'

$aggregatesByProvider = [ordered]@{
	LlbGen = 'Calendar', 'Countries', 'InfoService', 'SentNewsletter'
	Ef     = 'Calendar', 'Countries', 'InfoService', 'SentNewsletter'
}

$failedProviders = @()

foreach ($provider in $aggregatesByProvider.Keys) {
	Write-Host "=== Persistence: $provider ===" -ForegroundColor Cyan

	foreach ($aggregate in $aggregatesByProvider[$provider]) {
		Set-Item -Path "Env:Persistence__$aggregate" -Value $provider
	}

	try {
		dotnet test $testProject --filter "FullyQualifiedName!~CollectingTests"
		if ($LASTEXITCODE -ne 0) {
			$failedProviders += $provider
		}
	}
	finally {
		foreach ($aggregate in $aggregatesByProvider[$provider]) {
			Remove-Item -Path "Env:Persistence__$aggregate" -ErrorAction SilentlyContinue
		}
	}
}

if ($failedProviders.Count -gt 0) {
	Write-Host "Failed providers: $($failedProviders -join ', ')" -ForegroundColor Red
	exit 1
}

Write-Host "All providers passed." -ForegroundColor Green
