import { writeFileSync } from 'node:fs'
import { test, expect as baseExpect } from '@playwright/test'
import { resolve, sep } from 'node:path'

const expect = baseExpect.configure({ timeout: 240000 })

test.use({ browserName: 'chromium', launchOptions: {timeout:600000} })
test('SkillForge vacancies, application and shortlist on the isolated API', async ({ browser }) => {
  test.skip(!process.env.SF_CANDIDATE || !process.env.SF_OWNER, 'Use tests/hiring.py with SF_BROWSER=1')
  test.setTimeout(2700000)
  const dist = resolve('dist')
  const origin = 'http://127.0.0.1:'+(process.env.SF_TEST_PORT||'19419')
  const errors = []
  const film = process.env.SF_FILM
  const tracks = new Map()
  async function mark(view, scene) {
    if (!film) return
    const track = tracks.get(view.page())
    track.times[scene] = Date.now()
    await view.page().waitForTimeout(1400)
  }
  async function finish(view) {
    if (!film) return
    const page = view.page()
    const track = tracks.get(page)
    await page.waitForTimeout(900)
    track.end = Date.now()
    await page.context().close()
    await page.video().saveAs(resolve(film,track.role+'.webm'))
    writeFileSync(resolve(film,track.role+'.json'),JSON.stringify(track))
  }
  async function capture(view, name) {
    if (!process.env.SF_SHOWCASE) return
    await mark(view, name)
    await view.page().screenshot({
      path: resolve(process.env.SF_SHOWCASE, name+'.png'),
      animations: 'disabled', timeout: 240000
    })
  }
  async function portal(role, token) {
    console.log('Opening',role||'landing')
    const context = await browser.newContext({recordVideo:film ? {dir:resolve(film,'raw'),size:{width:1280,height:760}} : undefined,viewport:{width:1600,height:950},reducedMotion:'reduce'})
    await context.route('**/*', async route => {
      const url = new URL(route.request().url())
      if (!['localhost','127.0.0.1'].includes(url.hostname)) return route.abort()
      if (url.pathname.startsWith('/api/')) {
        if (url.origin === origin) return route.continue()
        if (route.request().method() === 'OPTIONS')
          return route.fulfill({status:204,headers:{'access-control-allow-origin':origin,'access-control-allow-headers':'authorization, content-type','access-control-allow-methods':'GET,POST,DELETE,PUT'}})
        const response = await route.fetch({url:origin+url.pathname+url.search})
        return route.fulfill({response, headers:{...response.headers(),'access-control-allow-origin':origin}})
      }
      const path=resolve(dist,'.'+url.pathname)
      if (!path.startsWith(dist+sep)) return route.abort()
      await route.fulfill({path}).catch(()=>route.abort())
    })
    const page = await context.newPage()
    tracks.set(page,{role:role||'public',times:{}})
    page.setDefaultTimeout(240000)
    page.on('pageerror',e=>console.error('Page error',e.message))
    page.on('pageerror', error=>errors.push(error.message))
    if (role) await page.addInitScript(({role,token})=>{
      localStorage.setItem('role',role)
      localStorage.setItem('username','Demo')
      localStorage.setItem('companyName','North')
      localStorage.setItem('token',token)
    },{role,token})
    await page.goto(origin+'/'+(role?role+'-dashboard':'landing')+'.html',{waitUntil:'domcontentloaded'})
    await page.locator('#sf-hiring').waitFor({state:'attached'})
    await page.locator('#hiringOpen').click()
    return page.locator('#sf-hiring')
  }
  const jobs=await portal()
  await expect(jobs).toContainText('Backend Engineer')
  await capture(jobs, '01')
  await finish(jobs)
  if(film && process.env.SF_ALTERNATE) {
    const other=await portal('candidate',process.env.SF_ALTERNATE)
    tracks.get(other.page()).role='alternate'
    await other.getByRole('button',{name:'Withdraw'}).waitFor()
    await mark(other,'started')
    other.page().once('dialog',dialog=>dialog.accept())
    await other.getByRole('button',{name:'Withdraw'}).click()
    await expect(other).toContainText('Withdrawn')
    await mark(other,'withdrawn')
    await finish(other)
  }
  const candidate=await portal('candidate',process.env.SF_CANDIDATE)
  if(film){
    await candidate.locator('.sf-head button').nth(2).click()
    await expect(candidate).toContainText('quality')
    await mark(candidate,'assessment')
  }
  await mark(candidate,'browse')
  await candidate.getByText('Open jobs',{exact:true}).click()
  await expect(candidate).toContainText('Job match')
  await capture(candidate, '02')
  await candidate.getByText('Apply and share résumé').click()
  await expect(candidate).toContainText('Applied')
  await capture(candidate, '03')
  const owner=await portal('recruiter',process.env.SF_OWNER)
  await mark(owner,'inbox')
  await owner.getByText('Applications',{exact:true}).click()
  await owner.getByRole('button',{name:'Under Review'}).waitFor()
  await capture(owner, '04')
  await owner.getByRole('button',{name:'Under Review'}).click()
  await mark(owner,'review')
  await owner.getByRole('button',{name:'Shortlisted'}).click()
  await expect(owner.getByRole('button',{name:'Interview Scheduled'})).toBeVisible()
  await mark(owner,'shortlist')
  await candidate.getByRole('button',{name:'Applications'}).click()
  await expect(candidate).toContainText('Shortlisted')
  await capture(candidate, '05')
  if(film && process.env.SF_ALTERNATE) {
    await owner.getByRole('button',{name:'Interview Scheduled'}).click()
    await owner.getByRole('button',{name:'Selected',exact:true}).waitFor()
    await mark(owner,'interview')
    owner.page().once('dialog',dialog=>dialog.accept())
    await owner.getByRole('button',{name:'Selected',exact:true}).click()
    await expect(owner.locator('h3').filter({hasText:'Selected'})).toHaveCount(2)
    await mark(owner,'selected')
    await candidate.getByRole('button',{name:'Applications'}).click()
    await expect(candidate.locator('h3')).toContainText('Selected')
    await mark(candidate,'history')
  }
  await candidate.getByRole('button',{name:'Account'}).click()
  await expect(candidate).toContainText('SF-C-')
  await mark(candidate,'profile')
  await finish(candidate)
  const page=owner.page()
  console.log('Opening project planner')
  await owner.getByRole('button',{name:'Vacancies'}).click()
  if(film){
    await owner.getByRole('button',{name:'Pause',exact:true}).click()
    await owner.getByRole('button',{name:'Publish',exact:true}).waitFor()
    await mark(owner,'paused')
    await owner.getByRole('button',{name:'Publish',exact:true}).click()
    await owner.getByRole('button',{name:'Pause',exact:true}).waitFor()
    await mark(owner,'published')
  }
  await owner.getByRole('link',{name:'Plan a project'}).click()
  await expect(page.locator('#companyName')).toHaveValue('North')
  await mark(owner,'brief')
  await page.locator('#projectName').fill('Orchid web')
  await page.locator('#companyType').fill('Retail')
  await page.locator('#techStack').fill('React, .NET, SQL, AWS')
  await page.locator('#projectDescription').fill('Create a customer reporting dashboard and API for monitoring merchant orders and refunds.')
  await page.locator('#deadline').fill(new Date(Date.now()+180*86400000).toISOString().slice(0,10))
  await page.locator('#projectName').scrollIntoViewIfNeeded()
  await capture(owner, '06')
  await page.locator('#submitButton').click()
  console.log('Project submitted')
  await expect(page.locator('#planMeta')).toContainText('Local estimate')
  await expect(page.locator('#phaseList')).toContainText('Trade-off')
  await mark(owner,'plan')
  await page.locator('[data-count="0"]').fill('4')
  await page.locator('#saveVersion').click()
  console.log('Saving plan revision')
  await expect(page.locator('#planStatus')).toContainText('Revision saved')
  await capture(owner, '07')
  await page.locator('#approveButton').click()
  await expect(page.locator('#planStatus')).toContainText('private drafts created')
  await expect(page.locator('#progress')).toContainText('Review draft')
  await page.locator('#progress').scrollIntoViewIfNeeded()
  await capture(owner, '08')
  await page.reload({waitUntil:'domcontentloaded'})
  await page.locator('#projects').selectOption({label:'Orchid web · Approved'})
  await expect(page.locator('#versions option')).toHaveCount(2)
  await page.locator('#progress a').first().click()
  await expect(page.locator('#sf-hiring')).toContainText('Review the suggested experience')
  await capture(owner, '09')
  await finish(owner)
  expect(errors).toEqual([])
})
