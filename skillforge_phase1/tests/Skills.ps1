$ErrorActionPreference = 'Stop'
$bin = 'C:\Program Files\PostgreSQL\16\bin'
$cluster = Join-Path $env:TEMP ('sf-' + [guid]::NewGuid())
$port = Get-Random -Minimum 49000 -Maximum 59000
$env:PGPASSWORD = [guid]::NewGuid().ToString()
$pw = "$cluster.pw"
try {
    Set-Content $pw $env:PGPASSWORD -Encoding ASCII
    & "$bin\initdb.exe" -D $cluster -U postgres -A scram-sha-256 --pwfile=$pw | Out-Null
    if ($LASTEXITCODE) { throw 'initdb failed' }
} finally { Remove-Item -LiteralPath $pw }
& "$bin\pg_ctl.exe" -D $cluster -l "$cluster.log" -o "-p $port -h 127.0.0.1" -w start
if ($LASTEXITCODE) { throw 'startup failed' }
try {
    $sql = 'CREATE TEMP TABLE "Candidates" ("CandidateId" int primary key, "SkillsList" text);
CREATE TEMP TABLE "CandidateSkills" ("CandidateId" int, "SkillName" text, "Proficiency" int);
CREATE TEMP TABLE "CandidateResumes" ("CandidateId" int, "ParsedResumeJson" text);
INSERT INTO "Candidates" VALUES (1,''SQL, C#''),(2,NULL);
INSERT INTO "CandidateSkills" VALUES (1,'' SQL '',5),(1,''Go'',4),(2,''Python'',2);'
    foreach ($stamp in '20261024140000','20261024150000') {
        $body = (Get-Content "$PSScriptRoot/../backend/Migrations/$stamp*.cs" -Raw).Split([string[]]@('"""'),[StringSplitOptions]::None)[1]
        $sql += $body + $body
    }
    $sql += 'DO $$ BEGIN
IF (SELECT "SkillsList" FROM "Candidates" WHERE "CandidateId"=1) IS DISTINCT FROM ''C#, Go, SQL''
OR (SELECT "SkillsList" FROM "Candidates" WHERE "CandidateId"=2) IS DISTINCT FROM ''Python''
OR (SELECT count(*) FROM "CandidateSkills") <> 3
OR NOT EXISTS (SELECT FROM "CandidateSkills" WHERE "SkillName"=''Go'' AND "Proficiency"=4)
THEN RAISE EXCEPTION ''skills regression''; END IF; END $$;'
    $sql | & "$bin\psql.exe" -X -h 127.0.0.1 -p $port -U postgres -d postgres -v ON_ERROR_STOP=1
    if ($LASTEXITCODE) { throw 'fixture failed' }
} finally { & "$bin\pg_ctl.exe" -D $cluster -w stop }
