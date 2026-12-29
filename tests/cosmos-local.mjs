import assert from 'node:assert/strict'
import { spawn } from 'node:child_process'
import { once } from 'node:events'
import { createInterface } from 'node:readline'
import { AuthClient, checkAuth, testPasswordHash } from './auth-client.mjs'
import { checkCosmosData } from './cosmos-scenarios.mjs'

import { checkFit } from './fit-api.mjs'

const args = process.argv.slice(2)
assert.ok(!args.length || (args.length === 1 && ['--scale', '--fit-scale'].includes(args[0])), 'Expected one local scale mode')
const key = process.env.TRAZO_EMULATOR_KEY
assert.ok(key && Buffer.from(key, 'base64').length === 64, 'Missing Windows emulator key')
const env = Object.fromEntries(
  Object.entries(process.env).filter(([k]) =>
    /^(systemroot|windir|path|temp|tmp|userprofile|localappdata|appdata|programfiles|dotnet_root)$/i.test(
      k,
    ),
  ),
)
const child = spawn(
  process.env.DOTNET_EXECUTABLE || 'dotnet',
  ['tests/CosmosLocal/bin/Release/net10.0/CosmosLocal.dll', '--synthetic', ...args],
  { env, windowsHide: true, stdio: ['pipe', 'pipe', 'inherit'] },
)
const exit = once(child, 'exit')
const lines = createInterface({ input: child.stdout })[Symbol.asyncIterator]()
child.stdin.on('error', () => {})
child.stdin.write(testPasswordHash + '\n' + key + '\n')
const passed = (message) => console.log('PASS ' + message)
let base, database, client
async function ready() {
  for (;;) {
    const { value, done } = await lines.next()
    assert.ok(!done, 'Local server did not start')
    if (value.startsWith('PASS ')) {
      console.log(value)
      continue
    }
    const target = /^READY (http:\/\/127\.0\.0\.1:\d+)\/ (trazo_test_[a-f0-9]{32})$/.exec(value)
    assert.ok(target, 'Unexpected local test output')
    if (database) assert.equal(database, target[2])
    ;[, base, database] = target
    break
  }
}
async function request(route, method = 'GET', body, expected = 200) {
  assert.ok(route.startsWith('/api/'))
  const response = await client.fetch(route, {
    method,
    body: body === undefined || typeof body === 'string' ? body : JSON.stringify(body),
  })
  assert.equal(
    response.status,
    expected,
    method + ' ' + route.split('?')[0] + ' status ' + response.status,
  )
  const text = await response.text()
  return text ? JSON.parse(text) : null
}
try {
  await ready()
  client = await checkAuth(base)
  client.timeoutMs = 120000
  await checkCosmosData({ request, database, base, passed })
  await checkFit(request, client)
  const cookies = new Map(client.cookies)
  child.stdin.write('restart\n')
  await ready()
  client = new AuthClient(base, {}, 120000)
  client.cookies = cookies
  assert.equal((await client.session()).authenticated, true)
  assert.equal((await request('/api/body-measurements')).length, 1)
  assert.equal((await request('/api/dashboard')).totalActivities, 0)
  await request('/api/auth/logout', 'POST', undefined, 204)
  assert.equal((await client.session()).authenticated, false)
  passed('session and persisted Data Protection across independent API hosts')
  child.stdin.write('recover\n')
  await ready()
  client = new AuthClient(base, {}, 120000)
  client.cookies = cookies
  assert.equal((await client.session()).authenticated, false)
  assert.equal((await client.login()).status, 200)
  const rows = await request('/api/activities')
  assert.equal(rows.length, 257)
  const date = rows[0].date
  const filter = '?from=' + date + '&to=' + date
  const dashboard = await request('/api/dashboard' + filter)
  assert.equal(dashboard.sessions, 257)
  assert.equal(dashboard.activities.length, 5)
  assert.equal(new Set(dashboard.activities.map((a) => a.id)).size, 5)
  assert.equal(dashboard.latestActivity.id, dashboard.activities[0].id)
  const report = await request('/api/analytics' + filter + '&includeStrength=true')
  assert.equal(report.totals.sessions, 257)
  assert.equal(report.strength.exercises[0].volumeKg, 200)
  assert.doesNotMatch(JSON.stringify(report), /rawPayload/)
  assert.equal((await request('/api/body-measurements')).length, 1)
  const detail = await request('/api/activities/' + rows.find((a) => a.type === 'Running').id)
  assert.ok(detail.rawPayloadJson.length > 2 * 1024 * 1024)
  await request('/api/auth/logout', 'POST', undefined, 204)
  passed('restored login, detail, measurement, dashboard ties, evolution and strength')
  child.stdin.write('finish\n')
  for await (const line of lines) {
    assert.ok(line.startsWith('PASS '))
    console.log(line)
  }
} finally {
  child.stdin.end()
  const [code] = await exit
  if (code !== 0) process.exitCode = 1
}
