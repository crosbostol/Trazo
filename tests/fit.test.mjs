import test from "node:test";
import assert from "node:assert/strict";
import { decodeFit } from "../frontend/src/fit/decode.ts";
import { sample } from "./fit-fixture.mjs";

test("running FIT preserves clock, pauses, units and missing values", async () => {
  const b = sample();
  const fit = await decodeFit(b.buffer);
  assert.equal(fit.summary.totalDurationSeconds, 120);
  assert.equal(fit.summary.distanceKm, 0.24);
  assert.equal(fit.summary.averagePaceSecondsPerKm, 500);
  assert.equal(fit.summary.laps[0].durationSeconds, 120);
  assert.equal(fit.series.seconds.at(-1), 125);
  assert.equal(fit.series.distanceCm.at(-1), 24000);
  assert.deepEqual(fit.series.pauseEdges, [60, 65]);
  assert.equal(fit.series.cadence128[0], 159 * 128);
  assert.equal(fit.series.bpm[6], null);
  assert.equal(fit.series.bpm[0], 126);
  assert.deepEqual(fit.series.segments, [
    { kind: "walk", start: 8, end: 9, timerMs: null },
  ]);
  assert.deepEqual(fit.series.heartZones, {
    belowMs: 10000,
    lowerBounds: [100, 120, 140, 160, 180],
    timeMs: [20000, 90000, 0, 0, 0],
  });
  assert.equal(fit.hash, (await decodeFit(b.buffer)).hash);
  assert.doesNotMatch(
    JSON.stringify(fit),
    /position|serialNumber|latitude|longitude|123456789|987654321|timestamp/i,
  );
});
test("refuse invalid CRC, empty file, walking and cycling", async () => {
  const b = sample();
  b[25] ^= 1;
  await assert.rejects(decodeFit(b.buffer), /verificar/);
  await assert.rejects(decodeFit(new ArrayBuffer(0)), /8 MB/);
  await assert.rejects(decodeFit(new ArrayBuffer(8 * 1024 * 1024 + 1)), /8 MB/);
  for (const sport of ["walking", "cycling"])
    await assert.rejects(decodeFit(sample(sport).buffer), /JSON/);
});
