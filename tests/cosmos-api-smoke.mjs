// Integration against an explicitly selected disposable Cosmos database only.
// Caller creates/deletes the isolated database/container and grants data access.
// No resource creation, production URL, personal password or SQL connection here.
import assert from 'node:assert/strict'
import { spawn } from 'node:child_process'
import { existsSync, mkdirSync, writeFileSync } from 'node:fs'
import { createServer } from 'node:net'
import { fileURLToPath } from 'node:url'
import path from 'node:path'
import { AuthClient, checkAuth, testPassword, testPasswordHash } from './auth-client.mjs'
import { checkCosmosData } from './cosmos-scenarios.mjs'

const root = fileURLToPath(new URL('../', import.meta.url))
const endpoint = process.env.COSMOS_TEST_ENDPOINT
const database = process.env.COSMOS_TEST_DATABASE
const container = process.env.COSMOS_TEST_CONTAINER ?? 'records'
assert.match(endpoint ?? '', /^https:\/\/[a-z0-9-]+\.documents\.azure\.com(?::443)?\/?$/)
assert.match(database ?? '', /^trazo_test_[a-zA-Z0-9_]+$/, 'A disposable trazo_test_* database is required')
assert.match(container, /^records(?:_test_[a-zA-Z0-9_]+)?$/)
const bundledDotnet = path.join(root, 'artifacts/tooling/dotnet/dotnet.exe')
const dotnet = process.env.DOTNET_EXECUTABLE ?? (existsSync(bundledDotnet) ? bundledDotnet : 'dotnet')
const dll = path.join(root, 'backend/bin/Debug/net10.0/Progress.Api.dll')
assert.ok(existsSync(dll), 'Build backend Debug before running Cosmos smoke')
const port = Number(process.env.COSMOS_TEST_PORT ?? 5145)
assert.ok(Number.isInteger(port) && port >= 1024 && port <= 65535)
const base = `http://127.0.0.1:${port}`
const createdIds = new Set()
const bodyIds = []
const report = { startedAt: new Date().toISOString(), database, container, provider: 'Cosmos',
  syntheticDataOnly: true, checks: [], requiresDatabaseCleanup: true }
let server, serverLog = '', client

function safe(text) {
  for (const secret of [testPassword, testPasswordHash, process.env.COSMOS_TEST_KEY, process.env.Cosmos__Key].filter(Boolean))
    text = text.replaceAll(secret, '[REDACTED]')
  return text
}
function passed(message) { report.checks.push(message); console.log(`PASS ${message}`) }
async function stopServer() {
  if (!server || server.exitCode !== null || server.signalCode !== null) return
  const stopped = new Promise(resolve => server.once('exit', resolve))
  server.kill()
  await stopped
}
async function startServer() {
  const started = performance.now()
  server = spawn(dotnet, [dll, '--contentRoot', path.join(root, 'backend'), '--environment', 'Development',
    '--urls', base, '--Database:Provider=Cosmos', '--Database:Initialize=false', '--Database:SeedDemo=false'], {
    cwd: root, windowsHide: true, stdio: ['ignore', 'pipe', 'pipe'],
    env: { ...process.env, Auth__PasswordHash: testPasswordHash,
      Cosmos__Endpoint: endpoint, Cosmos__Database: database, Cosmos__Container: container,
      ...(process.env.COSMOS_TEST_KEY ? { Cosmos__Key: process.env.COSMOS_TEST_KEY } : {}),
    },
  })
  server.stdout.on('data', chunk => { serverLog += chunk })
  server.stderr.on('data', chunk => { serverLog += chunk })
  for (let attempt = 0; attempt < 120; attempt++) {
    assert.equal(server.exitCode, null, 'Cosmos API process exited; see sanitized startup logs')
    try {
      const response = await fetch(base + '/health/ready', { signal: AbortSignal.timeout(2000) })
      if (response.status === 200) return Math.round(performance.now() - started)
    } catch { /* first startup can wait for Azure CLI credentials/key ring */ }
    await new Promise(resolve => setTimeout(resolve, 500))
  }
  throw new Error('Cosmos API did not become ready within 60 seconds')
}
async function request(route, method = 'GET', body, expected = 200) {
  const response = await client.fetch(route, { method,
    body: body === undefined ? undefined : typeof body === 'string' ? body : JSON.stringify(body),
  })
  const text = await response.text()
  assert.equal(response.status, expected, `${method} ${route}: ${safe(text.slice(0, 2000))}`)
  const data = text ? JSON.parse(text) : null
  if (method === 'POST' && route === '/api/activities' && data?.id) createdIds.add(data.id)
  if (method === 'POST' && route === '/api/body-measurements' && data?.id) bodyIds.push(data.id)
  if (method === 'DELETE' && response.ok) createdIds.delete(route.split('/').at(-1))
  return data
}

try {
  await new Promise((resolve, reject) => {
    const probe = createServer()
    probe.once('error', reject)
    probe.listen(port, '127.0.0.1', () => probe.close(resolve))
  })
  report.initialStartupMs = await startServer()
  client = await checkAuth(base)
  client.timeoutMs = 120000
  const marker = await checkCosmosData({ request, database, base, passed })

  const heldCookies = new Map(client.cookies)
  await stopServer()
  report.restartStartupMs = await startServer()
  const refreshed = new AuthClient(base, {}, 120000)
  refreshed.cookies = heldCookies
  assert.equal((await refreshed.session()).authenticated, true,
    'Same cookie must survive a different process reading the Cosmos key ring')
  client = refreshed
  assert.equal((await request('/api/body-measurements')).length, 1)
  assert.equal((await request('/api/dashboard')).totalActivities, 0)
  passed('persisted Cosmos DataProtection key ring preserves cookie across process restart')
  assert.ok(!serverLog.includes(marker), 'Opaque payload marker must not appear in backend logs')
  assert.ok(!serverLog.includes(testPassword) && !serverLog.includes(testPasswordHash), 'Auth credentials must not be logged')
  if (process.env.COSMOS_TEST_KEY) assert.ok(!serverLog.includes(process.env.COSMOS_TEST_KEY), 'Cosmos key must not be logged')
  await request('/api/auth/logout', 'POST', undefined, 204)
  assert.equal((await client.session()).authenticated, false)
  report.success = true
} catch (error) {
  report.success = false
  report.error = safe(error.message)
  console.error(safe(error.message))
  console.error(safe(serverLog.slice(-5000)))
  process.exitCode = 1
} finally {
  // Only roots returned by this process are deleted. Other records, including
  // body/key/chunk documents, are removed when caller deletes the disposable DB.
  const cleanupFailures = []
  if (createdIds.size && client && server?.exitCode === null && server?.signalCode === null) {
    try {
      if (!(await client.session()).authenticated) await client.login()
      for (const id of [...createdIds]) {
        const response = await client.fetch(`/api/activities/${id}`, { method: 'DELETE' })
        if (![204, 404].includes(response.status)) cleanupFailures.push(id)
        else createdIds.delete(id)
      }
    } catch { cleanupFailures.push('API cleanup unavailable') }
  }
  await stopServer()
  report.remainingCreatedActivityIds = [...createdIds]
  report.cleanupFailures = cleanupFailures
  report.createdBodyIds = bodyIds
  report.completedAt = new Date().toISOString()
  const output = path.join(root, 'artifacts/cosmos-api-smoke')
  mkdirSync(output, { recursive: true })
  writeFileSync(path.join(output, 'results.json'), JSON.stringify(report, null, 2) + '\n')
  console.log(`Cosmos smoke complete; success=${report.success === true}. Delete disposable database ${database} to remove synthetic body/key/chunk records.`)
}
