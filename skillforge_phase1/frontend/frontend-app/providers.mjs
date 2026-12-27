import { request } from 'playwright'
import { randomBytes } from 'node:crypto'
const api = await request.newContext({baseURL:'http://127.0.0.1:'+process.env.SF_TEST_PORT+'/api/', timeout:180000})
async function check(name, run) {
  try {
    if (!await run()) throw Error()
    console.log(name,'passed')
  } catch {console.log(name,'failed'); process.exitCode=1}
}
const interactive = googleWindow().catch(e=>{console.log('Google window error',e.name);process.exitCode=1})
try {
  await check('Google client configuration',async()=> Boolean((await (await api.get('account/google')).json()).clientId))
  await check('Google invalid token rejected',async()=> (await api.post('account/google',{data:{credential:'invalid',role:'Candidate',link:false}})).status()===401)
  await check('Gemini resume assessment',async()=>{
    const data={name:'Sample Developer',email:'example@example.test',role:'Candidate',password:randomBytes(18).toString('hex')}
    if (!(await api.post('Auth/register',{data})).ok()) return false
    const {token}=await (await api.post('Auth/login',{data})).json()
    const headers={authorization:'Bearer '+token}
    const response=await api.post('Candidate/resumes',{headers,multipart:{file:{name:'sample.txt',mimeType:'text/plain',buffer:Buffer.from('Sample Developer. Backend Engineer with 4 years of experience building C# and SQL services. Built order reporting APIs using ASP.NET Core and PostgreSQL. Reduced average response time by 25%.')}}})
    const {resumeId}=await response.json()
    const assessment=await (await api.get('Candidate/resumes/'+resumeId+'/assessment',{headers})).json()
    return assessment.source==='Gemini' && assessment.score>0
  })
  await check('Apify listing',async()=>{
    const result=await (await api.get('JobSearch/search?keyword=Software%20Engineer&location=Mumbai&country=IN&pageSize=1')).json()
    return result.scrapedJobs.some(j=>j.source==='Apify live' && j.title && j.companyName && j.applyUrl)
  })
  if(process.env.SF_EMAIL_TO) await check('SMTP verification submission',async()=>{
    const data={name:'Email Check',email:process.env.SF_EMAIL_TO,role:'Candidate',password:randomBytes(18).toString('hex')}
    if (!(await api.post('Auth/register',{data})).ok()) return false
    const {token}=await (await api.post('Auth/login',{data})).json()
    const res=await api.post('account/send/personal',{headers:{authorization:'Bearer '+token},data:{},maxRetries:0})
    console.log('Verification HTTP',res.status())
    return res.status()===202
  })
} finally { await api.dispose() }

async function googleWindow() {
  if(process.env.SF_GOOGLE_UI!=='1') return
  const { chromium } = await import('playwright')
  const {resolve,sep}=await import('node:path')
  const dist=resolve('dist')
  const browser=await chromium.launch({channel:'chrome',headless:false})
  try {
    const page=await browser.newPage()
    const origin='http://localhost:5173'
    await page.context().route(origin+'/**',async route=>{
      const url=new URL(route.request().url())
      if(url.pathname.startsWith('/api/')){
        const res=await route.fetch({url:'http://127.0.0.1:'+process.env.SF_TEST_PORT+url.pathname+url.search})
        return route.fulfill({response:res})
      }
      const path=resolve(dist,'.'+url.pathname)
      if(!path.startsWith(dist+sep))return route.abort()
      await route.fulfill({path}).catch(()=>route.abort())
    })
    await page.goto(origin+'/login.html',{waitUntil:'domcontentloaded',timeout:120000})
    await page.locator('#hiringOpen').click({timeout:90000})
    console.log('Google window ready')
    const res=await page.waitForResponse(r=>r.url().endsWith('/api/account/google') && r.request().method()==='POST',{timeout:480000})
    console.log('Google sign-in HTTP',res.status())
    if(!res.ok())process.exitCode=1
    await page.waitForTimeout(3000)
  } finally { await browser.close() }
}

await interactive
