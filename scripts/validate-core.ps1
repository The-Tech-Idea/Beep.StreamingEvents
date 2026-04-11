param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('Build', 'Test', 'Pack', 'All')]
    [string]$Step,

    [string]$Configuration = 'Release',
    [string]$ResultsDirectory = './test-results',
    [string]$PackagesDirectory = './packages'
)

$ErrorActionPreference = 'Stop'

$coreProjects = @(
    'Beep.StreamingEvents/Beep.StreamingEvents.csproj',
    'Beep.StreamingEvents.Testing/Beep.StreamingEvents.Testing.csproj',
    'Beep.StreamingEvents.Query/Beep.StreamingEvents.Query.csproj',
    'Beep.StreamingEvents.Prometheus/Beep.StreamingEvents.Prometheus.csproj',
    'Beep.StreamingEvents.Script/Beep.StreamingEvents.Script.csproj',
    'Beep.StreamingEvents.Tools/Beep.StreamingEvents.Tools.csproj',
    'Beep.StreamingEvents.Mcp/Beep.StreamingEvents.Mcp.csproj',
    'Beep.StreamingEvents.LiteDB/Beep.StreamingEvents.LiteDB.csproj',
    'Beep.StreamingEvents.Sqlite/Beep.StreamingEvents.Sqlite.csproj',
    'Beep.StreamingEvents.SqlServer/Beep.StreamingEvents.SqlServer.csproj',
    'Beep.StreamingEvents.PostgreSql/Beep.StreamingEvents.PostgreSql.csproj',
    'Beep.StreamingEvents.Redis/Beep.StreamingEvents.Redis.csproj'
)

$sharedProperties = @(
    '-p:GeneratePackageOnBuild=false',
    '-p:EnableLocalArtifactCopies=false',
    '-p:ContinuousIntegrationBuild=true'
)

function Invoke-DotNetStep {
    param(
        [Parameter(Mandatory = $true)]
        [string[]]$Arguments
    )

    Write-Host "> dotnet $($Arguments -join ' ')"
    & dotnet @Arguments

    if ($LASTEXITCODE -ne 0) {
        throw "dotnet command failed with exit code $LASTEXITCODE"
    }
}

function Invoke-Build {
    foreach ($project in $coreProjects) {
        $arguments = @(
            'build',
            $project,
            '--no-restore',
            '-c', $Configuration
        ) + $sharedProperties

        Invoke-DotNetStep -Arguments $arguments
    }
}

function Invoke-Test {
    if (-not (Test-Path $ResultsDirectory)) {
        New-Item -ItemType Directory -Path $ResultsDirectory | Out-Null
    }

    $arguments = @(
        'test',
        'Beep.StreamingEvents.Tests/Beep.StreamingEvents.Tests.csproj',
        '--no-restore',
        '-c', $Configuration,
        '--logger', 'trx',
        '--results-directory', $ResultsDirectory
    ) + $sharedProperties

    Invoke-DotNetStep -Arguments $arguments
}

function Invoke-Pack {
    if (-not (Test-Path $PackagesDirectory)) {
        New-Item -ItemType Directory -Path $PackagesDirectory | Out-Null
    }

    foreach ($project in $coreProjects) {
        $arguments = @(
            'pack',
            $project,
            '--no-build',
            '--no-restore',
            '-c', $Configuration,
            '-o', $PackagesDirectory
        ) + $sharedProperties

        Invoke-DotNetStep -Arguments $arguments
    }
}

switch ($Step) {
    'Build' { Invoke-Build }
    'Test' { Invoke-Test }
    'Pack' { Invoke-Pack }
    'All' {
        Invoke-Build
        Invoke-Test
        Invoke-Pack
    }
}