import { test } from "node:test";
import assert from "node:assert/strict";
import {
  validateActivityJson,
  formatActivityJson,
  updateSubjective,
} from "../frontend/src/importActivity.ts";
import {
  ImportErrors,
  locateIssues,
  copySummary,
} from "../frontend/src/importIssues.ts";

function errors(source) {
  try {
    validateActivityJson(source);
  } catch (e) {
    assert.ok(e instanceof ImportErrors);
    return locateIssues(source, e.issues);
  }
  assert.fail("Expected invalid activity");
}
test("multiple local errors with exact paths and UTF-16 editor offsets", () => {
  const source =
    '{\r\n"notes":"á😀","rawPayload":{"date":0,"durationSeconds":2},\r\n"DATE":"2026-02-30","type":"Running","durationSeconds":0,"mood":8,\r\n"running":{"laps":[{},{"durationSeconds":417.6}]}}';
  const list = errors(source);
  assert.deepEqual(
    list.map((i) => i.path),
    ["date", "durationSeconds", "mood", "running.laps[1].durationSeconds"],
  );
  assert.equal(list[0].offset, source.indexOf('"2026'));
  assert.equal(list[1].offset, source.indexOf(':0,"mood"') + 1);
  assert.equal(list[3].line, 4);
  assert.equal(list[3].offset, source.indexOf("417.6"));
  assert.equal(list[3].received, 417.6);
  assert.ok(!copySummary(list).includes("417.6"));
});
test("syntax and server byte offsets including CRLF and non-ASCII", () => {
  const source = '{\r\n"notes":"ñ😀",}';
  const offset = source.indexOf("}");
  const local = errors(source)[0];
  assert.equal(local.offset, offset);
  const api = locateIssues(source, [
    {
      path: "$",
      line: 2,
      byteColumn: Buffer.byteLength(source.slice(3, offset)) + 1,
    },
  ])[0];
  assert.equal(api.offset, offset);
  assert.equal(api.column, offset - 2);
  assert.equal(local.line, 2);
});
test("ambiguous, absent or escaped paths and nested sets", () => {
  const source =
    '{"type":"Strength","date":0,"DATE":1,"exercises":[{"exerciseName":"","sets":[null,{"duration\\u0053econds":1.5}]}]}';
  const list = errors(source);
  assert.equal(list[0].offset, undefined);
  assert.equal(list[1].path, "durationSeconds");
  assert.equal(list[1].offset, undefined);
  assert.equal(list.at(-1).offset, source.indexOf("1.5"));
  assert.equal(list.at(-2).path, "exercises[0].sets[0]");
});
test("clipboard never includes custom messages, keys, IDs, notes or received values", () => {
  const text = copySummary([
    {
      path: "PRIVATE",
      message: "PRIVATE",
      code: "PRIVATE",
      received: 10000,
      relatedPaths: ["PRIVATE", "durationSeconds"],
    },
    {
      path: "exercises[0].sets[1].weightKg",
      message: "PRIVATE",
      code: "number_required",
    },
    { path: "running.laps[1].activityId", code: "invalid_id" },
  ]);
  assert.doesNotMatch(text, /PRIVATE|10000|activityId/);
  assert.match(text, /durationSeconds/);
  assert.match(text, /weightKg/);
});
test("format and subjective edits preserve numeric tokens and duplicated opaque keys", () => {
  const raw =
    '{"energy":1,"n":9007199254740993,"n":1e400,"p":1.234567890123456789}';
  const source =
    '{"date":"2026-01-01","type":"Running","durationSeconds":1,"running":{},"rawPayload":' +
    raw +
    "}";
  assert.ok(updateSubjective(source, "energy", 2).includes(raw));
  assert.equal(formatActivityJson(source).replace(/\s/g, ""), source);
  assert.equal(
    errors('{"running":{"laps":[' + "null,".repeat(80) + "null]}}").length,
    50,
  );
});
