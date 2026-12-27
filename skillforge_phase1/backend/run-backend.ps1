$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$envFile = Join-Path $repoRoot '.env'
if (-not (Test-Path -LiteralPath $envFile -PathType Leaf)) {
    $envFile = Join-Path $repoRoot 'secrets.env'
}
$loadedVariables = @{}
$originalValues = @{}
$connectionStringName = 'ConnectionStrings__DefaultConnection'
$originalConnectionString = [Environment]::GetEnvironmentVariable($connectionStringName, 'Process')
$exitCode = 0
try {
    if (-not (Test-Path -LiteralPath $envFile)) {
        throw 'Root .env is missing. Copy .env.example to .env and configure it once before starting the backend.'
    }

    $lineNumber = 0
    foreach ($line in Get-Content -LiteralPath $envFile) {
        $lineNumber++
        if ([string]::IsNullOrWhiteSpace($line) -or $line -match '^\s*#') {
            continue
        }
        if ($line -notmatch '^\s*([A-Za-z_][A-Za-z0-9_]*)\s*=\s*(.*?)\s*$') {
            throw "Invalid .env syntax on line $lineNumber."
        }

        $name = $Matches[1]
        $value = $Matches[2]
        if ($value.Length -ge 2 -and $value.StartsWith('"') -and $value.EndsWith('"')) {
            $value = $value.Substring(1, $value.Length - 2).Replace('\"', '"').Replace('\\', '\')
        } elseif ($value.Length -ge 2 -and $value.StartsWith("'") -and $value.EndsWith("'")) {
            $value = $value.Substring(1, $value.Length - 2)
        }
        $environmentValue = [Environment]::GetEnvironmentVariable($name, 'Process')
        if ([string]::IsNullOrWhiteSpace($value) -and -not [string]::IsNullOrWhiteSpace($environmentValue)) {
            $value = $environmentValue
        }
        $loadedVariables[$name] = $value
    }

    if ([string]::IsNullOrWhiteSpace($loadedVariables['POSTGRES_PASSWORD'])) {
        throw 'POSTGRES_PASSWORD is required in the root .env file.'
    }
    if ([string]::IsNullOrWhiteSpace($loadedVariables['JWT_KEY']) -or $loadedVariables['JWT_KEY'].Length -lt 32) {
        throw 'JWT_KEY in the root .env file must contain at least 32 characters.'
    }

    foreach ($name in $loadedVariables.Keys) {
        $originalValues[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
        [Environment]::SetEnvironmentVariable($name, $loadedVariables[$name], 'Process')
    }

    $databaseName = if ($loadedVariables['Demo__Enabled'] -eq 'true') { 'skillforge_demo' } else { 'skillforge' }
    $password = $loadedVariables['POSTGRES_PASSWORD'].Replace('"', '""')
    [Environment]::SetEnvironmentVariable(
        $connectionStringName,
        "Host=localhost;Port=5432;Database=$databaseName;Username=postgres;Password=`"$password`"",
        'Process'
    )
    & dotnet run --project (Join-Path $PSScriptRoot 'SkillForge.API.csproj')
    if ($null -ne $LASTEXITCODE) {
        $exitCode = $LASTEXITCODE
    }
}
finally {
    foreach ($name in $originalValues.Keys) {
        [Environment]::SetEnvironmentVariable($name, $originalValues[$name], 'Process')
    }
    [Environment]::SetEnvironmentVariable($connectionStringName, $originalConnectionString, 'Process')
    Remove-Variable password -ErrorAction SilentlyContinue
}
exit $exitCode
