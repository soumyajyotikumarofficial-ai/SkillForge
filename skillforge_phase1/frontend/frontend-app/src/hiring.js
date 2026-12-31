import './hiring.css'

const base = (import.meta.env.VITE_API_BASE_URL ?? (location.hostname === 'skillforge-frontend-vwom.onrender.com' ? 'https://skillforge-x8st.onrender.com' : location.origin)).replace(/\/$/, '') + '/api/'
let demoMode=false
const page = location.pathname.split('/').pop()
const recruiter = page === 'recruiter-dashboard.html'
const candidate = page === 'candidate-dashboard.html'
const setup = candidate && location.hash==='#recruiter-setup'
const login = page === 'login.html'
const dialog = document.createElement('dialog')
dialog.id = 'sf-hiring'
dialog.setAttribute('aria-label','SkillForge hiring and account')
document.body.append(dialog)

function el(parent, tag, text='', cls='') {
  const node = document.createElement(tag)
  node.textContent = text
  node.className = cls
  parent.append(node)
  return node
}
const row = parent => el(parent,'div','','sf-row')
const head = el(dialog,'div','','sf-head')
const tabs = row(head)
const message = el(head,'div','','sf-msg')
message.setAttribute('role','status')
const body = el(dialog,'div','','sf-body')
const note = (parent,text) => el(parent,'p',text)
function card(title) {
  const article = el(body,'article')
  el(article,'h3',title)
  return article
}
async function perform(action,control) {
  message.textContent = 'Working…'
  if(control) control.disabled = true
  try {
    const feedback = await action()
    message.textContent = typeof feedback === 'string' ? feedback : ''
  } catch(e) { message.textContent = e.message }
  finally { if(control) control.disabled = false }
}
function button(parent,label,action) {
  const node = el(parent,'button',label)
  node.type = 'button'
  node.onclick = () => perform(action,node)
  return node
}
function field(parent,key,label,type='text',value='',required=true) {
  const wrapper = el(parent,'label',label)
  const node = el(wrapper,Array.isArray(type)?'select':type==='textarea'?'textarea':'input')
  if(Array.isArray(type)) for(const option of type) node.add(new Option(option,option))
  else if(type!=='textarea') node.type = type
  if(type==='checkbox') { node.checked=!!value; wrapper.prepend(node) }
  else if(value!=='' && value!=null) node.value=value
  node.name=key
  node.required=required && type!=='checkbox'
  if(type==='number') node.min='0'
  return node
}
function submit(form,label,action) {
  const send=el(form,'button',label)
  send.type='submit'
  form.onsubmit=e=>{e.preventDefault();perform(()=>action(Object.fromEntries(new FormData(form))),send)}
}
async function api(path,payload,method,download=false) {
  const headers={}
  if((candidate||recruiter) && localStorage.token) headers.Authorization='Bearer '+localStorage.token
  if(payload && !(payload instanceof FormData)) {
    headers['Content-Type']='application/json'
    payload=JSON.stringify(payload)
  }
  const res=await fetch(base+path,{method:method || (payload?'POST':'GET'),headers,body:payload})
  if(res.ok && download) return res.blob()
  const data=await res.json().catch(()=>null)
  if(!res.ok) throw Error(data?.error || ({
    400:'Check the form and verification code.',
    401:'Sign in again to continue.',
    403:'Verify your identity and hiring authority in Account first.',
    404:'This item is no longer available.',
    409:'This record changed. Refresh and try again.',
    503:path.startsWith('account/send/') ? 'Email delivery is unavailable. Please try again later.' : 'The sign-in provider is unavailable.'
  }[res.status] || 'Request failed. Try again.'))
  return data
}
function session(data) {
  const role=data.role.toLowerCase()
  localStorage.setItem('token',data.token)
  localStorage.setItem('role',role)
  localStorage.setItem('username',data.username)
  localStorage.setItem('companyName',data.companyName||'')
  location.assign(role+'-dashboard.html'+(data.onboarding==='Recruiter'?'#recruiter-setup':data.onboarding?'#account':''))
}
async function google(link,host) {
  const {clientId}=await api('account/google')
  if(!clientId) { note(host||body,'Google sign-in is not configured on this server.');return }
  if(!window.google) await new Promise((resolve,reject)=>{
    const script=document.createElement('script')
    script.src='https://accounts.google.com/gsi/client'
    script.onload=resolve
    setTimeout(()=>reject(Error('Google could not load. Check your browser settings and retry.')),15000)
    script.onerror=()=>reject(Error('Google sign-in could not load.'))
    document.head.append(script)
  })
  const box=host||card(link?'Link your verified Google account':'Google sign-in')
  const role=link?null:field(box,'role','Portal',['Candidate','Recruiter'],typeof selectedRole!=='undefined' && selectedRole==='recruiter'?'Recruiter':'Candidate')
  window.google.accounts.id.initialize({client_id:clientId,callback:({credential})=>perform(async()=>{
    const result=await api('account/google',{credential,role:role?.value||'Candidate',link})
    if(link) await show(account)
    else session(result)
  })})
  window.google.accounts.id.renderButton(el(box,'div'),{theme:'outline',size:'large'})
}
function verification(kind,title) {
  const form=el(body,'form')
  el(form,'h3',title)
  const reset=kind==='reset'
  const email=reset?field(form,'email','Personal email','email'):null
  button(row(form),'Send code',async()=>{
    if(email && !email.reportValidity()) return
    await api('account/send/'+kind,{email:email?.value})
    return 'Check your inbox for a code. It expires in 15 minutes.'
  })
  field(form,'token','Verification code').autocomplete='one-time-code'
  if(reset) field(form,'password','New password · minimum 10 characters','password').minLength=10
  submit(form,reset?'Reset password':'Verify email',async data=>{
    await api('account/confirm/'+kind,data)
    if(reset) {form.reset();return 'Password changed. Close this panel and sign in.'}
    await show(account)
  })
}
async function account() {
  const a=await api('account')
  if(recruiter && a.company) { localStorage.companyName=a.company; document.getElementById("jobCompanyName").value=a.company }
  if(setup && a.recruiterId) return session(await api('account/switch/Recruiter',{}))
  const box=card(setup?'Set up your recruiter profile':a.email)
  if(setup) {
    note(box,a.email)
    note(box,'This login has a candidate profile only. '+(a.emailVerified?'Enter your company details below.':'Verify your email first, then add your company details.'))
  }
  note(box,[!setup && a.candidateId && 'SF-C-'+String(a.candidateId).padStart(5,'0'),
    a.recruiterId && 'SF-R-'+String(a.recruiterId).padStart(5,'0'),
    a.emailVerified?'Personal email verified':'Personal email not verified'].filter(Boolean).join(' · '))
  if(!a.emailVerified) {
    if(!a.linked && /@gmail\.com$/i.test(a.email)) {
      note(box,'Use the same Gmail address to verify your email and link Google sign-in.')
      await google(true,box)
      return
    }
    verification('personal','Verify personal email')
    return
  }
  const actions=row(box)
  if(recruiter||a.recruiterId) {
    const role=recruiter?'Candidate':'Recruiter'
    button(actions,'Switch to '+role,async()=>session(await api('account/switch/'+role,{})))
  }
  if(!setup && candidate && a.onboarded) button(actions,a.discoverable?'Stop recruiter discovery':'Allow verified recruiters to find and contact me',
    async()=>{await api('account/discovery?enabled='+!a.discoverable,{},'PUT');await show(account)})
  if(!a.linked) button(actions,'Link Google',()=>google(true))
  if(!setup && a.reviewer) {
    for(const review of await api('account/reviews')) {
      const item=card('Review hiring authority · '+review.companyName)
      note(item,[review.fullName,review.designation,review.website,review.corporateEmail].join(' · '))
      const buttons=row(item)
      for(const approve of [true,false]) button(buttons,approve?'Approve authority':'Reject',async()=>{
        await api('account/reviews/'+review.id,{verification:review.verification,approve})
        await show(account)
      })
    }
  }
  if(recruiter && a.verification==='Verified') {
    const brand=card('Company logo for recruitment email')
    const logo=field(brand,'file','Authorized PNG - 512 x 512 maximum, 128 KB','file')
    logo.accept='image/png'
    button(brand,'Upload logo',async()=>{
      if(!logo.reportValidity()) return
      const data=new FormData()
      data.append('file',logo.files[0])
      await api('account/logo',data,'PUT')
      return 'Logo saved.'
    })
  }
  const review=a.verification?.startsWith('Review:')
  const form=el(body,'form')
  el(form,'h3',a.recruiterId?'Recruiter profile':'Add a recruiter profile')
  note(form,review?'Hiring authority review pending.':a.verification||'Company email and website are optional.')
  const fields=el(form,'div','','sf-fields')
  for(const [key,label,type] of [['fullName','Full name'],['company','Company'],['designation','Designation'],['website','Website (optional)','url'],['corporateEmail','Company email (optional)','email'],['contact','Contact (optional)','text'],['hiringPreferences','Hiring preferences (optional)','text']])
    field(fields,key,label,type,a[key]||'',['fullName','company','designation'].includes(key))
  submit(form,'Submit for authority review',async data=>{
    if((review||a.verification==='Verified') && !confirm('Editing this profile requires a new authority review. Continue?')) return
    await api('account/recruiter',data,'PUT')
    if(setup) return session(await api('account/switch/Recruiter',{}))
    await show(account)
  })
}
async function assessments() {
  const versions=await api('Candidate/resumes')
  if(!versions.length) note(body,'Upload a résumé on the dashboard to complete onboarding.')
  for(const v of versions) {
    const cardNode=card(v.fileName+(v.isActive?' · Selected':''))
    const info=await api('Candidate/resumes/'+v.resumeId+'/assessment')
    note(cardNode,info.source+' · Résumé quality '+info.score+'/100 · Version '+v.resumeId)
    if(info.scoreBreakdown) {
      note(cardNode,'Document quality only. This score does not predict hiring decisions.')
      for(const [key,label] of Object.entries({clarity:'Clarity',skillsInContext:'Skills in context',ownership:'Individual contribution',impact:'Outcomes and validation'})) {
        const line=el(cardNode,'label',label+' '+info.scoreBreakdown[key]+'/25')
        const bar=el(line,'progress')
        bar.max=25
        bar.value=info.scoreBreakdown[key]
        bar.style.display='block'
        bar.style.width='100%'
      }
      if(info.analysisModel) note(cardNode,'Model: '+info.analysisModel)
    }
    if(info.summary) note(cardNode,info.summary)
    for(const key of ['strengths','weaknesses','skills','experience','projects','missing','recommendations','roles','evidence']) {
      if(info[key]?.length) {
        el(cardNode,'strong',key[0].toUpperCase()+key.slice(1))
        note(cardNode,Array.isArray(info[key])?info[key].join(', '):info[key])
      }
    }
    const form=el(cardNode,'form')
    field(form,'file','Replace this version · PDF, DOCX or TXT up to 5 MB','file').accept='.pdf,.docx,.txt'
    submit(form,'Replace résumé',async()=>{
      await api('Candidate/resumes?replaceId='+v.resumeId,new FormData(form))
      location.reload()
    })
  }
}
const applicationNumber = id => 'SF-APP-'+String(id).padStart(6,'0')
let source='SkillForge', searchTerm='', resultPage=1
async function vacancies() {
  if(candidate) {
    const panel=card('Find jobs')
    const filters=row(panel)
    const choice=field(filters,'source','Source',['All','SkillForge','Indeed','LinkedIn','Live','Demo'],source)
    const roleInput=document.getElementById('prefRoleAspiration')
    const cityInput=document.getElementById('prefLocation1')
    const term=field(filters,'query','Role or skill','search',roleInput.value,false)
    const city=field(filters,'city','City','search',cityInput.value,false)
    city.setAttribute('list','cityOptions')
    button(filters,'Search',async()=>{
      source=choice.value
      searchTerm=roleInput.value=term.value.trim()
      cityInput.value=city.value.trim()
      roleInput.dispatchEvent(new Event('change',{bubbles:true}))
      resultPage=1
      await show(vacancies)
    })
    if(source!=='SkillForge') {
      if(!searchTerm) note(panel,'Enter a role or skill to search external and saved listings.')
      else {
        const params=new URLSearchParams({keyword:searchTerm,location:cityInput.value||'Remote',country:document.getElementById('prefCountry').value,source,page:resultPage,pageSize:10})
        const data=await api('JobSearch/search?'+params)
        if(!data.scrapedJobs.length) note(panel,'No results from available providers. Try another source or check SkillForge vacancies.')
        for(const job of data.scrapedJobs) {
          const item=card(job.title)
          note(item,[job.source,job.companyName,job.location,new Date(job.fetchedAt).toLocaleDateString()].join(' / '))
          if(job.applyUrl && job.source!=='Synthetic demo') {
            const url=new URL(job.applyUrl)
            if(url.protocol==='https:') {
              const link=el(item,'a','Apply externally at '+url.hostname)
              link.href=url.href
              link.target='_blank'
              link.rel='noopener noreferrer'
            }
          }
        }
        for(const step of [-1,1]) if(step<0?resultPage>1:data.totalScrapedJobs>resultPage*10)
          button(panel,step<0?'Previous':'Next',async()=>{resultPage+=step;await show(vacancies)})
      }
      if(source!=='All') return
    }
  }
  let jobs=await api('hiring/jobs')
  const versions=candidate?await api('Candidate/resumes'):[]
  const applied=candidate?await api('hiring/applications'):[]
  const insights=new Map()
  if(candidate && versions.length) {
    const preferences=card('Recommended for your selected resume')
    note(preferences,'SkillForge ranks matches by skills and preferences. Scores do not predict hiring decisions. Application skill coverage is calculated separately for the submitted version.')
    const notice=field(preferences,'notice','Notice period in days (optional)','number',sessionStorage.getItem('sf-notice')||'',false)
    button(row(preferences),'Update recommendations',async()=>{
      if(!notice.reportValidity()) return
      sessionStorage.setItem('sf-notice',notice.value)
      await show(vacancies)
    })
    const pref=key=>document.getElementById('pref'+key)?.value.trim()||''
    const params=new URLSearchParams({role:pref('RoleAspiration'),mode:pref('WorkMode'),
      locations:[1,2,3].map(n=>pref('Location'+n)).filter(Boolean).join(',')})
    if(notice.value!=='') params.set('notice',notice.value)
    const results=await api('hiring/recommendations?'+params)
    jobs=results.map(result=>{insights.set(result.job.id,result);return result.job})
  }
  if(candidate && searchTerm) jobs=jobs.filter(j=>[j.roleTitle,j.companyName,j.requiredSkills].join(' ').toLowerCase().includes(searchTerm.toLowerCase()))
  const cityFilter=candidate?document.getElementById('prefLocation1').value.trim().toLowerCase():''
  if(cityFilter) jobs=jobs.filter(j=>[j.locations,j.workModes].join(' ').toLowerCase().includes(cityFilter))
  if(!jobs.length) note(body,'No vacancies match these filters. Try a different city or role.')
  for(const job of jobs) {
    const box=describe(job)
    note(box,'SkillForge - Internal vacancy')
    const insight=insights.get(job.id)
    if(insight) note(box,'Job match '+insight.score+'/100 - '+(insight.reasons.join(', ')||'Limited evidence')+
      (insight.gaps.length?' | Missing skills: '+insight.gaps.join(', '):''))
    if(!candidate) {
      const link=el(box,'a','Sign in to apply')
      link.href='./login.html'
    } else if(applied.some(a=>a.jobId===job.id)) note(box,applicationNumber(applied.find(a=>a.jobId===job.id).id)+' - See Applications for status.')
    else if(!versions.length) note(box,'Upload your first résumé before applying.')
    else {
      const select=field(box,'version','Share this résumé with '+job.companyName,[])
      for(const v of versions) select.add(new Option(v.fileName,v.resumeId,false,v.isActive))
      button(row(box),'Apply and share résumé',async()=>{
        const submitted=await api('hiring/apply/'+job.id+'?resumeId='+select.value+(sessionStorage.getItem('sf-notice')?'&notice='+encodeURIComponent(sessionStorage.getItem('sf-notice')):''),{})
        await show(applications)
        return 'Application submitted - '+applicationNumber(submitted.id)
      })
    }
  }
}
function describe(j) {
  const box=card(j.roleTitle+' · '+j.companyName)
  note(box,(demoMode?'Synthetic demo':'SkillForge vacancy')+(j.projectId?' · Project #'+j.projectId:''))
  note(box,[j.state,j.hiringType,j.locations,j.workModes,j.employmentType,j.salaryRange].filter(Boolean).join(' · '))
  note(box,j.jobDescription)
  note(box,'Required: '+j.requiredSkills+(j.preferredSkills?'\nPreferred: '+j.preferredSkills:'')+'\nStack: '+j.technologyStack)
  note(box,j.minYears+'–'+j.maxYears+' years · '+j.vacancies+' openings · '+j.noticeDays+' days notice'+(j.immediate?' · Immediate preferred':'')+
    (j.deadline?' · Apply by '+new Date(j.deadline).toLocaleString():''))
  return box
}
async function applications(jobId) {
  const records=await api(jobId?'hiring/jobs/'+jobId+'/applications':'hiring/applications')
  if(!records.length) note(body,'No applications yet.')
  for(const a of records) {
    const box=card(a.roleTitle+' · '+a.status)
    el(box,'strong',applicationNumber(a.id))
    note(box,a.companyName+' · Candidate '+a.candidateId+' · '+a.fileName+' · Version '+a.resumeVersionId)
    if(a.matchScore!=null) note(box,'Required skills matched: '+a.matchScore+'%')
    note(box,a.history.map(e=>new Date(e.at).toLocaleString()+'  '+e.status).join('\n'))
    const path='hiring/applications/'+a.id
    const actions=row(box)
    if(jobId && a.status!=='Withdrawn') button(actions,'Download submitted résumé',async()=>{
      const blob=await api(path+'/resume',null,'GET',true)
      const link=document.createElement('a')
      link.href=URL.createObjectURL(blob)
      link.download=blob.type.includes('json')?'assessment.json':a.fileName
      link.click()
      setTimeout(()=>URL.revokeObjectURL(link.href),30000)
    })
    const next={Applied:'Under Review','Under Review':'Shortlisted',Shortlisted:'Interview Scheduled','Interview Scheduled':'Selected'}[a.status]
    if(next) for(const status of jobId?[next,'Rejected']:['Withdrawn']) button(actions,status==='Withdrawn'?'Withdraw':status,async()=>{
      if(['Rejected','Withdrawn','Selected'].includes(status) && !confirm('Confirm '+status+'?')) return
      await api(path+(jobId?'/status?status='+encodeURIComponent(status):'/withdraw'),{})
      await show(()=>applications(jobId))
    })
  }
}
async function manage() {
  const a=await api('account')
  const ready=a.verification==='Verified'
  if(!ready) note(body,'Private drafts only. Complete verification in Account to publish, match and contact candidates.')
  const controls=row(body)
  button(controls,'New vacancy',()=>show(()=>draft({})))
  el(controls,'a','Plan a project').href='./project-hiring.html'
  const requested=Number(location.hash.replace('#job-',''))
  if(requested) history.replaceState(null,'',location.pathname)
  let focused=null
  for(const j of await api('hiring/mine')) {
    const box=describe(j)
    if(j.id===requested) focused=box
    if(j.projectId) {
      const ref=el(box,'a','Project #'+j.projectId+' · Plan '+j.planVersionId)
      ref.href='./project-hiring.html#project-'+j.projectId
    }
    if(j.needsReview) note(box,'Review the suggested experience range and complete employment terms and deadline before publishing.')
    const actions=row(box)
    if(j.state==='Draft') button(actions,'Edit draft',()=>show(()=>draft(j)))
    if(!ready || j.needsReview) continue
    const states={Draft:['Published','Closed'],Published:['Paused','Closed'],Paused:['Published','Closed']}[j.state]||[]
    for(const state of states) button(actions,{Published:'Publish',Paused:'Pause',Closed:'Close job'}[state],async()=>{
      if(state==='Closed' && !confirm('Close this vacancy permanently?')) return
      await api('hiring/jobs/'+j.id+'/'+state,{})
      await show(manage)
    })
    if(j.state!=='Draft') button(actions,'Applications',()=>show(()=>applications(j.id)))
  }
  if(focused) {
    focused.style.outline='2px solid var(--primary)'
    focused.scrollIntoView({block:'center'})
  }
}
function draft(j) {
  const form=el(body,'form')
  el(form,'h3','Private vacancy draft')
  field(form,'roleTitle','Job title','text',j.roleTitle)
  field(form,'jobDescription','Job description','textarea',j.jobDescription).rows=5
  const fields=el(form,'div','','sf-fields')
  for(const [key,label,type,optional] of [
    ['hiringType','Hiring type',['Fresher','Experienced']],['employmentType','Employment type'],
    ['requiredSkills','Required skills · comma separated'],['preferredSkills','Preferred skills','text',true],
    ['technologyStack','Technology stack'],['locations','Locations'],['workModes','Work mode'],
    ['salaryRange','Salary range and currency'],['minYears','Minimum years','number'],['maxYears','Maximum years','number'],
    ['vacancies','Vacancies','number'],['noticeDays','Maximum notice in days','number']])
    field(fields,key,label,type,j[key] ?? (key==='vacancies'?1:''),!optional)
  const date=j.deadline?new Date(j.deadline):null
  field(fields,'deadline','Deadline · local time','datetime-local',date?new Date(+date-date.getTimezoneOffset()*60000).toISOString().slice(0,16):'')
  field(form,'immediate','Prefer immediate joiners','checkbox',j.immediate)
  submit(form,'Save draft',async data=>{
    for(const key of ['minYears','maxYears','vacancies','noticeDays']) data[key]=Number(data[key])
    data.immediate=!!data.immediate
    data.deadline=new Date(data.deadline).toISOString()
    await api('hiring/draft'+(j.id?'?id='+j.id:''),data)
    await show(manage)
  })
}
async function show(view) {
  body.replaceChildren()
  dialog.scrollTop=0
  for(const [node,fn] of navigation) node.setAttribute('aria-current',String(fn===view))
  await view()
}
async function notifications(){
  const items=await api('account/notifications')
  if(!items.length) note(body,'Application and selection updates will appear here.')
  for(const item of items) note(card(item.title),new Date(item.created).toLocaleString()+' - Email: '+item.state)
}
if(setup) {
  document.querySelector('.dashboard-container').hidden=true
  document.querySelector('nav')?.setAttribute('hidden','')
  dialog.addEventListener('close',()=>{
    for(const key of ['token','role','username','companyName']) localStorage.removeItem(key)
    location.replace('./login.html')
  })
}
const screens=setup?[['Recruiter setup',account],['Back to sign in',()=>dialog.close()]]:candidate?[['Applications',applications],['Open jobs',vacancies],['Résumés',assessments],['Account',account],['Notifications',notifications]]:
  recruiter?[['Vacancies',manage],['Account',account],['Notifications',notifications]]:
  login?[['Google',()=>google(false)],['Reset password',()=>verification('reset','Password reset')]]:[['Open jobs',vacancies]]
const navigation=screens.map(([title,fn])=>[button(tabs,title,()=>show(fn)),fn])
const close=button(tabs,'×',()=>dialog.close())
close.className='sf-close'
close.setAttribute('aria-label','Close')
document.getElementById('hiringOpen').onclick=()=>{
  dialog.showModal()
  perform(()=>show(screens[0][1]))
}

api('mode').then(info=>{
  demoMode=info?.demo===true
  if(demoMode) {
    const banner=el(document.body,'div',info.liveResumeAnalysis?'Demo | Gemini resume analysis enabled | Email off':'Synthetic demo · Local estimates · Email off','sf-demo')
    const host=document.querySelector('.auth-tools') || document.body
    host.prepend(banner)
  }
}).catch(()=>{})
if(recruiter && /^#(hiring|job-\d+)$/.test(location.hash)) document.getElementById('hiringOpen').click()

if (setup || ((candidate || recruiter) && location.hash==='#account')) {
  dialog.showModal()
  perform(()=>show(account))
}
