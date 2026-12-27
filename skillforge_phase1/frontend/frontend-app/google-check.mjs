import http from 'node:http'
import {readFile} from 'node:fs/promises'
import {resolve,sep,extname} from 'node:path'
import {spawn} from 'node:child_process'
import {request} from 'playwright'
const dist=resolve('dist')
const root='http://127.0.0.1:'+process.env.SF_TEST_PORT
const api=await request.newContext({baseURL:root})
const origin='http://localhost:5173'
const server=http.createServer(async(req,res)=>{
  try {
    if(req.headers.host!=='localhost:5173')return res.writeHead(403).end()
    const path=new URL(req.url,origin).pathname
    if(path==='/login.html') console.log('Chrome requested login page')
    if(path==='/api/account/google' && req.method==='GET')console.log('Loading Google button')
    if(path.startsWith('/api/')){
      if(!['/api/account/google','/api/mode'].includes(path))return res.writeHead(404).end()
      if(req.method==='POST' && req.headers.origin!==origin)return res.writeHead(403).end()
      let body=''
      for await (const chunk of req){body+=chunk;if(body.length>20000)return res.writeHead(413).end()}
      const response=await api.fetch(path,{method:req.method,data:body||undefined,headers:{'content-type':'application/json'}})
      if(req.method==='POST'){
        console.log('Sign-in HTTP',response.status())
        if(response.ok()){
          const {token}=await response.json()
          const account=await api.get('/api/account',{headers:{authorization:'Bearer '+token}})
          console.log('Authenticated session HTTP',account.status())
          if(account.ok()){
            res.writeHead(200,{'Content-Type':'application/json'}).end(JSON.stringify({verified:true}))
            setTimeout(()=>process.exit(0),4000)
            return
          }
        }
      }
      return res.writeHead(response.status(),{'Content-Type':'application/json'}).end(await response.body())
    }
    const file=resolve(dist,'.'+path)
    if(!file.startsWith(dist+sep))return res.writeHead(403).end()
    const type={'.html':'text/html','.js':'text/javascript','.css':'text/css','.svg':'image/svg+xml'}[extname(file)]
    if(!type)return res.writeHead(404).end()
    let data=await readFile(file)
    if(path==='/login.html') data=data.toString().replace('</body>',`<script>
      const originalFetch=window.fetch;
      window.fetch=async(...args)=>{
        const response=await originalFetch(...args);
        if(String(args[0]).endsWith('/api/account/google') && args[1]?.method==='POST' && response.ok()){
          document.body.innerHTML='<h1>SkillForge sign-in verified. You can close this window.</h1>';
          return new Promise(()=>{});
        }
        return response;
      };
      window.addEventListener('DOMContentLoaded',()=>document.querySelector('#hiringOpen')?.click())
    </script></body>`)
    res.writeHead(200,{'Content-Type':type+'; charset=utf-8'}).end(data)
  }catch{res.writeHead(404).end()}
})
server.listen(5173,'127.0.0.1',()=>{
  console.log('Opening Chrome login')
  spawn('C:/Program Files/Google/Chrome/Application/chrome.exe',['--incognito','--new-window',origin+'/login.html'],{stdio:'ignore',detached:true}).unref()
})
setTimeout(()=>process.exit(1),720000)
