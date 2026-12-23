import assert from "node:assert/strict";
import test from "node:test";
import {
  weeksEnding,
  validate,
  query,
  signed,
  amount,
  headline,
  splitInsights,
  timeLabel,
} from "../frontend/src/analytics/display.ts";
test("Inclusive weeks and custom limits across New Year", () => {
  const s = { ...weeksEnding("2026-01-04", 12), strength: false };
  assert.equal(s.from, "2025-10-13");
  assert.equal(weeksEnding(s.to, 24).from, "2025-07-21");
  assert.equal(validate({ ...s, from: "2025-01-06" }, s.to), "");
  for (const from of ["2025-01-05", "2025-02-29", "", "2026-02-01"])
    assert.ok(validate({ ...s, from }, s.to));
  assert.ok(validate(s, "2026-01-03"));
  assert.equal(query(s), "from=2025-10-13&to=2026-01-04");
  assert.match(query({ ...s, strength: true }), /includeStrength=true/);
});
test("Sport units, sparse evidence and true zero", () => {
  assert.equal(amount(366, "s/km"), "6:06 min/km");
  assert.equal(signed(-6, "s/km"), "-6 s/km");
  assert.equal(amount(null, "kg"), "—");
  assert.equal(amount(0, "kg"), "0 kg");
  assert.equal(timeLabel(119.6), "2 h");
  assert.equal(
    headline({
      samples: [{ valid: 2, minimum: 6, missing: 4, unit: "pares" }],
    }),
    "2 / 6 pares",
  );
});
test("Server order without duplicated findings", () => {
  const insights = ["a", "b", "c"].map((code) => ({ code, topic: "gap" }));
  const { featured, groups } = splitInsights({
    insights,
    highlights: ["b", "a"],
  });
  assert.deepEqual(featured, [insights[1], insights[0]]);
  assert.deepEqual(groups[0].items, [insights[2]]);
});
