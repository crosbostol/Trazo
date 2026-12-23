// Real application and Vite output, anonymous loopback requests only.
import assert from 'node:assert/strict'
import { spawn } from 'node:child_process'
import { fileURLToPath } from 'node:url'
import { readFileSync } from 'node:fs'
import { once } from 'node:events'
import { testPasswordHash } from './auth-client.mjs'

const file = name => fileURLToPath(new URL('../' + name, import.meta.url))
const expected = readFileSync(file('frontend/public/ai-import.txt'))
const server = spawn(process.env.DOTNET_EXECUTABLE || 'dotnet', [
  file('backend/bin/Debug/net10.0/Progress.Api.dll'),
  '--contentRoot', file('backend'), '--webroot', file('frontend/dist'),
  '--environment', 'Development', '--urls', 'http://127.0.0.1:0',
  '--Database:Provider=SqlServer', '--Database:Initialize=false', '--Database:SeedDemo=false',
  '--ConnectionStrings:Progress=Server=tcp:127.0.0.1,1;Database=progress_test_guide;Connect Timeout=1;ConnectRetryCount=0',
  '--Logging:LogLevel:Microsoft.Hosting.Lifetime=Information'
], { windowsHide:true, env:{...process.env,Auth__PasswordHash:testPasswordHash}, stdio:['ignore','pipe','ignore'] })
try {
  const base = await new Promise((resolve,reject)=>{
    const timer=setTimeout(()=>reject(new Error('Local API did not start')),20000)
    server.once('error',reject)
    server.once('exit',()=>{clearTimeout(timer);reject(new Error('Local API exited'))})
    let output=''
    server.stdout.on('data',chunk=>{
      output+=chunk
      const address=output.match(/http:\/\/127\.0\.0\.1:[1-9]\d+/)
      if(address){clearTimeout(timer);resolve(address[0])}
    })
  })
  const get = route => fetch(base + route,{redirect:'error', signal:AbortSignal.timeout(5000)})
  const guide = await get('/ai-import.txt')
  assert.equal(guide.status,200)
  assert.match(guide.headers.get('content-type'),/^text\/plain;\s*charset=utf-8$/i)
  assert.equal(guide.headers.has('set-cookie'),false)
  assert.deepEqual(Buffer.from(await guide.arrayBuffer()),expected)
  for(const route of ['/api/activities','/api/dashboard','/openapi/v1.json'])
    assert.equal((await get(route)).status,401,route)
  console.log('PASS public UTF-8 guide in built app, no cookie or redirect, anonymous APIs protected')
} finally {
  if(server.exitCode===null && server.pid) {
    const exit=once(server,'exit')
    server.kill()
    await exit
  }
}
