"""Explicit live check only. Launch via Showcase.ps1 -ProviderCheck."""
import os, secrets, subprocess, socket, time, urllib.request, tempfile
from pathlib import Path
from urllib.error import URLError

settings = {}
for line in Path('../../secrets.env').read_text(encoding='utf-8-sig').splitlines():
    if line.strip() and not line.lstrip().startswith('#'):
        key, value = line.split('=', 1)
        settings[key.strip()] = value.strip().strip('"').strip("'")
port = int(os.environ['SF_TEST_PORT'])
db = 'sf_test_' + secrets.token_hex(8)
assert os.environ['PGHOST'] == '127.0.0.1'
with socket.socket() as sock:
    sock.bind(('127.0.0.1', port))
pg = Path(r'C:\Program Files\PostgreSQL\16\bin')
subprocess.run([pg/'createdb', db], check=True)
env = dict(os.environ, ASPNETCORE_ENVIRONMENT='ProviderCheck', DOTNET_ENVIRONMENT='ProviderCheck',
    PORT=str(port), Jwt__Key=secrets.token_urlsafe(40),
    Gemini__ApiKey=settings['GEMINI_API_KEY'], Google__ClientId=settings['GOOGLE_CLIENT_ID'],
    Apify__ApiToken=settings['APIFY_API_TOKEN'],
    ConnectionStrings__DefaultConnection=f"Host=127.0.0.1;Port={os.environ['PGPORT']};Database={db};Username=postgres;Password={os.environ['PGPASSWORD']};Command Timeout=240")
if os.getenv('SF_EMAIL_TO'):
    for key in ['HOST','PORT','USERNAME','FROM','PASSWORD']:
        env['Smtp__'+key.title()] = settings['SMTP_'+key]
    assert settings['SMTP_HOST']=='smtp.gmail.com' and settings['SMTP_PORT']=='587'
root = f'http://127.0.0.1:{port}'
dll = Path('bin')/env['SF_BUILD']/'net10.0/SkillForge.API.dll'
with tempfile.TemporaryFile() as log:
    proc = subprocess.Popen(['dotnet',dll],env=env,stdout=log,stderr=log)
    try:
        for _ in range(600):
            if proc.poll() is not None: raise RuntimeError('API startup failed')
            try:
                with urllib.request.urlopen(root+'/api/mode',timeout=10): break
            except URLError: time.sleep(1)
        else: raise RuntimeError('API unavailable')
        print('Provider API ready', flush=True)
        subprocess.run(['node','google-check.mjs' if os.getenv('SF_GOOGLE_ONLY')=='1' else 'providers.mjs'],cwd='../frontend/frontend-app',check=True)
    finally:
        proc.terminate()
        proc.wait()
