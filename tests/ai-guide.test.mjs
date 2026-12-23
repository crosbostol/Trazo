import { test } from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { validateActivityJson } from '../frontend/src/importActivity.ts'

const guide = readFileSync(new URL('../frontend/public/ai-import.txt', import.meta.url), 'utf8')
test('Public guide has one importable example per sport and no private references', () => {
  assert.doesNotMatch(guide, /https?:|\/api\/|@|password|secret|token|azure|connectionstring|[a-f\d]{8}-(?:[a-f\d]{4}-){3}[a-f\d]{12}/i)
  const sports = []
  for (const [, source] of guide.matchAll(/```json\s*([\s\S]+?)\s*```/g)) {
    const activity = validateActivityJson(source)
    sports.push(activity.type)
    assert.doesNotMatch(source, /"(?:id|activityId|strengthExerciseId|createdAt|updatedAt|rawPayloadJson)"\s*:/i)
  }
  assert.deepEqual(sports.sort(), ['Cycling','Hiking','Other','Running','Strength','Walking'])
})
