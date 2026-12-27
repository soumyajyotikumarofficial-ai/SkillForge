param([switch]$ApiOnly, [switch]$ProviderCheck, [string]$Build = 'Release')
$ErrorActionPreference = 'Stop'
$bin = 'C:\Program Files\PostgreSQL\16\bin'
$cluster = Join-Path $env:TEMP ('sf-' + [guid]::NewGuid())
$port = Get-Random -Minimum 49000 -Maximum 59000
$env:PGPASSWORD = [guid]::NewGuid().ToString()
$pw = "$cluster.pw"
try {
    Set-Content $pw $env:PGPASSWORD -Encoding ASCII
    & "$bin\initdb.exe" -N -D $cluster -U postgres -A scram-sha-256 --pwfile=$pw | Out-Null
    if ($LASTEXITCODE) { throw 'initdb failed' }
} finally { Remove-Item -LiteralPath $pw }
& "$bin\pg_ctl.exe" -D $cluster -l "$cluster.log" -o "-F -p $port -h 127.0.0.1" -w start
if ($LASTEXITCODE) { throw 'startup failed' }
try {
    $env:PGHOST = '127.0.0.1'
    $env:PGUSER = 'postgres'
    $env:PGPORT = $port
    $env:SF_BUILD = $Build
    $env:SF_BROWSER = if ($ApiOnly) { '0' } else { '1' }
    $env:SF_SHOWCASE = Join-Path $PSScriptRoot '../frontend/frontend-app/test-results/showcase'
    Set-Location "$PSScriptRoot/../backend"
    if ($ProviderCheck) {
        $env:SF_TEST_PORT = '19422'
        python ../tests/providers.py
    } else {
        python ../tests/hiring.py
    }
    if ($LASTEXITCODE) { throw 'Showcase failed' }
} finally {
    & "$bin\pg_ctl.exe" -D $cluster -w -t 240 stop
    if ($LASTEXITCODE) { throw "Check shutdown of isolated cluster $cluster" }
}
