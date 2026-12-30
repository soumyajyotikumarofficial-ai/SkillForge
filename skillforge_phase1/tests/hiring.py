"""Run from backend after dotnet build. Requires a disposable local PostgreSQL server."""
import concurrent.futures, json, os, secrets, socket, subprocess, tempfile, time, urllib.request, urllib.error
from pathlib import Path

assert os.environ['PGHOST']=='127.0.0.1'
db = 'sf_test_' + secrets.token_hex(6)
pg = Path(os.getenv('PGBIN',r'C:\Program Files\PostgreSQL\16\bin'))
subprocess.run([pg/'createdb', '-T', os.environ.get('SF_TEST_TEMPLATE','template1'), db], check=True)
port = int(os.getenv('SF_TEST_PORT','19419' if os.getenv('SF_BROWSER')=='1' else '19418'))
def request(path, token=None, payload=None, expected=200, method=None, filename=None):
    headers={}
    if token: headers['Authorization']='Bearer '+token
    if filename:
        headers['Content-Type']='multipart/form-data; boundary=testboundary'
        if filename.endswith('.png'):
            payload=(b'--testboundary\r\nContent-Disposition: form-data; name="file"; filename="logo.png"\r\nContent-Type: image/png\r\n\r\n'+payload+b'\r\n--testboundary--\r\n')
        else: payload=(f'--testboundary\r\nContent-Disposition: form-data; name="file"; filename="{filename}"\r\nContent-Type: text/plain\r\n\r\n'+payload+'\r\n--testboundary--\r\n').encode()
    elif payload is not None:
        headers['Content-Type']='application/json'
        payload=json.dumps(payload).encode()
    req=urllib.request.Request(f'http://127.0.0.1:{port}/api/'+path,payload,headers,method=method)
    try: response=urllib.request.urlopen(req,timeout=120)
    except urllib.error.HTTPError as error: response=error
    data=response.read()
    if response.status==429 and expected!= (400,429) and not filename:
        time.sleep(61)
        return request(path,token,json.loads(payload) if payload else None,expected,method)
    assert response.status in (expected if isinstance(expected,tuple) else (expected,)), (path,response.status,data[:180])
    if isinstance(expected,tuple): return response.status
    return (json.loads(data) if 'json' in response.headers.get_content_type() else data) if data else None

def run(outbox):
    guestPassword=secrets.token_urlsafe(20)
    def register(name,recruiter=False):
        auth='recruiter/auth/' if recruiter else 'Auth/'
        fields=dict(name=name,fullName=name,email=name+'@example.test',password=secrets.token_urlsafe(20),
                    companyName='North',designation='Lead',role='Recruiter' if recruiter else 'Candidate')
        if name=='Guest': fields['password']=guestPassword
        result=request(auth+'register',None,fields)
        if name in ('Builder','Owner'):
            opposite='Auth/' if recruiter else 'recruiter/auth/'
            login=request(opposite+'login',None,fields)
            assert login['onboarding']==('Candidate' if recruiter else 'Recruiter')
            request(opposite+'login',None,dict(fields,password='wrong'),401)
            request(auth+'register',None,dict(fields,email=fields['email'].upper()),409)
        return request(auth+'login',None,fields)['token'],result.get('userId',result.get('credentialId'))
    def verify(user,kind='personal'):
        token,uid=user
        request('account/send/'+kind,token,{},202)
        code=(outbox/f'{uid}-{kind}').read_text()
        request('account/confirm/'+kind,token,dict(token=code))
        request('account/confirm/'+kind,token,dict(token=code),400)
    for endpoint in ('Auth/register','recruiter/auth/register'):
        for invalid in ('short1234', chr(233)*37):
            request(endpoint,None,dict(name='Invalid',fullName='Invalid',email='invalid@example.test',
                companyName='North',designation='Lead',password=invalid),400)
    reviewer=register('Reviewer')
    assert reviewer[1]==2
    verify(reviewer)
    candidate=register('Builder')
    c=candidate[0]
    verify(candidate)
    employer=register('Owner',True)
    r=employer[0]
    verify(employer)
    request('account/recruiter',r,dict(fullName='Owner',company='North',designation='Manager'),method='PUT')
    assert not request('account',r)['corporateEmail']
    request('account/reviews',r,expected=403)
    vacancy=dict(roleTitle='Backend Engineer',jobDescription='Build APIs',requiredSkills='C#,SQL',preferredSkills='Azure',
                 technologyStack='.NET',hiringType='Experienced',minYears=1,maxYears=6,vacancies=2,locations='Mumbai',
                 workModes='Hybrid',noticeDays=45,immediate=False,employmentType='Full time',salaryRange='10-15 LPA',deadline='2099-01-01T00:00:00Z')
    job=request('hiring/draft',r,vacancy)
    route=f"hiring/jobs/{job['id']}/"
    request(route+'Published',r,{},403)
    assert not request('hiring/jobs')
    review=request('account/reviews',reviewer[0])[0]
    request('account/reviews/'+str(review['id']),reviewer[0],dict(verification=review['verification'],approve=True))
    import base64
    logo=base64.b64decode('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRZkAAAAASUVORK5CYII=')
    request('account/logo',c,logo,403,'PUT','logo.png')
    request('account/logo',r,b'<script>',400,'PUT','logo.png')
    request('account/logo',r,logo,200,'PUT','logo.png')
    request(route+'Published',r,{})
    assert request('hiring/jobs')[0]['vacancies']==2
    print('Verified email, review, draft and public job',flush=True)
    apply=f"hiring/apply/{job['id']}?resumeId="
    request(apply+'0',c,{},400)
    resumes='Candidate/resumes'
    request(resumes,expected=401)
    request(resumes,r,expected=403)
    request(resumes,c,'invalid',400,filename='bad.pdf')
    text='Backend developer with 4 years experience. Skills: C#, .NET, SQL. Built APIs for a project.'
    with concurrent.futures.ThreadPoolExecutor(3) as pool:
        statuses=list(pool.map(lambda i: request(resumes,c,text,(200,400,409),filename=f'cv{i}.txt'),range(3)))
    assert statuses.count(200)==2,statuses
    versions=request(resumes,c)
    assert len(versions)==2 and sum(v['isActive'] for v in versions)==1
    v=versions[1]
    vid=str(v['resumeId'])
    request(resumes+'/'+vid,reviewer[0],expected=404)
    request(resumes+'/'+vid+'/activate',c,{})
    assessment=request(resumes+'/'+vid+'/assessment',c)
    assert assessment['score'] and assessment['source']=='Local estimate'
    request(apply+vid,reviewer[0],{},400)
    app=request(apply+vid,c,{})
    request(apply+vid,c,{},409)
    request(resumes+'?replaceId='+vid,c,text+' New version',filename=v['fileName'])
    request(resumes+'/'+vid,c,expected=404)
    assert request(route+'applications',r)[0]['resumeVersionId']==int(vid)
    path='hiring/applications/'+str(app['id'])
    assert request(path+'/resume',r)==text.encode()
    print('Verified ownership, upload race, replacement and immutable submission',flush=True)
    request(path+'/status?status=Selected',r,{},409)
    for status in ['Under%20Review','Shortlisted','Interview%20Scheduled','Selected']:
        request(path+'/status?status='+status,r,{})
    tracked=request('hiring/applications',c)[0]
    assert tracked['status']=='Selected' and len(tracked['history'])==5
    other=register('Independent',True)
    verify(other)
    outsider=other[0]
    request('account/recruiter',outsider,dict(fullName='Independent',company='South',designation='Manager',website='https://south.test',corporateEmail='owner@south.test'),method='PUT')
    verify(other,'corporate')
    second=request('account/reviews',reviewer[0])[0]
    request('account/reviews/'+str(second['id']),reviewer[0],dict(verification=second['verification'],approve=True))
    request(route+'applications',outsider,expected=404)
    request(route+'Closed',outsider,{},404)
    request(path+'/resume',outsider,expected=404)
    request(path+'/status?status=Rejected',outsider,{},404)
    for _ in range(60):
        incoming=request('account/notifications',r)
        decisions=request('account/notifications',c)
        if len(incoming)==1 and len(decisions)==2 and all(x['state']=='Simulated' for x in incoming+decisions): break
        time.sleep(1)
    else: raise AssertionError((incoming,decisions))
    assert {x['title'] for x in decisions}=={'Shortlisted','Selected'}
    guestUser=register('Guest')
    verify(guestUser)
    guest=guestUser[0]
    request('account/recruiter',guest,dict(fullName='Guest',company='Orchid',designation='Director'),method='PUT')
    switched=request('account/switch/Recruiter',guest,{})
    assert switched['role']=='Recruiter'
    request('hiring/applications',switched['token'],expected=403)
    assert request('account',switched['token'])['candidateId']==request('account',guest)['candidateId']
    request('Job',r,{},403)
    request('account/google',None,dict(credential='invalid',role='Candidate',link=False),503)
    assert not request('JobSearch/search?keyword=Developer&source=LinkedIn',guest)['scrapedJobs']
    print('Verified dual login, optional email, legacy guard and simulated delivery after retry',flush=True)
    submission=request(resumes,guest,text,filename='guest.txt')
    suggestions=request('hiring/recommendations?locations=Mumbai&mode=Hybrid&notice=14',guest)
    assert suggestions[0]['score'] >= 80,suggestions
    if os.getenv('SF_BROWSER')=='1':
        alternate=''
        if os.getenv('SF_FILM'):
            altUser=register('Taylor')
            verify(altUser)
            alternate=altUser[0]
            alt=request(resumes,alternate,text,filename='backend.txt')
            request(apply+str(alt['resumeId']),alternate,{})
        subprocess.run(['node','node_modules/@playwright/test/cli.js','test','hiring.spec.js','--reporter=line','--workers=1','--output='+str(outbox/'browser')],
            cwd='../frontend/frontend-app',env=dict(os.environ,SF_GUEST_PASSWORD=guestPassword,SF_CANDIDATE=guest,SF_OWNER=r,SF_ALTERNATE=alternate),check=True)
        if alternate:
            assert request('hiring/applications',guest)[0]['status']=='Selected'
            guest=alternate
        submitted=request('hiring/applications',guest)[0]
    else:
        submitted=request(apply+str(submission['resumeId']),guest,{})
    submittedPath='hiring/applications/'+str(submitted['id'])
    request(submittedPath+'/withdraw',c,{},404)
    if submitted.get('status')!='Withdrawn':
        request(submittedPath+'/withdraw',guest,{})
    request(submittedPath+'/resume',r,expected=404)
    request(submittedPath+'/status?status=Rejected',r,{},409)
    print('Verified second recruiter isolation, recommendations and withdrawal',flush=True)
    request(route+'Paused',r,{})
    request(apply+vid,c,{},404)
    assert not request('hiring/jobs')
    request(route+'Published',r,{})
    candidateRole=request('account/switch/Candidate',r,{})['token']
    request(apply+vid,candidateRole,{},404)
    request(route+'Closed',r,{})
    assert request('account/switch/Recruiter',candidateRole,{})['role']=='Recruiter'
    fresher=dict(vacancy,hiringType='Fresher',minYears=0,maxYears=1)
    request('hiring/draft',r,dict(fresher,minYears=3),400)
    draft=request('hiring/draft',r,fresher)
    request('hiring/draft?id='+str(draft['id']),outsider,fresher,404)
    request('hiring/draft?id='+str(draft['id']),r,dict(fresher,vacancies=5))
    jobRoute='hiring/jobs/'+str(draft['id'])+'/'
    request(jobRoute+'Published',r,{})
    assert request('hiring/jobs')[0]['vacancies']==5
    subprocess.run([pg/'psql','-X','-v','ON_ERROR_STOP=1','-d',db],
        input='UPDATE "CompanyJobRequests" SET "Deadline"=now() WHERE "State"=\'Published\';',text=True,check=True)
    assert not request('hiring/jobs')
    assert request('hiring/mine',r)[0]['state']=='Expired'
    request('hiring/apply/'+str(draft['id'])+'?resumeId='+vid,c,{},404)
    print('Verified fresher draft editing, ownership and deadline expiry',flush=True)
    request('account/send/reset',None,dict(email='Builder@example.test'),202)
    password=secrets.token_urlsafe(16)
    request('account/confirm/reset',None,dict(token=(outbox/f'{candidate[1]}-reset').read_text(),password=password))
    request('account',c,expected=401)
    request('Auth/login',None,dict(email='Builder@example.test',password=password))
    print('Verified history, role switching, closed vacancy, reset and session revocation',flush=True)
    projects='recruiter/projects'
    from datetime import datetime, timezone, timedelta
    deadline=(datetime.now(timezone.utc)+timedelta(days=185)).isoformat()
    brief=dict(projectName='Orchid',companyName='North',companyType='Fintech',techStack='C#, SQL, React, Kubernetes',
        projectDescription='Build a customer dashboard and API for merchant settlement reporting across regions.',
        compliance='Audit trails',budget='Estimate options',deliverables='Web portal and API',projectDeadline=deadline)
    request(projects,guest,brief,403)
    project=request(projects,r,brief)
    route=projects+'/'+str(project['id'])
    request(route,outsider,expected=404)
    request(route+'/candidates',r,expected=400)
    plan=json.loads(project['teamBreakdown'])
    assert plan['source']=='Local estimate' and plan['stack_alternatives'] and plan['milestones']
    assert plan['total_headcount']==sum(role['headcount'] for role in plan['team'])
    assert plan['project_summary']['estimated_effort_person_months']>0
    alternate=request(projects,r,dict(brief,projectName='Atlas',techStack='Swift, Flutter',deliverables='Device app',
        projectDescription='Create a mobile inventory tool to record offline deliveries and synchronize receipts.'))
    assert json.loads(alternate['teamBreakdown'])['team'][0]['role']=='Mobile Engineer'
    def revision(number):
        return dict(revision=number,adjustedTeamBreakdown=json.dumps(plan))
    plan['team'][0]['headcount']+=1
    request(route+'/approve-team',r,revision(1),400)
    plan['total_headcount']+=1
    request(route+'/versions',outsider,revision(1),404)
    assert request(route+'/versions',r,revision(1))['revision']==2
    request(route+'/approve-team',r,revision(1),409)
    request(route+'/approve-team',r,revision(2))
    request(route+'/approve-team',r,revision(2),409)
    detail=request(route,r)
    assert len(detail['versions'])==2 and detail['versions'][0]['approvedAt']
    assert len(detail['jobs'])==len(plan['team']) and all(j['state']=='Draft' for j in detail['jobs'])
    assert not request('hiring/jobs')
    draft=detail['jobs'][0]
    assert draft['vacancies']==plan['team'][0]['headcount']
    publication='hiring/jobs/'+str(draft['id'])+'/Published'
    request(publication,r,{},400)
    request('hiring/draft?id='+str(draft['id']),r,vacancy)
    request(publication,r,{})
    assert request('hiring/jobs')[0]['projectId']==project['id']
    assert not any(g['candidates'] for g in request(route+'/candidates',r))
    guest=request('Auth/login',None,dict(email='Builder@example.test',password=password))['token']
    request('account/discovery?enabled=true',guest,{},method='PUT')
    groups=request(route+'/candidates',r)
    matches=groups[0]['candidates']
    assert len(matches)==1 and matches[0]['resumeVersionId']>0,groups
    target=str(matches[0]['candidateId'])
    select=route+'/candidates/'+target+'/select'
    request(select,r,dict(teamRole=groups[0]['teamRole']))
    request(select,r,dict(teamRole=groups[0]['teamRole']),409)
    company='recruiter/jobs/'+str(draft['id'])+'/candidates'
    request(company,r)
    request(company+'/'+target+'/select',r,{})
    request(company+'/'+target+'/select',r,{},409)
    current=request(resumes,guest)[0]
    submission=request('hiring/apply/'+str(draft['id'])+'?resumeId='+str(current['resumeId']),guest,{})
    for state in ['Under%20Review','Shortlisted','Interview%20Scheduled','Selected']:
        request('hiring/applications/'+str(submission['id'])+'/status?status='+state,r,{})
    assert request(route,r)['jobs'][0]['selected']==1
    fixtures=request('JobSearch/search?keyword=fixture',guest)['scrapedJobs']
    assert {x['externalId'] for x in fixtures}=={'123','abc'}
    assert next(x for x in fixtures if x['externalId']=='123')['applyUrl']=='https://www.linkedin.com/jobs/view/123'
    for _ in range(41):
        if request('account/send/invalid',None,{},(400,429)) == 429:
            break
    else: raise AssertionError('Identity requests were not throttled')
    print('Verified dynamic plans, revision ownership, approval, private drafts, matching and project hiring progress',flush=True)

with tempfile.TemporaryDirectory() as tmp:
    env=dict(os.environ,ASPNETCORE_ENVIRONMENT='Testing',DOTNET_ENVIRONMENT='Testing',TestOutbox=tmp,
        Fixtures__LinkedIn=json.dumps([dict(jobId='123',jobTitle='Engineer',companyName='West',link='https://www.linkedin.com/jobs/view/123?tracking=remove'),dict(link='https://linkedin.com.invalid/jobs/view/123')]),
        Fixtures__Indeed=json.dumps([dict(jobKey='abc',positionName='Analyst',company='North',externalApplyLink='https://north.test/jobs/1')]),
        Reviewers__0='2',PORT=str(port),Jwt__Key=secrets.token_urlsafe(42),
        Smtp__Host='127.0.0.1',Smtp__Port='1',Smtp__From='fake@example.test',Smtp__Password='test',
        Gemini__ApiKey='',Apify__ApiToken='',Google__ClientId='',
        ConnectionStrings__DefaultConnection=f"Timeout=180;Command Timeout=240;Host=127.0.0.1;Port={os.environ['PGPORT']};Database={db};Username={os.environ['PGUSER']};Password={os.environ['PGPASSWORD']}")
    for alias in ("GEMINI_API_KEY","GOOGLE_API_KEY","APIFY_API_TOKEN","GOOGLE_CLIENT_ID","JWT_KEY"):
        env.pop(alias,None)
    with socket.socket() as check: check.bind(('127.0.0.1',port))
    with tempfile.TemporaryFile() as log:
        process=subprocess.Popen(['dotnet','bin/'+os.environ.get('SF_BUILD','Debug')+'/net10.0/SkillForge.API.dll'],env=env,stdout=log,stderr=log)
        try:
            for _ in range(600):
                if process.poll() is not None: raise RuntimeError('Startup failed')
                try: request('hiring/jobs'); break
                except urllib.error.URLError: time.sleep(1)
            run(Path(tmp))
        except Exception:
            log.seek(0)
            for line in log.read().decode(errors='replace').splitlines():
                if ('Exception:' in line or 'ERROR:' in line) and 'password' not in line.lower(): print(line[:180])
            raise
        finally:
            process.terminate()
            process.wait()
