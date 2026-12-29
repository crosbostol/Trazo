import test from "node:test";
import assert from "node:assert/strict";
import {
  clock,
  km,
  pace,
  scaleFor,
  trace,
  zoom,
  nearest,
} from "../frontend/src/fit/plot.ts";
const s = {
  seconds: [0, 1, 2, 8, 9, 10],
  distanceCm: [0, 90, 250, 250, 400, 520],
  pauseEdges: [2, 8],
};
const range = { start: 0, end: 10 };
test("cursor uses original samples, including repeated distances", () => {
  const a = scaleFor(s, range, true);
  assert.equal(a.distance, true);
  assert.equal(nearest(a.fractions, 250 / 520), 2);
  assert.equal(nearest(a.fractions, 0.75), 4);
  assert.equal(a.atTime(9), 400 / 520);
  assert.equal(a.fractions[2], a.fractions[3]);
  for (const missing of [null, 0])
    assert.equal(
      scaleFor(
        { ...s, distanceCm: [0, 90, missing, 250, 400, 520] },
        range,
        true,
      ).distance,
      false,
    );
  assert.equal(scaleFor(s, { start: 2, end: 8 }, true).distance, false);
});
test("no interpolation through missing samples, pauses or stopped pace", () => {
  const a = scaleFor(s, range, false);
  assert.equal(trace([1, 2, 3, 4, 5, 6], a).line.match(/M/g).length, 2);
  const b = trace([1, 2, 3, 4, null, 6], a);
  assert.equal(b.line.match(/M/g).length, 3);
  assert.equal(b.coordinates[4], null);
  assert.equal(
    trace(
      s.seconds.map(() => null),
      a,
    ).hasData,
    false,
  );
  const t = scaleFor({ ...s, pauseEdges: [1, 9] }, range, false);
  assert.equal(trace(s.seconds, t).coordinates[2], null);
  assert.equal(pace(0), null);
  assert.equal(pace(null), null);
  assert.equal(clock(pace(2454)), "6:47");
  assert.equal(clock(7515), "2:05:15");
  assert.equal(km(249717), "2,50");
});
test("two-minute window clamps without reverting to the whole run", () => {
  assert.deepEqual(zoom(23, 1000), { start: 0, end: 120 });
  assert.deepEqual(zoom(400, 1000), { start: 340, end: 460 });
  assert.deepEqual(zoom(980, 1000), { start: 880, end: 1000 });
  assert.deepEqual(zoom(10, 100), { start: 0, end: 100 });
});
test("long chart retains both spikes in one bucket with a bounded path", () => {
  const seconds = Array.from({ length: 86401 }, (_, i) => i);
  const a = scaleFor(
    { seconds, distanceCm: seconds, pauseEdges: [] },
    { start: 0, end: 86400 },
    false,
  );
  const values = seconds.map(() => 125);
  values[200] = 75;
  values[202] = 190;
  const p = trace(values, a);
  assert.equal(p.min, 75);
  assert.equal(p.max, 190);
  assert.match(p.line, / 93.00L.* 7.00/);
  assert.ok(p.line.length < 50000);
  assert.equal(p.coordinates.length, seconds.length);
});
