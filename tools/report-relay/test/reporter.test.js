import { test } from "node:test";
import assert from "node:assert/strict";
import { handle } from "../src/worker.js";
import { ownerIdFor, commentFor, replyCommentFor, replyTextOf, DUPLICATE_MARKER } from "../src/logic.js";
import { crash } from "./fixtures.js";

// The reporter's side of the relay: POST /my-reports and /reply (the app's Reports page), and the issues a report gives
// to its reporter (KV "own:<ownerId>", the private repository's reporters/<ownerId>.json and threads/<issue>.json).
// GitHub and KV are fakes in memory; nothing goes to the network.

const SALT = "test-salt-0123456789";
const KEY_A = "a".repeat(64);
const KEY_B = "b".repeat(64);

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

// GitHub in memory: issues (state, lock, comments with author_association) of the public repository and the files
// (Contents API) of the private one. Records every call with its host and repository.
function fakeGitHub() {
  const issues = new Map();
  const files = new Map(); // path -> { text, sha }
  const calls = [];
  let next = 100;
  let commentId = 9000;
  let sha = 1;
  const fetch = async (url, init) => {
    const u = new URL(url);
    const body = typeof init.body === "string" ? JSON.parse(init.body) : null;
    calls.push({ method: init.method, path: u.pathname + u.search, body, auth: init.headers.authorization });
    const json = (status, data) => new Response(JSON.stringify(data), { status, headers: { "content-type": "application/json" } });
    let m;
    if ((m = u.pathname.match(/^\/repos\/[^/]+\/[^/]+\/contents\/(.+)$/))) {
      const path = decodeURIComponent(m[1]);
      if (init.method === "GET") {
        const file = files.get(path);
        return file ? json(200, { sha: file.sha, content: Buffer.from(file.text, "utf8").toString("base64").replace(/(.{60})/g, "$1\n") }) : json(404, {});
      }
      if (init.method === "PUT") {
        const file = files.get(path);
        if (file && body.sha !== file.sha) return json(409, { message: "sha does not match" });
        if (!file && body.sha) return json(422, {});
        files.set(path, { text: Buffer.from(body.content, "base64").toString("utf8"), sha: "s" + sha++ });
        return json(file ? 200 : 201, {});
      }
    }
    if (init.method === "POST" && /^\/repos\/[^/]+\/[^/]+\/issues$/.test(u.pathname)) {
      const number = next++;
      issues.set(number, { number, state: "open", state_reason: null, locked: false, title: body.title, body: body.body, labels: body.labels, created_at: "2026-12-10T10:00:00Z", updated_at: "2026-12-10T10:00:00Z", list: [] });
      return json(201, { number });
    }
    if ((m = u.pathname.match(/\/issues\/(\d+)\/comments$/))) {
      const issue = issues.get(+m[1]);
      if (!issue) return json(404, {});
      if (init.method === "POST") {
        const comment = { id: commentId++, body: body.body, author_association: "OWNER", created_at: "2026-12-11T09:00:00Z" };
        issue.list.push(comment);
        return json(201, comment);
      }
      return json(200, issue.list);
    }
    if (init.method === "GET" && (m = u.pathname.match(/\/issues\/(\d+)$/))) {
      const issue = issues.get(+m[1]);
      if (!issue) return json(404, { message: "Not Found" });
      const { list, ...rest } = issue;
      return json(200, { ...rest, comments: list.length, html_url: "https://github.com/someone/JoystickProfiler2/issues/" + issue.number });
    }
    if (init.method === "GET" && u.pathname === "/search/issues") return json(200, { items: [] });
    return json(404, {});
  };
  // A maintainer's (or anyone's) comment, as GitHub would add it.
  const addComment = (number, text, association = "OWNER") => {
    const comment = { id: commentId++, body: text, author_association: association, created_at: "2026-12-12T08:00:00Z" };
    issues.get(number).list.push(comment);
    return comment;
  };
  return { fetch, issues, files, calls, addComment };
}

function env(overrides = {}) {
  return {
    GITHUB_TOKEN: "issues-token",
    GITHUB_REPO: "someone/JoystickProfiler2",
    REPORTS_TOKEN: "files-token",
    REPORTS_REPO: "someone/JoystickProfiler2-private",
    REPORTER_SALT: SALT,
    REPORTS: new FakeKv(),
    ...overrides,
  };
}

function request(path, body, headers = {}) {
  const text = typeof body === "string" ? body : JSON.stringify(body);
  return new Request("https://relay.example.workers.dev" + path, {
    method: "POST",
    headers: { "content-type": "application/json", "x-joypro-report": "1", "cf-connecting-ip": "203.0.113.7", ...headers },
    body: text,
  });
}

const as = (key) => ({ "x-joypro-reporter": key });

function userReport(text = "The export to DCS hangs.") {
  return { schema: 1, kind: "user", appVersion: "2.7.8", created: "2026-12-07T10:00:00Z", description: text };
}

async function send(gh, e, report, key) {
  return (await (await handle(request("/report", report, key ? as(key) : {}), e, { fetch: gh.fetch })).json()).issue;
}

async function mine(gh, e, key) {
  const res = await handle(request("/my-reports", {}, as(key)), e, { fetch: gh.fetch });
  return { status: res.status, answer: await res.json() };
}

async function replyTo(gh, e, key, issue, text, extra = {}) {
  const res = await handle(request("/reply", { issue, text, appVersion: "2.7.9", ...extra }, as(key)), e, { fetch: gh.fetch });
  return { status: res.status, answer: await res.json() };
}

test("a report with the reporter's key gives its issue to him; KV and the private repository keep only the ownerId", async () => {
  const gh = fakeGitHub();
  const e = env();
  const issue = await send(gh, e, userReport(), KEY_A);
  const owner = await ownerIdFor(SALT, KEY_A);
  assert.deepEqual(JSON.parse(e.REPORTS.map.get("own:" + owner)).reports.map((r) => r.issue), [issue]);
  assert.deepEqual(JSON.parse(gh.files.get("reporters/" + owner + ".json").text).reports.map((r) => r.issue), [issue]);
  assert.deepEqual(JSON.parse(gh.files.get("threads/" + issue + ".json").text).owners, [owner]);
  // never the key, never public: the files go with the files token to the private repository only
  const everything = JSON.stringify([...e.REPORTS.map.entries()]) + JSON.stringify([...gh.files.entries()]) + JSON.stringify(gh.calls);
  assert.ok(!everything.includes(KEY_A));
  for (const call of gh.calls.filter((c) => c.path.includes("/contents/"))) {
    assert.equal(call.auth, "Bearer files-token");
    assert.match(call.path, /^\/repos\/someone\/JoystickProfiler2-private\//);
  }
  assert.ok(!gh.issues.get(issue).body.includes(owner));
  // without the key (an older JoyPro) the issue belongs to nobody
  await send(gh, e, userReport("other"));
  assert.equal(gh.files.size, 2);
});

test("a duplicate that only became a comment gives the open issue to its reporter too", async () => {
  const gh = fakeGitHub();
  const e = env();
  const first = await send(gh, e, crash(), KEY_A);
  const again = await send(gh, e, crash(), KEY_B);
  assert.equal(first, again);
  const ownerB = await ownerIdFor(SALT, KEY_B);
  assert.deepEqual(JSON.parse(e.REPORTS.map.get("own:" + ownerB)).reports.map((r) => r.issue), [first]);
  assert.equal(JSON.parse(gh.files.get("threads/" + first + ".json").text).owners.length, 2);
  // the relay's duplicate count carries its hidden mark and is no answer in the thread
  assert.ok(gh.issues.get(first).list[0].body.includes(DUPLICATE_MARKER));
  const { answer } = await mine(gh, e, KEY_B);
  assert.deepEqual(answer.reports[0].comments, []);
});

test("/my-reports: state, the maintainer's and the reporter's comments, deleted issues, the newest first", async () => {
  const gh = fakeGitHub();
  const e = env();
  const one = await send(gh, e, userReport("first"), KEY_A);
  const two = await send(gh, e, userReport("second"), KEY_A);
  const gone = await send(gh, e, userReport("third"), KEY_A);
  gh.addComment(one, "Thanks! Fixed in 2.7.9.<!-- note -->", "OWNER");
  gh.addComment(one, "Me too", "NONE");
  gh.issues.get(one).state = "closed";
  gh.issues.get(one).state_reason = "completed";
  gh.issues.delete(gone);
  assert.equal((await replyTo(gh, e, KEY_A, two, "More details: it hangs at 50 %.")).status, 201);

  const { status, answer } = await mine(gh, e, KEY_A);
  assert.equal(status, 200);
  assert.deepEqual(answer.reports.map((r) => r.issue), [gone, two, one]);
  const [deleted, open, closed] = answer.reports;
  assert.equal(deleted.state, "deleted");
  assert.equal(open.state, "open");
  assert.deepEqual(open.comments.map((c) => [c.who, c.text]), [["reporter", "More details: it hangs at 50 %."]]);
  assert.equal(closed.state, "closed");
  assert.equal(closed.stateReason, "completed");
  assert.deepEqual(closed.comments.map((c) => [c.who, c.text]), [["maintainer", "Thanks! Fixed in 2.7.9."], ["other", "Me too"]]);
  assert.match(closed.url, /\/issues\/100$/);
  assert.ok(closed.body.includes("first"));
  assert.ok(!closed.body.includes("<!--"));
  // another reporter sees none of it; a new reporter has an empty list
  assert.deepEqual((await mine(gh, e, KEY_B)).answer.reports, []);
});

test("/my-reports: another reporter's reply on a shared issue is 'other'", async () => {
  const gh = fakeGitHub();
  const e = env();
  const issue = await send(gh, e, crash(), KEY_A);
  await send(gh, e, crash(), KEY_B);
  assert.equal((await replyTo(gh, e, KEY_B, issue, "B here")).status, 201);
  const a = (await mine(gh, e, KEY_A)).answer.reports[0].comments.filter((c) => c.text === "B here");
  const b = (await mine(gh, e, KEY_B)).answer.reports[0].comments.filter((c) => c.text === "B here");
  assert.equal(a[0].who, "other");
  assert.equal(b[0].who, "reporter");
});

test("/reply: the comment's shape, scrubbed, in a code block that pings nobody", async () => {
  const gh = fakeGitHub();
  const e = env();
  const issue = await send(gh, e, userReport(), KEY_A);
  const { status, answer } = await replyTo(gh, e, KEY_A, issue, "Log is in C:\\Users\\Pilot\\Saved Games, ping @someone #12");
  assert.equal(status, 201);
  assert.equal(answer.comment.who, "reporter");
  assert.ok(!answer.comment.text.includes("Pilot"));
  const body = gh.issues.get(issue).list.at(-1).body;
  assert.match(body, /^\*\*Reply from the reporter\*\* \(sent from JoyPro 2\.7\.9\):\n\n```/);
  assert.match(body, /<!-- joypro-reporter-reply r:[0-9a-f]{16} -->$/);
  assert.ok(body.includes("%USERPROFILE%"));
  assert.ok(!body.includes("Pilot"));
  assert.ok(!body.includes(await ownerIdFor(SALT, KEY_A)));
  assert.ok(!body.includes(KEY_A));
});

test("/reply: only to the reporter's own thread (403), never to a deleted (410) or locked (423) one, 1 to 4000 characters", async () => {
  const gh = fakeGitHub();
  const e = env();
  const mineIssue = await send(gh, e, userReport("mine"), KEY_A);
  const theirs = await send(gh, e, userReport("theirs"), KEY_B);
  const nobodys = await send(gh, e, userReport("nobody's"));
  assert.equal((await replyTo(gh, e, KEY_A, theirs, "hi")).status, 403);
  assert.equal((await replyTo(gh, e, KEY_A, nobodys, "hi")).status, 403);
  assert.equal((await replyTo(gh, e, KEY_A, 9999, "hi")).status, 403);
  assert.equal((await replyTo(gh, e, KEY_A, mineIssue, "   ")).status, 400);
  assert.equal((await replyTo(gh, e, KEY_A, mineIssue, "x".repeat(4001))).status, 400);
  assert.equal((await replyTo(gh, e, KEY_A, "1", "hi")).status, 400);
  gh.issues.get(mineIssue).locked = true;
  assert.equal((await replyTo(gh, e, KEY_A, mineIssue, "hi")).status, 423);
  gh.issues.delete(mineIssue);
  assert.equal((await replyTo(gh, e, KEY_A, mineIssue, "hi")).status, 410);
  assert.equal(gh.issues.get(theirs).list.length, 0);
});

test("KV lost: the private repository's file still proves the thread is his (and seeds KV again); neither: 403", async () => {
  const gh = fakeGitHub();
  const first = env();
  const issue = await send(gh, first, userReport(), KEY_A);
  const owner = await ownerIdFor(SALT, KEY_A);

  // a new, empty KV: reporters/<ownerId>.json answers
  const fresh = env();
  assert.equal((await replyTo(gh, fresh, KEY_A, issue, "still here")).status, 201);
  assert.ok(fresh.REPORTS.map.has("own:" + owner));
  assert.deepEqual((await mine(gh, env(), KEY_A)).answer.reports.map((r) => r.issue), [issue]);

  // KV and the reporter's file lost: the thread's own file answers (and puts the issue back into his list)
  gh.files.delete("reporters/" + owner + ".json");
  const lost = env();
  assert.equal((await replyTo(gh, lost, KEY_A, issue, "and again")).status, 201);
  assert.deepEqual(JSON.parse(gh.files.get("reporters/" + owner + ".json").text).reports.map((r) => r.issue), [issue]);

  // nothing anywhere: not his
  gh.files.clear();
  const none = env();
  assert.equal((await replyTo(gh, none, KEY_A, issue, "who am I")).status, 403);
  assert.deepEqual((await mine(gh, none, KEY_A)).answer.reports, []);
});

test("no private repository set up: KV alone keeps the owner", async () => {
  const gh = fakeGitHub();
  const e = env({ REPORTS_TOKEN: undefined, REPORTS_REPO: undefined });
  const issue = await send(gh, e, userReport(), KEY_A);
  assert.equal(gh.files.size, 0);
  assert.equal((await replyTo(gh, e, KEY_A, issue, "hi")).status, 201);
});

test("the checks: JSON, the header, the key, set up, the size, the rate limits", async () => {
  const gh = fakeGitHub();
  const e = env({ REPLIES_PER_HOUR: "2", MY_REPORTS_PER_HOUR: "3" });
  const issue = await send(gh, e, userReport(), KEY_A);
  const calls = gh.calls.length;
  assert.equal((await handle(request("/my-reports", {}, { ...as(KEY_A), "content-type": "text/plain" }), e, { fetch: gh.fetch })).status, 415);
  assert.equal((await handle(request("/my-reports", {}, { ...as(KEY_A), "x-joypro-report": "" }), e, { fetch: gh.fetch })).status, 400);
  assert.equal((await handle(request("/my-reports", {}), e, { fetch: gh.fetch })).status, 400);
  assert.equal((await handle(request("/my-reports", {}, as("not-a-key")), e, { fetch: gh.fetch })).status, 400);
  assert.equal((await handle(request("/my-reports", "{x", as(KEY_A)), e, { fetch: gh.fetch })).status, 400);
  assert.equal((await handle(request("/reply", { issue, text: "y".repeat(40000) }, as(KEY_A)), e, { fetch: gh.fetch })).status, 413);
  assert.equal((await handle(request("/my-reports", {}, as(KEY_A)), env({ REPORTER_SALT: undefined }), { fetch: gh.fetch })).status, 503);
  assert.equal(gh.calls.length, calls, "nothing reached GitHub");

  const now = () => new Date("2026-12-12T10:20:00Z");
  for (let i = 0; i < 2; i++) assert.equal((await handle(request("/reply", { issue, text: "r" + i }, as(KEY_A)), e, { fetch: gh.fetch, now })).status, 201);
  const limited = await handle(request("/reply", { issue, text: "r3" }, as(KEY_A)), e, { fetch: gh.fetch, now });
  assert.equal(limited.status, 429);
  assert.equal(limited.headers.get("retry-after"), String(40 * 60));
  for (let i = 0; i < 3; i++) assert.equal((await handle(request("/my-reports", {}, as(KEY_A)), e, { fetch: gh.fetch, now })).status, 200);
  assert.equal((await handle(request("/my-reports", {}, as(KEY_A)), e, { fetch: gh.fetch, now })).status, 429);
  // the key is never a KV key
  assert.ok(![...e.REPORTS.map.keys()].some((k) => k.includes(KEY_A)));
});

test("/my-reports stops at its GitHub call budget: the rest come as 'unknown' (the app keeps its copy)", async () => {
  const gh = fakeGitHub();
  const e = env({ MY_REPORTS_SUBREQUESTS: "3" });
  const issues = [];
  for (let i = 0; i < 3; i++) issues.push(await send(gh, e, userReport("r" + i), KEY_A));
  gh.addComment(issues[2], "answer");
  const { answer } = await mine(gh, e, KEY_A);
  assert.deepEqual(answer.reports.map((r) => r.state), ["open", "open", "unknown"]);
  assert.equal(answer.reports[0].comments.length, 1);
  assert.equal(answer.reports[2].comments, undefined);
});

test("comment helpers: who wrote it, the reply's own text", () => {
  const reply = replyCommentFor("line 1\n```inner```", "2.7.9", "0123456789abcdef");
  assert.equal(replyTextOf(reply), "line 1\n```inner```");
  assert.equal(commentFor({ id: 1, body: reply, author_association: "OWNER" }, "0123456789abcdef").who, "reporter");
  assert.equal(commentFor({ id: 1, body: reply, author_association: "OWNER" }, "fedcba9876543210").who, "other");
  assert.equal(commentFor({ id: 2, body: "Seen again (3 reports so far): JoyPro 2.7.7", author_association: "OWNER" }, "x"), null);
  assert.equal(commentFor({ id: 3, body: "Fixed.", author_association: "COLLABORATOR" }, "x").who, "maintainer");
  assert.equal(commentFor({ id: 4, body: "+1", author_association: "CONTRIBUTOR" }, "x").who, "other");
});
