<#
.SYNOPSIS
	Reverse-engineers the TournamentCalendar LocalDB database into EF Core entities and a DbContext.

.DESCRIPTION
	Creates a temporary host project that references the Data project and Microsoft.EntityFrameworkCore.Design,
	then runs "dotnet ef dbcontext scaffold" against the database. The result is written to OutputDir and is meant
	for comparison with the hand-written code in Src\TournamentCalendar.Data\Ef. The repository is not changed.

.PARAMETER ConnectionString
	Connection string of the database to scaffold.

.PARAMETER OutputDir
	Folder for the generated Context and Entities subfolders. Existing files are overwritten.

.PARAMETER EfVersion
	Version of Microsoft.EntityFrameworkCore.Design. It must match Microsoft.EntityFrameworkCore.SqlServer in the Data project.

.EXAMPLE
	.\Scaffold-LocalDb.ps1
#>
[CmdletBinding()]
param(
	[string]$ConnectionString = 'Server=(localdb)\MSSQLLocalDB;Database=TournamentCalendar;Trusted_Connection=True;TrustServerCertificate=True',
	[string]$OutputDir = (Join-Path $env:TEMP 'TournamentCalendar-EfScaffold'),
	[string]$EfVersion = '10.0.10'
)

$ErrorActionPreference = 'Stop'

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
	throw 'The dotnet SDK was not found.'
}
if (-not (Get-Command dotnet-ef -ErrorAction SilentlyContinue)) {
	throw 'dotnet-ef was not found. Install it with: dotnet tool install --global dotnet-ef --version 10.0.*'
}

# This script lives in Src\Database\SQL Server, so the repository root is three levels up.
$repoRoot    = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
$dataProject = Join-Path $repoRoot 'Src\TournamentCalendar.Data\TournamentCalendar.Data.csproj'
$hostDir     = Join-Path $env:TEMP 'TournamentCalendar-EfScaffoldHost'
$hostProject = Join-Path $hostDir 'EfScaffoldHost.csproj'

if (Test-Path $hostDir) {
	Remove-Item $hostDir -Recurse -Force
}

try {
	dotnet new console --name EfScaffoldHost --output $hostDir --framework net10.0 --force | Out-Null
	if ($LASTEXITCODE -ne 0) { throw "dotnet new console failed with exit code $LASTEXITCODE." }

	dotnet add $hostProject package Microsoft.EntityFrameworkCore.Design --version $EfVersion | Out-Null
	if ($LASTEXITCODE -ne 0) { throw "dotnet add package failed with exit code $LASTEXITCODE." }

	dotnet add $hostProject reference $dataProject | Out-Null
	if ($LASTEXITCODE -ne 0) { throw "dotnet add reference failed with exit code $LASTEXITCODE." }

	dotnet ef dbcontext scaffold $ConnectionString Microsoft.EntityFrameworkCore.SqlServer `
		--project $dataProject --startup-project $hostProject `
		--context AppDbContext --context-dir (Join-Path $OutputDir 'Context') --context-namespace TournamentCalendar.Data.Ef `
		--output-dir (Join-Path $OutputDir 'Entities') --namespace TournamentCalendar.Data.Ef.Entities `
		--no-onconfiguring --no-pluralize --use-database-names --force
	if ($LASTEXITCODE -ne 0) { throw "dotnet ef dbcontext scaffold failed with exit code $LASTEXITCODE." }

	Write-Host "Scaffold written to $OutputDir"
}
finally {
	if (Test-Path $hostDir) {
		Remove-Item $hostDir -Recurse -Force
	}
}
