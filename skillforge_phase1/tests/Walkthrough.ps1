param([switch]$LiveResumeAnalysis)
$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot/../.."
$ui=(Resolve-Path 'skillforge_phase1/frontend/frontend-app').Path
$backend=(Resolve-Path 'skillforge_phase1/backend').Path
$state=Join-Path $ui 'test-results/walkthrough'
New-Item -ItemType Directory -Path $state -Force | Out-Null
$status=Join-Path $state 'session.txt'
Set-Content $status 'Preparing isolated database'
foreach ($number in 10000,5174) {
    $socket=[System.Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,$number)
    try { $socket.Start() } finally { $socket.Stop() }
}
$bin='C:\Program Files\PostgreSQL\16\bin'
$cluster=Join-Path $env:TEMP ('sf-preview-'+[guid]::NewGuid())
$port=Get-Random -Minimum 49000 -Maximum 59000
$env:PGPASSWORD=[guid]::NewGuid().ToString()
$pw="$cluster.pw"
try {
Set-Content $pw $env:PGPASSWORD -Encoding ASCII
& "$bin\initdb.exe" -N -D $cluster -U postgres -A scram-sha-256 --pwfile=$pw | Out-Null
if($LASTEXITCODE){throw 'initdb failed'}
} finally {Remove-Item -LiteralPath $pw}
& "$bin\pg_ctl.exe" -D $cluster -l "$cluster.log" -o "-F -p $port -h 127.0.0.1" -w -t 240 start
if($LASTEXITCODE){throw 'startup failed'}
try {
& "$bin\createdb.exe" -h 127.0.0.1 -p $port -U postgres skillforge_demo
if($LASTEXITCODE){throw 'database creation failed'}
$env:ConnectionStrings__DefaultConnection="Host=127.0.0.1;Port=$port;Database=skillforge_demo;Username=postgres;Password=$env:PGPASSWORD;Timeout=180;Command Timeout=240"
$env:ASPNETCORE_ENVIRONMENT='Development'
$env:DOTNET_ENVIRONMENT='Development'
$env:Demo__Enabled='true'
if (!$env:SF_SESSION_PASSWORD) { throw 'Set SF_SESSION_PASSWORD for this disposable demo.' }
$env:Demo__Password=$env:SF_SESSION_PASSWORD
$env:Demo__LiveResumeAnalysis=$LiveResumeAnalysis.IsPresent.ToString()
if ($LiveResumeAnalysis) {
$env:Gemini__ResumeModel='gemini-3.5-flash-lite'
$file=if(Test-Path .env){'.env'}else{'secrets.env'}
foreach($line in Get-Content -LiteralPath $file){if($line -match '^\s*GEMINI_API_KEY\s*=\s*(.+)$'){$env:Gemini__ApiKey=$Matches[1].Trim().Trim('"').Trim("'")}}
if(!$env:Gemini__ApiKey){throw 'Missing Gemini configuration'}
}
$env:Logging__LogLevel__Default='Warning'
$env:Jwt__Key=[guid]::NewGuid().ToString()
$env:PORT='10000'
Set-Content $status 'Starting API'
$api=Start-Process -WindowStyle Hidden -PassThru -WorkingDirectory $backend -FilePath dotnet.exe -ArgumentList 'bin/Release/net10.0/SkillForge.API.dll'
foreach($key in 'Jwt__Key','Gemini__ApiKey','PGPASSWORD','SF_SESSION_PASSWORD','Demo__Password','ConnectionStrings__DefaultConnection'){
    [Environment]::SetEnvironmentVariable($key,$null,'Process')
}
$vite=Start-Process -WindowStyle Hidden -PassThru -WorkingDirectory $ui -FilePath node.exe -ArgumentList '--dns-result-order=ipv4first node_modules/vite/bin/vite.js --host 127.0.0.1 --port 5174 --strictPort'
for ($attempt=0;$attempt -lt 180;$attempt++) {
    if ($api.HasExited -or $vite.HasExited) {throw 'A local server failed.'}
    try {
        $mode=Invoke-RestMethod 'http://127.0.0.1:5174/api/mode' -TimeoutSec 4
        if ($mode.demo -and $mode.liveResumeAnalysis -eq $LiveResumeAnalysis.IsPresent) {break}
    } catch { }
    Start-Sleep -Seconds 2
}
if (!$mode.demo) {throw 'Demo did not start.'}
Set-Location $ui
Set-Content $status 'Opening Chrome'
node walkthrough.mjs | ForEach-Object { Set-Content $status $_; Write-Host $_ }
if($LASTEXITCODE){ Set-Content $status 'Recorder closed unexpectedly'; throw 'Walkthrough failed.' }
} finally {
    foreach($server in @($api,$vite)){
        if ($server -and !$server.HasExited) { $server.Kill() }
    }
    & "$bin\pg_ctl.exe" -D $cluster -w -t 240 stop
}
