import { chromium } from '@playwright/test'
import { mkdir, writeFile } from 'node:fs/promises'
import { resolve } from 'node:path'
import { once } from 'node:events'

// Only run on the local, isolated demo. No persistent browser profile or auth files.
const port = Number(process.env.SF_WALKTHROUGH_PORT || 5174)
const origin = 'http://127.0.0.1:' + port
const mode = await fetch(origin + '/api/mode').then(r => r.json())
if (!mode.demo) throw Error('Use an isolated SkillForge demo for the recording.')
const out = resolve('test-results', 'walkthrough', String(Date.now()))
await mkdir(out, {recursive:true})
const browser = await chromium.launch({channel:'chrome', headless:false, timeout:600000})
const options = {viewport:{width:1440,height:900}, reducedMotion:'reduce', acceptDownloads:false}
async function localWindow(settings) {
  const context = await browser.newContext({...options,...settings,serviceWorkers:'block'})
  await context.route('**/*', route => {
    const url = new URL(route.request().url())
    if (url.origin===origin || (['http://127.0.0.1:10000','http://localhost:10000'].includes(url.origin) && url.pathname.startsWith('/api/') && !route.request().isNavigationRequest()))
      return route.continue()
    return route.abort()
  })
  context.setDefaultTimeout(240000)
  const page = await context.newPage()
  context.on('page', other=>{if(other!==page) void other.close().catch(()=>{})})
  return {context,page}
}
try {
  const setup=await localWindow({})
  let begin
  const ready = new Promise(resolve=>{begin=resolve})
  await setup.page.exposeFunction('startWalkthrough',()=>begin(true))
  await setup.page.addInitScript(()=>{
    window.addEventListener('keydown',event=>{
      if(event.key==='F8' && localStorage.token && location.pathname.endsWith('-dashboard.html')){
        event.preventDefault()
        window.startWalkthrough()
      }
    })
  })
  await setup.page.goto(origin+'/login.html',{waitUntil:'domcontentloaded'})
  await setup.page.locator('#roleBtn-candidate').waitFor({state:'visible'})
  console.log('Sign in, then press F8 on a dashboard to begin. Close the recording tab to finish.')
  const start=await Promise.race([ready,once(setup.page,'close').then(()=>false)])
  if(start) {
    const state=await setup.context.storageState()
    const url=new URL(setup.page.url())
    if(url.origin!==origin || !url.pathname.endsWith('-dashboard.html')) throw Error('Start from your dashboard.')
    const capture=await localWindow({storageState:state,recordVideo:{dir:out,size:options.viewport}})
    await setup.context.close()
    const markers=[]
    const started=Date.now()
    capture.page.on('framenavigated',frame=>{
      if(frame===capture.page.mainFrame()) markers.push({ms:Date.now()-started,page:new URL(frame.url()).pathname})
    })
    const closed=once(capture.page,'close')
    await capture.page.goto(origin+url.pathname,{waitUntil:'domcontentloaded'})
    console.log('Recording the demo tab. Close this tab when finished.')
    await closed
    await capture.context.close()
    await writeFile(resolve(out,'chapters.json'),JSON.stringify(markers))
    console.log('Saved in',out)
  }
} finally {await browser.close()}
