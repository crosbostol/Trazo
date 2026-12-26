import assert from "node:assert/strict";
export async function checkFit(request, client) {
  const date = "2025-03-03";
  const hash = "a".repeat(64);
  const series = {
    version: 1,
    timerMs: 120000,
    elapsedSeconds: 125,
    seconds: [0, 60, 125],
    distanceCm: [0, 12000, 24000],
    speedMmS: [0, 2000, 2000],
    altitudeDm: [0, 200, 200],
    bpm: [120, null, 132],
    cadence128: [null, 20000, 20000],
    watts: [0, 200, 200],
    field90: [null, null, 0],
    laps: [],
    segments: [],
    pauseEdges: [60, 65],
    heartZones: null,
    powerZones: null,
  };
  const input = {
    hash,
    date,
    sport: "running",
    commune: "Centro",
    notes: null,
    targetId: null,
    series,
    summary: {
      distanceKm: 0.24,
      totalDurationSeconds: 120,
      averageHeartRate: 126,
    },
  };
  const path = "/api/activities/fit";
  const send = (value, csrf = true) =>
    client.fetch(path, { method: "POST", body: JSON.stringify(value) }, csrf);
  assert.equal((await send(input, false)).status, 400);
  await request(path, "POST", { ...input, series: null }, 400);
  await request(
    path,
    "POST",
    { ...input, series: { ...series, segments: [null] } },
    400,
  );
  await request(
    path,
    "POST",
    { ...input, series: { ...series, elapsedSeconds: 86401 } },
    400,
  );
  const legacy = await request(
    "/api/activities",
    "POST",
    {
      date,
      type: "Running",
      durationSeconds: 121,
      notes: "prueba",
      rpe: 5,
      rawPayload: { source: "manual" },
      running: { averageHeartRate: 120, maxHeartRate: 144 },
    },
    201,
  );
  const [match] = await request(path + "/matches", "POST", { hash, date });
  assert.equal(match.id, legacy.id);
  for (const invalid of [
    { seconds: [0, 60, 59] },
    { bpm: [101] },
    { positionLat: 123 },
    { watts: [0, -2, 200] },
  ])
    await request(
      path,
      "POST",
      { ...input, series: { ...series, ...invalid } },
      400,
    );
  await request(path, "POST", { ...input, sport: "cycling" }, 400);
  assert.equal(
    (await request(path, "POST", { ...input, targetId: legacy.id })).id,
    legacy.id,
  );
  await request(path, "POST", input, 409);
  await request(
    path,
    "POST",
    { ...input, hash: "f".repeat(64), targetId: legacy.id },
    409,
  );
  const actual = await request("/api/activities/" + legacy.id);
  assert.equal(actual.notes, "prueba");
  assert.equal(actual.rpe, 5);
  assert.deepEqual(actual.rawPayload, legacy.rawPayload);
  assert.equal(actual.running.averageHeartRate, 126);
  assert.equal(actual.running.maxHeartRate, 144);
  assert.equal(actual.fitHash, hash);
  assert.equal(actual.commune, "Centro");
  assert.equal(actual.fitArchive, undefined);
  assert.equal((await request("/api/activities")).length, 1);
  await request("/api/activities/" + legacy.id, "DELETE", undefined, 204);
  const responses = await Promise.all([send(input), send(input)]);
  assert.deepEqual(responses.map((r) => r.status).sort(), [200, 409]);
  assert.equal((await request("/api/activities")).length, 1);
  const saved = await responses.find((r) => r.ok).json();
  assert.equal(
    (await request(path + "/matches", "POST", { date: "2025-03-04", hash }))[0]
      .id,
    saved.id,
  );
  await request("/api/activities/" + saved.id, "DELETE", undefined, 204);
  console.log(
    "PASS FIT match, atomic link, concurrent uploads, conflict, invalid series, deletion and reimport",
  );
}
