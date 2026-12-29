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
  const report = () => request("/api/analytics?from=" + date + "&to=" + date);
  assert.equal((await report()).fit, null);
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
  const updated = await report();
  assert.equal(updated.totals.sessions, 1);
  assert.equal(updated.fit.sessions, 1);
  assert.equal(updated.fit.pending, 0);
  assert.equal(updated.fit.continuous.valid, 0);
  assert.doesNotMatch(
    JSON.stringify(updated),
    /rawPayload|distanceCm|speedMmS|fitHash|fitArchive/,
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
  const read = (id, key = hash, encoding = "gzip") =>
    client.fetch(path + "/" + id, {
      headers: { "X-Fit-Hash": key, "Accept-Encoding": encoding },
    });
  assert.equal((await read(legacy.id, "bad")).status, 400);
  assert.equal((await read(legacy.id, "0".repeat(64))).status, 404);
  assert.equal(
    (await read("11111111-1111-1111-1111-111111111111")).status,
    404,
  );
  const anonymous = await fetch(client.base + path + "/" + legacy.id, {
    headers: { "X-Fit-Hash": hash },
  });
  assert.equal(anonymous.status, 401);
  for (const encoding of ["gzip", "identity"]) {
    const detail = await read(legacy.id, hash, encoding);
    assert.equal(detail.status, 200);
    assert.equal(
      detail.headers.get("content-encoding"),
      encoding === "gzip" ? "gzip" : null,
    );
    assert.match(detail.headers.get("cache-control"), /no-store/);
    assert.deepEqual(await detail.json(), series);
  }
  console.log("PASS authenticated FIT series, ID binding, gzip and identity");

  assert.equal((await request("/api/activities")).length, 1);
  await request("/api/activities/" + legacy.id, "DELETE", undefined, 204);
  assert.equal((await read(legacy.id)).status, 404);
  const responses = await Promise.all([send(input), send(input)]);
  assert.deepEqual(responses.map((r) => r.status).sort(), [200, 409]);
  assert.equal((await request("/api/activities")).length, 1);
  assert.equal((await report()).fit.pending, 0);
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
