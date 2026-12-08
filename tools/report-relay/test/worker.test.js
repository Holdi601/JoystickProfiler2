import { test } from "node:test";
import assert from "node:assert/strict";
import { handle, GitHub } from "../src/worker.js";
import { MAX_FILE_BYTES } from "../src/logic.js";
import { crash, wrongDevice } from "./fixtures.js";

// KV as Cloudflare offers it (get with type json, put with a TTL), in memory.
class FakeKv {
  constructor() {
    this.map = new Map();
  }
  async get(key, options) {
    const value = this.map.has(key) ? this.map.get(key) : null;
    if (value !== null && options && options.type === "json") return JSON.parse(value);
    return value;
  }
  async put(key, value) {
    this.map.set(key, value);
  }
}

// GitHub's REST API, in memory: issues with state, comments, search by body. Records every call.
function fakeGitHub() {
  const issues = new Map();
  const releases = [];
  const calls = [];
  let next = 100;
  let nextId = 5000;
  const fetch = async (url, init) => {
    const u = new URL(url);
    const body = typeof init.body === "string" ? JSON.parse(init.body) : init.body ?? null;
    calls.push({ method: init.method, host: u.host, path: u.pathname + u.search, body, auth: init.headers.authorization, type: init.headers["content-type"] });
    const json = (status, data) => new Response(JSON.stringify(data), { status, headers: { "content-type": "application/json" } });
    let m;
    if (u.host === "uploads.github.com" && init.method === "POST" && (m = u.pathname.match(/^\/repos\/[^/]+\/[^/]+\/releases\/(\d+)\/assets$/))) {
      const release = releases.find((r) => r.id === +m[1]);
      if (!release) return json(404, {});
      const name = u.searchParams.get("name");
      if (release.assets.some((a) => a.name === name)) return json(422, { message: "already_exists" });
      const asset = { id: nextId++, name, label: null, bytes: body };
      release.assets.push(asset);
      return json(201, { id: asset.id, name, browser_download_url: "https://github.com/x/y/releases/download/" + name });
    }
    if (init.method === "GET" && /^\/repos\/[^/]+\/[^/]+\/releases$/.test(u.pathname)) {
      return json(200, releases.map((r) => ({ id: r.id, tag_name: r.tag_name, draft: r.draft })));
    }
    if (init.method === "POST" && /^\/repos\/[^/]+\/[^/]+\/releases$/.test(u.pathname)) {
      const release = { id: nextId++, tag_name: body.tag_name, draft: body.draft, assets: [] };
      releases.push(release);
      return json(201, { id: release.id });
    }
    if (init.method === "PATCH" && (m = u.pathname.match(/\/releases\/assets\/(\d+)$/))) {
      const asset = releases.flatMap((r) => r.assets).find((a) => a.id === +m[1]);
      if (!asset) return json(404, {});
      asset.label = body.label;
      return json(200, { id: asset.id });
    }
    if (init.method === "POST" && /^\/repos\/[^/]+\/[^/]+\/issues$/.test(u.pathname)) {
      const number = next++;
      issues.set(number, { number, state: "open", title: body.title, body: body.body, labels: body.labels, comments: [] });
      return json(201, { number });
    }
    if (init.method === "POST" && (m = u.pathname.match(/\/issues\/(\d+)\/comments$/))) {
      const issue = issues.get(+m[1]);
      if (!issue) return json(404, {});
      issue.comments.push(body.body);
      return json(201, { id: 1 });
    }
    if (init.method === "GET" && (m = u.pathname.match(/\/issues\/(\d+)$/))) {
      const issue = issues.get(+m[1]);
      return issue ? json(200, issue) : json(404, { message: "Not Found" });
    }
    if (init.method === "GET" && u.pathname === "/search/issues") {
      const q = u.searchParams.get("q");
      const fp = q.split(" ").pop();
      const items = [...issues.values()].filter((i) => i.state === "open" && i.body.includes(fp));
      return json(200, { items });
    }
    return json(404, {});
  };
  return { fetch, issues, releases, calls };
}

// A small zip (a local file header, then padding) and the upload request.
function zipBytes(size = 200) {
  const bytes = new Uint8Array(size);
  bytes.set([0x50, 0x4b, 0x03, 0x04]);
  return bytes;
}

function upload(bytes, headers = {}) {
  return new Request("https://relay.example.workers.dev/report-file", {
    method: "POST",
    headers: { "content-type": "application/zip", "x-joypro-report": "1", "cf-connecting-ip": "203.0.113.7", ...headers },
    body: bytes,
  });
}

function fileEnv(overrides = {}) {
  return env({ REPORTS_TOKEN: "files-token", REPORTS_REPO: "someone/JoystickProfiler2-private", ...overrides });
}

function userReport(overrides = {}) {
  return { schema: 1, kind: "user", appVersion: "2.7.8", os: "Windows 11", created: "2026-12-07T10:00:00Z", description: "The export to DCS hangs.\nSecond line", ...overrides };
}

function env(overrides = {}) {
  return { GITHUB_TOKEN: "test-token", GITHUB_REPO: "someone/JoystickProfiler2", REPORTS: new FakeKv(), PER_IP_PER_HOUR: "6", PER_DAY: "150", ...overrides };
}

function post(body, headers = {}, method = "POST") {
  const text = typeof body === "string" ? body : JSON.stringify(body);
  return new Request("https://relay.example.workers.dev/report", {
    method,
    headers: { "content-type": "application/json", "x-joypro-report": "1", "cf-connecting-ip": "203.0.113.7", ...headers },
    body: method === "GET" ? undefined : text,
  });
}

test("a new crash becomes an issue with labels; the answer has the issue number", async () => {
  const gh = fakeGitHub();
  const e = env();
  const res = await handle(post(crash()), e, { fetch: gh.fetch });
  assert.equal(res.status, 201);
  const answer = await res.json();
  assert.deepEqual(answer, { ok: true, issue: 100, duplicate: false, count: 1 });
  const issue = gh.issues.get(100);
  assert.deepEqual(issue.labels, ["auto-report", "crash", "v2.7.7"]);
  assert.match(issue.title, /^Crash: NullReferenceException in JoyPro\.Gui\.ViewModels\.MainWindowViewModel\.LoadDeviceCardsAsync \[2\.7\.7\]$/);
  assert.equal(gh.calls.find((c) => c.method === "POST").auth, "Bearer test-token");
});

test("the same problem again: a comment on the open issue, no second issue", async () => {
  const gh = fakeGitHub();
  const e = env();
  await handle(post(crash()), e, { fetch: gh.fetch });
  const res = await handle(post(crash({ os: "Windows 10", created: "2026-12-07T00:00:00Z" }), { "cf-connecting-ip": "198.51.100.1" }), e, { fetch: gh.fetch });
  assert.equal(res.status, 200);
  assert.deepEqual(await res.json(), { ok: true, issue: 100, duplicate: true, count: 2 });
  assert.equal(gh.issues.size, 1);
  assert.equal(gh.issues.get(100).comments.length, 1);
  assert.match(gh.issues.get(100).comments[0], /^Seen again \(2 reports so far\)/);
});

test("a duplicate is found through the issue's fingerprint when KV forgot it", async () => {
  const gh = fakeGitHub();
  const first = env();
  await handle(post(wrongDevice()), first, { fetch: gh.fetch });
  const fresh = env(); // a new KV: nothing known
  const res = await handle(post(wrongDevice()), fresh, { fetch: gh.fetch });
  assert.deepEqual(await res.json(), { ok: true, issue: 100, duplicate: true, count: 2 });
  assert.equal(gh.issues.size, 1);
});

test("a deleted issue: the next report opens a new one", async () => {
  const gh = fakeGitHub();
  const e = env();
  await handle(post(crash()), e, { fetch: gh.fetch });
  gh.issues.delete(100);
  const res = await handle(post(crash()), e, { fetch: gh.fetch });
  assert.equal((await res.json()).issue, 101);
});

test("personal data never reaches GitHub", async () => {
  const gh = fakeGitHub();
  const report = crash({
    context: "C:\\Users\\Pilot\\Documents\\JoyPro2",
    files: ["C:\\Users\\Pilot\\Saved Games\\DCS\\Config\\options.lua"],
    log: "sent by pilot@example.com with token=abc123secret",
  });
  await handle(post(report), env(), { fetch: gh.fetch });
  const sent = JSON.stringify(gh.calls.map((c) => c.body));
  assert.ok(!sent.includes("Pilot"), sent);
  assert.ok(!sent.includes("pilot@example.com"));
  assert.ok(!sent.includes("abc123secret"));
  assert.ok(sent.includes("%USERPROFILE%"));
});

test("only POST JSON of the schema within 64 KB gets in", async () => {
  const gh = fakeGitHub();
  const e = env();
  assert.equal((await handle(post("", {}, "GET"), e, { fetch: gh.fetch })).status, 405);
  assert.equal((await handle(post(crash(), { "content-type": "text/plain" }), e, { fetch: gh.fetch })).status, 415);
  assert.equal((await handle(post(crash(), { "x-joypro-report": "" }), e, { fetch: gh.fetch })).status, 400);
  assert.equal((await handle(post("{not json"), e, { fetch: gh.fetch })).status, 400);
  const bad = await handle(post(crash({ kind: "spam" })), e, { fetch: gh.fetch });
  assert.equal(bad.status, 400);
  assert.ok((await bad.json()).details.length > 0);
  const big = crash({ log: "x".repeat(12000), fileContents: Array.from({ length: 6 }, (_, i) => ({ name: "f" + i, text: "y".repeat(12000) })) });
  assert.equal((await handle(post(big), e, { fetch: gh.fetch })).status, 413);
  assert.equal((await handle(post(crash(), { "content-length": "999999" }), e, { fetch: gh.fetch })).status, 413);
  const path = new Request("https://relay.example.workers.dev/other", { method: "POST", headers: { "content-type": "application/json", "x-joypro-report": "1" }, body: "{}" });
  assert.equal((await handle(path, e, { fetch: gh.fetch })).status, 404);
  assert.equal(gh.calls.length, 0, "nothing reached GitHub");
});

test("not set up: 503, nothing sent", async () => {
  const gh = fakeGitHub();
  const res = await handle(post(crash()), env({ GITHUB_TOKEN: undefined }), { fetch: gh.fetch });
  assert.equal(res.status, 503);
  assert.equal(gh.calls.length, 0);
});

test("one address: at most PER_IP_PER_HOUR reports an hour", async () => {
  const gh = fakeGitHub();
  const e = env({ PER_IP_PER_HOUR: "3" });
  const now = () => new Date("2026-12-05T10:15:00Z");
  for (let i = 0; i < 3; i++) assert.notEqual((await handle(post(crash({ appVersion: "2.7." + i })), e, { fetch: gh.fetch, now })).status, 429);
  const limited = await handle(post(crash()), e, { fetch: gh.fetch, now });
  assert.equal(limited.status, 429);
  assert.equal(limited.headers.get("retry-after"), String(45 * 60));
  // another address still gets in
  assert.notEqual((await handle(post(crash(), { "cf-connecting-ip": "198.51.100.9" }), e, { fetch: gh.fetch, now })).status, 429);
  // the next hour again
  assert.notEqual((await handle(post(crash()), e, { fetch: gh.fetch, now: () => new Date("2026-12-05T11:01:00Z") })).status, 429);
  // the address is never stored as it is
  assert.ok(![...e.REPORTS.map.keys()].some((k) => k.includes("203.0.113.7")));
});

test("all addresses together: at most PER_DAY reports a day", async () => {
  const gh = fakeGitHub();
  const e = env({ PER_DAY: "2" });
  const now = () => new Date("2026-12-05T23:00:00Z");
  await handle(post(crash(), { "cf-connecting-ip": "198.51.100.1" }), e, { fetch: gh.fetch, now });
  await handle(post(crash(), { "cf-connecting-ip": "198.51.100.2" }), e, { fetch: gh.fetch, now });
  const limited = await handle(post(crash(), { "cf-connecting-ip": "198.51.100.3" }), e, { fetch: gh.fetch, now });
  assert.equal(limited.status, 429);
  assert.equal(limited.headers.get("retry-after"), "3600");
});

test("GitHub refuses: 502 and the app keeps the report", async () => {
  const e = env();
  const fetch = async () => new Response(JSON.stringify({ message: "Bad credentials" }), { status: 401 });
  const res = await handle(post(crash()), e, { fetch });
  assert.equal(res.status, 502);
  assert.equal((await res.json()).ok, false);
});

test("GitHub calls fetch as a plain function (the Workers runtime refuses another `this`)", async () => {
  // Like the runtime's fetch: called as a method of another object it throws "Illegal invocation".
  const seen = [];
  const strictFetch = function (url, init) {
    if (this !== undefined && this !== globalThis) throw new TypeError("Illegal invocation");
    seen.push([url, init.method]);
    return Promise.resolve(new Response(JSON.stringify([]), { status: 200 }));
  };
  const github = new GitHub("t", "owner/repo", strictFetch);
  const result = await github.call("GET", "/repos/owner/repo/issues");
  assert.equal(result.status, 200);
  assert.deepEqual(seen, [["https://api.github.com/repos/owner/repo/issues", "GET"]]);
});

test("a report zip goes to a draft release of the private repository; the answer is its id", async () => {
  const gh = fakeGitHub();
  const e = fileEnv();
  const res = await handle(upload(zipBytes()), e, { fetch: gh.fetch, now: () => new Date("2026-12-07T10:00:00Z") });
  assert.equal(res.status, 201);
  const answer = await res.json();
  assert.match(answer.id, /^r-20261207-[0-9a-f]{12}$/);
  assert.equal(gh.releases.length, 1);
  assert.equal(gh.releases[0].tag_name, "problem-reports");
  assert.equal(gh.releases[0].draft, true);
  assert.equal(gh.releases[0].assets[0].name, answer.id + ".zip");
  assert.equal(gh.releases[0].assets[0].bytes.length, 200);
  // the files token, never the issues token; only the private repository
  for (const call of gh.calls) {
    assert.equal(call.auth, "Bearer files-token");
    assert.match(call.path, /^\/repos\/someone\/JoystickProfiler2-private\//);
  }
  assert.equal(gh.calls.find((c) => c.host === "uploads.github.com").type, "application/zip");
  // the next zip reuses the release (KV keeps its id)
  const again = await handle(upload(zipBytes()), e, { fetch: gh.fetch });
  assert.equal(again.status, 201);
  assert.equal(gh.releases.length, 1);
  assert.equal(gh.releases[0].assets.length, 2);
});

test("the issue of a user report names the file id, never a link; the asset gets the issue number", async () => {
  const gh = fakeGitHub();
  const e = fileEnv();
  const { id } = await (await handle(upload(zipBytes()), e, { fetch: gh.fetch })).json();
  const res = await handle(post(userReport({ reportFile: id })), e, { fetch: gh.fetch });
  assert.equal(res.status, 201);
  const answer = await res.json();
  assert.equal(answer.issue, 100);
  assert.equal(answer.file, id);
  const issue = gh.issues.get(100);
  assert.deepEqual(issue.labels, ["auto-report", "user-report", "v2.7.8"]);
  assert.equal(issue.title, "Problem: The export to DCS hangs. [2.7.8]");
  assert.ok(issue.body.includes("Report file received (id `" + id + "`), kept private."));
  assert.ok(issue.body.includes("The export to DCS hangs."));
  assert.ok(!/https?:\/\//.test(issue.body), issue.body);
  assert.ok(!issue.body.includes("JoystickProfiler2-private"));
  assert.ok(!issue.body.includes("releases"));
  assert.equal(gh.releases[0].assets[0].label, "issue #100");
  // a second user report with the same text is its own issue (no duplicates for user reports)
  await handle(post(userReport()), e, { fetch: gh.fetch });
  assert.equal(gh.issues.size, 2);
});

test("a user report naming an unknown or used file claims no file", async () => {
  const gh = fakeGitHub();
  const e = fileEnv();
  const { id } = await (await handle(upload(zipBytes()), e, { fetch: gh.fetch })).json();
  await handle(post(userReport({ reportFile: id })), e, { fetch: gh.fetch });
  await handle(post(userReport({ reportFile: id })), e, { fetch: gh.fetch });
  await handle(post(userReport({ reportFile: "r-20261207-0123456789ab" })), e, { fetch: gh.fetch });
  assert.ok(gh.issues.get(101).body.includes("No report file."));
  assert.ok(gh.issues.get(102).body.includes("No report file."));
  assert.equal((await handle(post(userReport({ reportFile: "../x" })), e, { fetch: gh.fetch })).status, 400);
  assert.equal((await handle(post(userReport({ description: " ", reportFile: undefined })), e, { fetch: gh.fetch })).status, 400);
});

test("uploads not set up: 503 and nothing kept; the issues still work", async () => {
  const gh = fakeGitHub();
  const e = env();
  const res = await handle(upload(zipBytes()), e, { fetch: gh.fetch });
  assert.equal(res.status, 503);
  assert.equal((await res.json()).error, "uploads not set up");
  assert.equal(gh.calls.length, 0);
  assert.equal((await handle(post(userReport()), e, { fetch: gh.fetch })).status, 201);
});

test("only a zip within 50 MB with the header gets in", async () => {
  const gh = fakeGitHub();
  const e = fileEnv();
  assert.equal((await handle(upload(zipBytes(), { "content-type": "application/json" }), e, { fetch: gh.fetch })).status, 415);
  assert.equal((await handle(upload(zipBytes(), { "x-joypro-report": "" }), e, { fetch: gh.fetch })).status, 400);
  const notZip = new TextEncoder().encode("MZ this is an exe".padEnd(100, "x"));
  assert.equal((await handle(upload(notZip), e, { fetch: gh.fetch })).status, 400);
  assert.equal((await handle(upload(zipBytes(10)), e, { fetch: gh.fetch })).status, 400);
  assert.equal((await handle(upload(zipBytes(), { "content-length": String(MAX_FILE_BYTES + 1) }), e, { fetch: gh.fetch })).status, 413);
  assert.equal((await handle(upload(zipBytes(MAX_FILE_BYTES + 1)), e, { fetch: gh.fetch })).status, 413);
  assert.equal(gh.calls.length, 0, "nothing reached GitHub");
});

test("zips have their own rate limit per address", async () => {
  const gh = fakeGitHub();
  const e = fileEnv({ FILES_PER_IP_PER_HOUR: "2" });
  const now = () => new Date("2026-12-07T10:30:00Z");
  assert.equal((await handle(upload(zipBytes()), e, { fetch: gh.fetch, now })).status, 201);
  assert.equal((await handle(upload(zipBytes()), e, { fetch: gh.fetch, now })).status, 201);
  const limited = await handle(upload(zipBytes()), e, { fetch: gh.fetch, now });
  assert.equal(limited.status, 429);
  assert.equal(limited.headers.get("retry-after"), String(30 * 60));
  // the issue limit is a separate one
  assert.equal((await handle(post(userReport()), e, { fetch: gh.fetch, now })).status, 201);
});

test("a deleted release is made again; a taken name gets another id; GitHub refusing is 502", async () => {
  const gh = fakeGitHub();
  const e = fileEnv();
  await handle(upload(zipBytes()), e, { fetch: gh.fetch });
  gh.releases.length = 0;
  const ids = ["r-20261207-aaaaaaaaaaaa", "r-20261207-aaaaaaaaaaaa", "r-20261207-aaaaaaaaaaaa", "r-20261207-bbbbbbbbbbbb"];
  const first = await handle(upload(zipBytes()), e, { fetch: gh.fetch, newId: () => ids.shift() });
  assert.equal(first.status, 201);
  assert.equal(gh.releases.length, 1);
  const second = await handle(upload(zipBytes()), e, { fetch: gh.fetch, newId: () => ids.shift() });
  assert.equal((await second.json()).id, "r-20261207-bbbbbbbbbbbb");
  const refused = async () => new Response(JSON.stringify({ message: "Bad credentials" }), { status: 401 });
  assert.equal((await handle(upload(zipBytes()), fileEnv(), { fetch: refused })).status, 502);
});
