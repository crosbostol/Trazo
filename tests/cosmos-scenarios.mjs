import assert from 'node:assert/strict'
import { randomBytes } from 'node:crypto'
import { checkImport } from './import-checks.mjs'
import { checkDashboardPeriods } from './dashboard-checks.mjs'
import { checkWalking } from './walking-checks.mjs'
import { checkStrengthProgress, progressPath } from './strength-progress-checks.mjs'

// Shared assertions only. Each runner owns its endpoint policy, credentials and cleanup.
export async function checkCosmosData({ request, database, base, passed }) {
  const info = await request('/api/database-info')
  assert.equal(info.database, database, 'Test process must point at the explicitly selected test database')
  assert.equal(info.isDemo, false)
  assert.equal(info.hasLegacySeedHistory, false)
  assert.deepEqual(await request('/api/activities'), [], 'Refuse an existing activity dataset')
  assert.deepEqual(await request('/api/body-measurements'), [], 'Refuse an existing body dataset')
  const empty = await request('/api/dashboard')
  assert.equal(empty.totalActivities, 0)
  assert.equal(empty.latestActivity, null)
  assert.equal(empty.recentPaceSecondsPerKm, null)
  assert.equal(empty.weeklyDistance.length, 12)
  assert.ok(empty.weeklyDistance.every(x => x.distanceKm === 0))
  passed('authentication/CSRF, explicit test database, empty legacy dashboard')

  await checkImport(request, empty.asOf)
  passed('shared import regressions and exact raw JSON precision')
  await checkDashboardPeriods(request, empty.asOf)
  passed('shared ranged/legacy dashboard contracts and Other activity')
  await checkWalking(request, empty.asOf, undefined, { sqlChecks: false })
  passed('shared Walking HTTP/domain regressions without SQL-only constraints')
  await checkStrengthProgress(request, undefined, base, { sqlChecks: false })
  passed('shared strength grouping/PRs/nulls/zero/timing/sides and immediate deletion')

  // .NET OrdinalIgnoreCase must not conflate Unicode expansions like ß and SS.
  const unicodeIds = []
  for (const [name, weight] of [['Straße', 10], ['STRASSE', 100], ['Press / & ? ñ', 20]]) {
    const value = await request('/api/activities', 'POST', { date: empty.asOf, type: 'Strength', durationSeconds: 60,
      exercises: [{ exerciseName: name, order: 1, sets: [{ setNumber: 1, reps: 5, weightKg: weight }] }] }, 201)
    unicodeIds.push(value.id)
  }
  assert.equal((await request(progressPath('straße'))).prs.heaviestWeight.value, 10)
  assert.equal((await request(progressPath('strasse'))).prs.heaviestWeight.value, 100)
  assert.equal((await request(progressPath('Press / & ? ñ'))).prs.heaviestWeight.value, 20)
  for (const id of unicodeIds) await request(`/api/activities/${id}`, 'DELETE', undefined, 204)
  passed('Unicode ordinal grouping and URL-encoded exercise names')

  // High entropy prevents gzip from hiding an implementation that only handles a
  // single Cosmos document. Base64 is valid ASCII JSON string data by construction.
  const entropy = randomBytes(2200000).toString('base64')
  const marker = 'COSMOS_PRIVATE_PAYLOAD_SENTINEL'
  const raw = `{"id":9007199254740993,"huge":1e200000,"duplicate":1,"duplicate":2,"nul":"\\u0000","marker":"${marker}","entropy":"${entropy}"}`
  assert.ok(Buffer.byteLength(raw) > 2 * 1024 * 1024)
  const largeBody = `{"date":"${empty.asOf}","type":"Other","durationSeconds":60,"rawPayload":${raw}}`
  const large = await request('/api/activities', 'POST', largeBody, 201)
  assert.ok(large.rawPayloadJson === raw, 'Create response preserves exact large raw JSON')
  assert.ok((await request(`/api/activities/${large.id}`)).rawPayloadJson === raw, 'Detail preserves exact large raw JSON')
  const duplicate = await request('/api/activities', 'POST', largeBody, 201)
  await request(`/api/activities/${large.id}`, 'DELETE', undefined, 204)
  assert.ok((await request(`/api/activities/${duplicate.id}`)).rawPayloadJson === raw,
    'Deleting one activity must preserve another activity sharing content-addressed chunks')
  const slim = await request(`/api/dashboard?from=${empty.asOf}&to=${empty.asOf}`)
  assert.doesNotMatch(JSON.stringify(slim), /rawPayload|COSMOS_PRIVATE_PAYLOAD_SENTINEL/)
  await request(`/api/activities/${duplicate.id}`, 'DELETE', undefined, 204)
  assert.equal((await request('/api/activities')).length, 0)
  passed('>2 MB high-entropy payload, exact round-trip, shared chunks and slim dashboard')

  const body = await request('/api/body-measurements', 'POST', {
    date: empty.asOf, weightKg: 75.5, bodyFatPercentage: 18.25, notes: 'Synthetic Cosmos fixture',
  }, 201)
  assert.ok(body.id)
  assert.equal((await request('/api/body-measurements')).find(x => x.id === body.id).weightKg, 75.5)
  await request('/api/body-measurements', 'POST', { date: empty.asOf, weightKg: -1 }, 400)
  passed('body measurements create/read and domain validation')
  return marker
}
