import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { once } from "node:events";
import { request } from "node:http";
import { createInterface } from "node:readline";
import { AuthClient, testPasswordHash } from "./auth-client.mjs";

const dll = "tests/RecoveryHost/bin/Release/net10.0/RecoveryHost.dll";

function start(args) {
  // Deliberately hostile inherited settings, with unreachable loopback sentinels.
  return spawn(process.env.DOTNET_HOST_PATH || "dotnet", [dll, ...args], {
    windowsHide: true,
    stdio: ["pipe", "pipe", "pipe"],
    env: {
      ...process.env,
      Database__Provider: "Cosmos",
      Cosmos__Endpoint: "http://127.0.0.1:1",
      ConnectionStrings__Progress: "invalid",
      Database__Initialize: "true",
      Database__SeedDemo: "true",
      Database__ReadOnly: "false",
      Auth__PasswordHash: "invalid",
      ASPNETCORE_URLS: "http://127.0.0.1:1",
      Kestrel__Endpoints__Extra__Url: "http://127.0.0.1:1",
    },
  });
}

export async function withRecovery(check) {
  const child = start(["--synthetic"]);
  const exit = once(child, "exit");
  const timer = setTimeout(() => child.kill(), 90000);
  const errors = [];
  child.stderr.on("data", (piece) => errors.push(String(piece)));
  const lines = createInterface({ input: child.stdout });
  child.stdin.write(testPasswordHash + "\n");
  let base;
  try {
    for await (const line of lines) {
      const found = /^READY (http:\/\/127\.0\.0\.1:\d+)\/$/.exec(line);
      assert.ok(found, "Unexpected stdout during recovery");
      base = found[1];
      await check(base);
      break;
    }
    assert.ok(base, "Host did not start");
  } finally {
    child.stdin.end();
    const [code] = await exit;
    clearTimeout(timer);
    assert.equal(code, 0, "Recovery process failed");
    assert.equal(errors.length, 0, "Unexpected logs");
  }
  await assert.rejects(fetch(base, { signal: AbortSignal.timeout(2000) }));
}

function foreignHost(base) {
  return new Promise((resolve, reject) => {
    const call = request(
      base,
      { headers: { Host: "other.invalid" } },
      (res) => {
        res.resume();
        resolve(res.statusCode);
      },
    );
    call.on("error", reject);
    call.end();
  });
}

if (import.meta.main) {
  for (const args of [
    [],
    ["--dt01e"],
    ["--dt01e", "other.trazo-backup"],
    ["--file", "synthetic.trazo-backup"],
    ["--synthetic", "--target", "other"],
  ]) {
    const child = start(args);
    const exit = once(child, "exit");
    child.stdin.end();
    assert.equal((await exit)[0], 2);
  }
  console.log("PASS rejects paths, implicit input and target overrides");
  let previous;
  await withRecovery(async (base) => {
    const client = new AuthClient(base);
    const home = await client.fetch("/");
    assert.equal(home.status, 200);
    assert.match(await home.text(), /Recuperación local/);
    assert.equal(home.headers.get("cache-control"), "no-store");
    assert.match(
      home.headers.get("content-security-policy"),
      /connect-src 'self'/,
    );
    assert.equal(await foreignHost(base), 403);
    for (const headers of [
      { Origin: "https://other.invalid" },
      { "Sec-Fetch-Site": "cross-site" },
    ])
      assert.equal(
        (await client.fetch("/api/auth/session", { headers })).status,
        403,
      );
    for (const path of ["/import", "/activities/new", "/openapi/v1.json"])
      assert.equal((await client.fetch(path)).status, 404);
    for (const path of [
      "/api/activities",
      "/api/body-measurements",
      "/api/database-info",
      "/api/dashboard",
    ])
      assert.equal((await client.fetch(path)).status, 401);
    assert.equal((await client.session()).authenticated, false);
    assert.equal(
      (
        await client.fetch(
          "/api/auth/login",
          { method: "POST", body: "{}" },
          false,
        )
      ).status,
      400,
    );
    assert.equal((await client.login("wrong")).status, 401);
    const login = await client.login();
    assert.equal(login.status, 200);
    const cookie = login.headers
      .getSetCookie()
      .find((v) => /^trazo-recovery-[a-f0-9]+=/.test(v));
    assert.ok(
      cookie &&
        /httponly/i.test(cookie) &&
        /samesite=strict/i.test(cookie) &&
        !/expires=/i.test(cookie),
    );
    previous = new Map(client.cookies);
    const get = async (route) => {
      const response = await client.fetch("/api" + route);
      assert.equal(response.status, 200, route);
      assert.equal(response.headers.get("cache-control"), "no-store");
      return response.json();
    };
    assert.equal((await get("/database-info")).database, "Memoria local");
    assert.equal((await get("/database-info/")).database, "Memoria local");
    const list = await get("/activities");
    const body = await get("/body-measurements");
    assert.equal(list.length, 3);
    assert.equal(body.length, 1);
    const run = list.find((a) => a.type === "Running");
    const detail = await get("/activities/" + run.id);
    assert.equal(detail.running.laps.length, 1);
    assert.match(detail.rawPayloadJson, /9007199254740993.*"x":1, "x":2/);
    const filter = "?from=" + run.date + "&to=" + run.date;
    await get("/dashboard" + filter);
    assert.equal((await get("/analytics" + filter)).totals.sessions, 3);
    await get("/strength/exercises");
    await get("/strength/progress?exercise=Press");
    for (const [method, route] of [
      ["POST", "/activities"],
      ["DELETE", "/activities/" + run.id],
      ["POST", "/body-measurements"],
      ["DELETE", "/body-measurements/" + body[0].id],
      ["PUT", "/activities"],
      ["PATCH", "/activities"],
      ["POST", "/auth/other"],
    ]) {
      const response = await client.fetch("/api" + route, {
        method,
        body: "{}",
      });
      assert.equal(response.status, 405);
    }
    assert.deepEqual(await get("/activities"), list);
    assert.deepEqual(await get("/body-measurements"), body);
    assert.equal(
      (await client.fetch("/api/auth/logout", { method: "POST" })).status,
      204,
    );
    assert.equal((await client.fetch("/api/activities")).status, 401);
  });
  console.log(
    "PASS isolated HTTP, host/origin, real login/CSRF, read-only routes, logout and shutdown",
  );
  await withRecovery(async (base) => {
    const client = new AuthClient(base);
    client.cookies = previous;
    assert.equal((await client.fetch("/api/activities")).status, 401);
    assert.equal((await client.session()).authenticated, false);
  });
  console.log("PASS cookies from previous rehearsal rejected");
}
