import { test } from "node:test";
import assert from "node:assert/strict";
import {
  validate,
  scrub,
  scrubReport,
  fingerprint,
  fingerprintSource,
  labelsFor,
  titleFor,
  bodyFor,
  neutralize,
  fence,
  normalizeFrame,
  shouldComment,
} from "../src/logic.js";
import { crash, wrongDevice } from "./fixtures.js";

test("a crash and a wrong detection fit the schema", () => {
  assert.equal(validate(crash()).ok, true);
  assert.equal(validate(wrongDevice()).ok, true);
  assert.equal(validate({ schema: 1, kind: "error", appVersion: "2.7.7", problem: { kind: "blocked", folder: "%USERPROFILE%\\Documents\\JoyPro2" } }).ok, true);
});

test("everything else is rejected", () => {
  assert.equal(validate(null).ok, false);
  assert.equal(validate([]).ok, false);
  assert.equal(validate("x").ok, false);
  assert.equal(validate(crash({ kind: "spam" })).ok, false);
  assert.equal(validate(crash({ appVersion: "" })).ok, false);
  assert.equal(validate(crash({ appVersion: undefined })).ok, false);
  assert.equal(validate(crash({ extra: "field" })).ok, false, "unknown top-level field");
  assert.equal(validate(crash({ exception: { type: "X", stack: "y" } })).ok, false, "unknown nested field");
  assert.equal(validate(crash({ exception: undefined })).ok, false, "a crash needs its exception");
  assert.equal(validate(crash({ schema: 2 })).ok, false);
  assert.equal(validate(crash({ os: 12 })).ok, false);
  assert.equal(validate(crash({ os: "x".repeat(201) })).ok, false);
  assert.equal(validate(crash({ files: Array(101).fill("a") })).ok, false);
  assert.equal(validate(wrongDevice({ device: { vidPid: "4098:BEF1" } })).ok, false, "no picked model");
  assert.equal(validate(wrongDevice({ device: { ...wrongDevice().device, axes: 1.5 } })).ok, false);
  assert.equal(validate({ schema: 1, kind: "error", appVersion: "2.7.7" }).ok, false, "an error says what went wrong");
});

test("user folders, e-mail addresses and tokens are scrubbed", () => {
  assert.equal(scrub("C:\\Users\\Pilot\\Saved Games\\DCS"), "%USERPROFILE%\\Saved Games\\DCS");
  assert.equal(scrub("c:/users/Pilot/AppData"), "%USERPROFILE%/AppData");
  assert.equal(scrub("\"C:\\\\Users\\\\Pilot\\\\x\""), "\"%USERPROFILE%\\\\x\"");
  assert.equal(scrub("D:\\Documents and Settings\\Pilot\\x"), "%USERPROFILE%\\x");
  assert.equal(scrub("C:\\Users\\Public\\Documents"), "C:\\Users\\Public\\Documents");
  assert.equal(scrub("mail pilot.one+x@example.com now"), "mail <email> now");
  assert.equal(scrub("token ghp_" + "a".repeat(36)), "token <redacted>");
  assert.equal(scrub("github_pat_" + "A1_".repeat(10)), "<redacted>");
  assert.equal(scrub("Authorization: Bearer abcdefghijklmnop123"), "Authorization: Bearer <redacted>");
  assert.equal(scrub("password=hunter2;"), "password=<redacted>;");
  assert.equal(scrub("\\\\GAMINGPC\\share\\x"), "\\\\<pc>\\share\\x");
  assert.equal(scrub("https://discord.com/api/webhooks/123/abc"), "<redacted-webhook>");
  const deep = scrubReport(crash({ context: "C:\\Users\\Pilot\\x", exception: { type: "T", message: "for pilot@example.com", frames: [] } }));
  assert.equal(deep.context, "%USERPROFILE%\\x");
  assert.equal(deep.exception.message, "for <email>");
});

test("frames lose file paths, offsets and lambda numbers", () => {
  assert.equal(normalizeFrame("   at JoyPro.A.B() in D:\\src\\a.cs:line 12"), "JoyPro.A.B()");
  assert.equal(normalizeFrame("at JoyPro.A.<>c__DisplayClass12_0.<Run>b__3_1() + 0x1f"), "JoyPro.A.<>c__DisplayClass.<Run>b__()");
});

test("the same crash from two PCs has one fingerprint; another version or place another", async () => {
  const a = crash();
  const b = crash({ os: "Windows 10", created: "2026-12-06T00:00:00Z", devices: [], exception: { ...crash().exception, message: "other text", frames: crash().exception.frames.map((f) => f.replace("line 140", "line 141").replace("D:\\a", "E:\\b")) } });
  assert.equal(await fingerprint(a), await fingerprint(b));
  assert.notEqual(await fingerprint(a), await fingerprint(crash({ appVersion: "2.7.8" })));
  assert.notEqual(await fingerprint(a), await fingerprint(crash({ exception: { ...crash().exception, frames: ["at JoyPro.Other.Method()"] } })));
  assert.notEqual(await fingerprint(a), await fingerprint(crash({ exception: { ...crash().exception, type: "System.IO.IOException" } })));
  assert.match(await fingerprint(a), /^[0-9a-f]{16}$/);
});

test("a wrong detection is the same by VID:PID, name and pick (not by version)", async () => {
  const a = wrongDevice();
  const b = wrongDevice({ appVersion: "2.7.8", device: { ...wrongDevice().device, hidName: "  rudder   pedals {3c0d0000-0000-0000-0000-000000000011}", vidPid: "4098:bef1", guessedId: "x" } });
  assert.equal(await fingerprint(a), await fingerprint(b));
  assert.notEqual(await fingerprint(a), await fingerprint(wrongDevice({ device: { ...wrongDevice().device, pickedId: "vkb-t-rudder" } })));
  assert.equal(fingerprintSource(a), "wrong-detection|4098:BEF1|rudder pedals|winwing-orion-metal-rudder-pedals");
});

test("labels: auto-report, the kind and the version", () => {
  assert.deepEqual(labelsFor(crash()), ["auto-report", "crash", "v2.7.7"]);
  assert.deepEqual(labelsFor(wrongDevice({ appVersion: "v2.7.7+abc" })), ["auto-report", "wrong-detection", "v2.7.7"]);
  assert.deepEqual(labelsFor(crash({ appVersion: "dev build" })), ["auto-report", "crash"]);
});

test("title and body never ping anyone and keep code in fences", () => {
  const report = crash({ context: "@octocat fixes #12", exception: { type: "System.Exception", message: "x", text: "System.Exception: ```oops```\n   at JoyPro.A.B()", frames: ["at JoyPro.A.B()"] } });
  const title = titleFor(report);
  assert.match(title, /^Crash: Exception in JoyPro\.A\.B \[2\.7\.7\]$/);
  const body = bodyFor(report, "0123456789abcdef");
  assert.ok(!/@octocat/.test(body), "mention neutralized");
  assert.ok(!/#12/.test(body), "issue link neutralized");
  assert.ok(body.includes("````\nSystem.Exception: ```oops```"), "the fence is longer than the backticks inside");
  assert.ok(body.includes("fp:0123456789abcdef"));
  assert.ok(body.includes("4098:BE62"));
  assert.match(titleFor(wrongDevice()), /^Wrong device: Rudder Pedals \(4098:BEF1\) is WINWING Orion Metal Rudder Pedals \[2\.7\.7\]$/);
  assert.equal(neutralize("@a #1"), "@\u200ba #\u200b1");
  assert.equal(fence("a"), "```\na\n```");
});

test("duplicates comment on the first five, then every tenth", () => {
  assert.deepEqual([2, 3, 5, 6, 9, 10, 11, 20].map(shouldComment), [true, true, true, false, false, true, false, true]);
});
