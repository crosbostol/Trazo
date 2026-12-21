import { test } from 'node:test'
import assert from 'node:assert/strict'
import { exportActivityJson } from '../frontend/src/exportActivity.ts'
import { validateActivityJson } from '../frontend/src/importActivity.ts'

const rawPayloadJson = '{"activityId":"source","n":9007199254740993,"n":1e400,"p":1.234567890123456789}'
const common = { id: 'internal', date: '2026-01-01', durationSeconds: 900, rawPayloadJson }
for (const [type, details] of Object.entries({
  Running: { running: { activityId:'internal', distanceKm: 3, laps: [
    { activityId:'internal', lapNumber:1, distanceKm:1, durationSeconds:300, averagePaceSecondsPerKm:300 }
  ] } },
  Walking: { walking: { activityId:'internal', steps:0 } },
  Strength: { exercises:[{ id:'internal', order:0, exerciseName:'Plancha', sets:[
    { id:'internal', strengthExerciseId:'internal', setNumber:1, reps:0, durationSeconds:45, weightKg:null, side:'Both' }
  ] }] },
})) test('Export '+type+' using only creation fields', () => {
  const text = exportActivityJson({...common,type,...details})
  const validated = validateActivityJson(text)
  assert.ok(text.includes(rawPayloadJson))
  assert.ok(!text.includes('internal'))
  assert.equal(validated.type, type)
  if (type === 'Running') assert.deepEqual(validated.running.laps[0], {
    lapNumber:1, distanceKm:1, durationSeconds:300, averagePaceSecondsPerKm:300
  })
  if (type === 'Walking') assert.equal(validated.walking.steps, 0)
  if (type === 'Strength') assert.equal(validated.exercises[0].sets[0].reps, 0)
})
