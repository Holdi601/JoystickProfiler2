// JoyPro report relay (Cloudflare Worker): JoyPro posts a problem report here; the relay checks it, limits how many
// come in, finds duplicates and turns it into a GitHub issue of the repository (or a comment on the open one). The app
// holds no token: GITHUB_TOKEN is a Worker secret (wrangler secret put GITHUB_TOKEN). Setup: SETUP.md.
//
// env:
//   GITHUB_TOKEN     secret: fine-grained token, Issues read/write on the one repository
//   GITHUB_REPO      "owner/name" (wrangler.toml [vars])
//   REPORTS          KV namespace: rate limits and fingerprint -> issue number
//   PER_IP_PER_HOUR  reports one address may send per hour (default 6)
//   PER_DAY          reports the relay passes on per day, all addresses together (default 150)
//   REPORTS_TOKEN    secret: fine-grained token, Contents read/write on REPORTS_REPO (unset: POST /report-file is 503)
//   REPORTS_REPO     "owner/name" of the PRIVATE repository the report zips go to (wrangler.toml [vars])
//   REPORTS_RELEASE  tag of the draft release whose assets are the zips (default "problem-reports"; never published)
//   FILES_PER_IP_PER_HOUR / FILES_PER_DAY  limits of the zips (default 3 / 40)
//   REPORTER_SALT    secret: a long random string (wrangler secret put REPORTER_SALT); unset: /my-reports and /reply are
//                    503 and no report is given to its reporter
//   MY_REPORTS_PER_HOUR / MY_REPORTS_PER_IP_PER_HOUR   /my-reports per reporter / per address (default 30 / 60)
//   REPLIES_PER_HOUR / REPLIES_PER_IP_PER_HOUR         /reply per reporter / per address (default 10 / 20)
//   MY_REPORTS_SUBREQUESTS  GitHub calls one /my-reports may make (default 40; a Worker on the free plan may make 50)
//
// Endpoints (POST only, header x-joypro-report: 1):
//   /report       JSON of the schema (src/logic.js) -> a public issue (or a comment on the open one)
//   /report-file  a problem report's zip (Reports page > Send report, at most 50 MB) -> an asset of the
//                 draft release in the private repository; answers { ok, id }. The public issue (kind "user",
//                 reportFile: id) only names the id, never a link.
//   /my-reports   {} -> { ok, reports: [ { issue, title, url, body, state, stateReason, createdAt, updatedAt, locked,
//                 comments: [ { id, at, who, text } ] } ] }: the issues of this reporter (the Reports page of the app)
//   /reply        { issue, text, appVersion } -> { ok, comment }: the reporter's reply as a comment on his issue
//
// The reporter (header x-joypro-reporter: the app's key, 64 hex; only over HTTPS): never stored or logged as it is. The
// relay keeps ownerId = SHA-256(REPORTER_SALT + ":" + key) -> [ { issue, title, created } ] in KV ("own:<ownerId>") and
// in the private repository (REPORTS_REPO, reporters/<ownerId>.json), and the other way round threads/<issue>.json ->
// { owners: [ownerId] }, so a lost KV or one lost file loses nothing. A report sent with the header (also a duplicate
// that only became a comment) gives its issue to that owner. Only the owner of a thread sees it in /my-reports and may
// /reply to it (no entry anywhere: an empty list, 403). The public issues show neither the key nor the ownerId.

import {
  MAX_BODY_BYTES,
  MAX_FILE_BYTES,
  isZip,
  newReportFileId,
  validate,
  scrubReport,
  fingerprint,
  labelsFor,
  titleFor,
  bodyFor,
  duplicateCommentFor,
  shouldComment,
  sha256Hex,
  hourKey,
  dayKey,
  REPORTER_KEY,
  MAX_REPLY_CHARS,
  MAX_REPLY_BODY_BYTES,
  MAX_MY_REPORTS,
  MAX_MY_COMMENTS,
  ownerIdFor,
  replyTagFor,
  replyCommentFor,
  commentFor,
  mergeOwned,
  stripHidden,
  clip,
  scrub,
} from "./logic.js";

const JSON_HEADERS = { "content-type": "application/json; charset=utf-8", "cache-control": "no-store" };

export function reply(status, body, extra = {}) {
  return new Response(JSON.stringify(body), { status, headers: { ...JSON_HEADERS, ...extra } });
}

function intVar(value, fallback) {
  const n = parseInt(value ?? "", 10);
  return Number.isFinite(n) && n > 0 ? n : fallback;
}

// ---- GitHub ----

export class GitHub {
  constructor(token, repo, fetchImpl = fetch) {
    this.token = token;
    this.repo = repo;
    // (a plain function, never a method: the Workers runtime refuses `fetch` called with another `this`,
    // "Illegal invocation")
    this.fetch = (url, init) => fetchImpl(url, init);
  }

  async call(method, path, body, raw = null) {
    // raw: { url, type, bytes } for an upload (uploads.github.com, the bytes as they are)
    const response = await this.fetch(raw ? raw.url : "https://api.github.com" + path, {
      method,
      headers: {
        authorization: "Bearer " + this.token,
        accept: "application/vnd.github+json",
        "x-github-api-version": "2022-11-28",
        "user-agent": "joypro-report-relay",
        ...(raw ? { "content-type": raw.type } : body ? { "content-type": "application/json" } : {}),
      },
      body: raw ? raw.bytes : body ? JSON.stringify(body) : undefined,
    });
    let data = null;
    try {
      data = await response.json();
    } catch {
      data = null;
    }
    return { status: response.status, ok: response.ok, data };
  }

  createIssue(title, body, labels) {
    return this.call("POST", "/repos/" + this.repo + "/issues", { title, body, labels });
  }

  comment(number, body) {
    return this.call("POST", "/repos/" + this.repo + "/issues/" + number + "/comments", { body });
  }

  issue(number) {
    return this.call("GET", "/repos/" + this.repo + "/issues/" + number);
  }

  // The first MAX_MY_COMMENTS comments of an issue, oldest first.
  comments(number) {
    return this.call("GET", "/repos/" + this.repo + "/issues/" + number + "/comments?per_page=" + MAX_MY_COMMENTS);
  }

  // ---- a file of the private repository (the reporters' lists): { exists, sha, text } ----

  async readFile(path) {
    const result = await this.call("GET", "/repos/" + this.repo + "/contents/" + path);
    if (result.status === 404) return { exists: false };
    if (!result.ok || !result.data || typeof result.data.content !== "string") return { error: result.status };
    return { exists: true, sha: result.data.sha, text: fromBase64(result.data.content) };
  }

  writeFile(path, text, sha, message) {
    return this.call("PUT", "/repos/" + this.repo + "/contents/" + path, { message, content: toBase64(text), ...(sha ? { sha } : {}) });
  }

  // ---- the private repository's draft release that keeps the report zips ----

  // The draft release with this tag (drafts are not found by tag: the list, newest first, a few pages).
  async findDraftRelease(tag) {
    for (let page = 1; page <= 5; page++) {
      const result = await this.call("GET", "/repos/" + this.repo + "/releases?per_page=100&page=" + page);
      if (!result.ok || !Array.isArray(result.data)) return { error: result.status };
      const hit = result.data.find((r) => r && r.tag_name === tag);
      if (hit) return { id: hit.id, draft: hit.draft === true };
      if (result.data.length < 100) return { id: null };
    }
    return { id: null };
  }

  createDraftRelease(tag) {
    return this.call("POST", "/repos/" + this.repo + "/releases", {
      tag_name: tag,
      name: "Problem report files (private, never publish)",
      body: "JoyPro problem report zips sent from the Reports page (one asset per report, named after its id). Keep this release a draft.",
      draft: true,
      prerelease: true,
    });
  }

  uploadAsset(releaseId, name, bytes) {
    const url = "https://uploads.github.com/repos/" + this.repo + "/releases/" + releaseId + "/assets?name=" + encodeURIComponent(name);
    return this.call("POST", null, null, { url, type: "application/zip", bytes });
  }

  labelAsset(assetId, label) {
    return this.call("PATCH", "/repos/" + this.repo + "/releases/assets/" + assetId, { label });
  }

  // The open auto-report issue with this fingerprint in its body (when KV has lost it or not seen it yet).
  async findOpen(fp) {
    const q = encodeURIComponent("repo:" + this.repo + " is:issue is:open label:auto-report " + fp);
    const result = await this.call("GET", "/search/issues?q=" + q + "&per_page=5");
    if (!result.ok || !result.data || !Array.isArray(result.data.items)) return null;
    const hit = result.data.items.find((item) => typeof item.body === "string" && item.body.includes("fp:" + fp));
    return hit ? hit.number : null;
  }
}

// ---- rate limits (KV; counters are approximate, which is enough for a relay of problem reports) ----

async function bump(kv, key, ttl) {
  const now = parseInt((await kv.get(key)) ?? "0", 10) || 0;
  await kv.put(key, String(now + 1), { expirationTtl: ttl });
  return now + 1;
}

async function count(kv, key) {
  return parseInt((await kv.get(key)) ?? "0", 10) || 0;
}

// { limited, retryAfter }: an address hashed (never stored as it is) with the day, so it cannot be traced back.
// scope "file": the zips have limits of their own (FILES_PER_IP_PER_HOUR, FILES_PER_DAY).
export async function rateLimit(env, ip, now = new Date(), scope = "report") {
  const kv = env.REPORTS;
  const files = scope === "file";
  const perIp = files ? intVar(env.FILES_PER_IP_PER_HOUR, 3) : intVar(env.PER_IP_PER_HOUR, 6);
  const perDay = files ? intVar(env.FILES_PER_DAY, 40) : intVar(env.PER_DAY, 150);
  const prefix = files ? "rl:file:" : "rl:";
  const ipKey = prefix + "ip:" + (await sha256Hex(dayKey(now) + "|" + (ip || "unknown"))).slice(0, 24) + ":" + hourKey(now);
  const dayCountKey = prefix + "day:" + dayKey(now);
  if ((await count(kv, dayCountKey)) >= perDay) return { limited: true, retryAfter: secondsToNextDay(now), scope: "day" };
  if ((await count(kv, ipKey)) >= perIp) return { limited: true, retryAfter: 3600 - (now.getUTCMinutes() * 60 + now.getUTCSeconds()), scope: "ip" };
  await bump(kv, ipKey, 2 * 3600);
  await bump(kv, dayCountKey, 2 * 86400);
  return { limited: false };
}

// /my-reports and /reply: per reporter and per address and hour ({ limited, retryAfter }).
export async function reporterLimit(env, scope, owner, ip, now = new Date()) {
  const kv = env.REPORTS;
  const replies = scope === "reply";
  const perOwner = replies ? intVar(env.REPLIES_PER_HOUR, 10) : intVar(env.MY_REPORTS_PER_HOUR, 30);
  const perIp = replies ? intVar(env.REPLIES_PER_IP_PER_HOUR, 20) : intVar(env.MY_REPORTS_PER_IP_PER_HOUR, 60);
  const hour = hourKey(now);
  const ownerKey = "rl:" + scope + ":own:" + owner.slice(0, 24) + ":" + hour;
  const ipKey = "rl:" + scope + ":ip:" + (await sha256Hex(dayKey(now) + "|" + (ip || "unknown"))).slice(0, 24) + ":" + hour;
  if ((await count(kv, ownerKey)) >= perOwner || (await count(kv, ipKey)) >= perIp) {
    return { limited: true, retryAfter: 3600 - (now.getUTCMinutes() * 60 + now.getUTCSeconds()) };
  }
  await bump(kv, ownerKey, 2 * 3600);
  await bump(kv, ipKey, 2 * 3600);
  return { limited: false };
}

function secondsToNextDay(now) {
  const next = Date.UTC(now.getUTCFullYear(), now.getUTCMonth(), now.getUTCDate() + 1);
  return Math.max(60, Math.ceil((next - now.getTime()) / 1000));
}

// ---- the report ----

// Creates the issue or counts a duplicate: { status, body }.
export async function handleReport(report, env, github, deps = {}) {
  const kv = env.REPORTS;
  const clean = scrubReport(report);
  if (clean.kind === "user") return handleUserReport(clean, env, github, deps);
  const fp = await fingerprint(clean);
  const known = await kv.get("fp:" + fp, { type: "json" });
  let number = known && Number.isInteger(known.issue) ? known.issue : null;
  let seen = known && Number.isInteger(known.count) ? known.count : 1;

  let knownTitle = "";
  if (number !== null) {
    const issue = await github.issue(number);
    if (issue.ok && issue.data && typeof issue.data.title === "string") knownTitle = issue.data.title;
    // A closed issue: the problem was fixed (or not one); a new report of the same version is counted there, a later
    // version has another fingerprint anyway.
    // A deleted or moved issue: a new one.
    if (!issue.ok && (issue.status === 404 || issue.status === 410)) number = null;
  }
  if (number === null) number = await github.findOpen(fp);

  if (number !== null) {
    seen += 1;
    await kv.put("fp:" + fp, JSON.stringify({ issue: number, count: seen }), { expirationTtl: 180 * 86400 });
    if (shouldComment(seen)) await github.comment(number, duplicateCommentFor(clean, seen));
    return { status: 200, body: { ok: true, issue: number, duplicate: true, count: seen }, title: knownTitle || titleFor(clean) };
  }

  const created = await github.createIssue(titleFor(clean), bodyFor(clean, fp), labelsFor(clean));
  if (!created.ok || !created.data || !Number.isInteger(created.data.number)) {
    return { status: 502, body: { ok: false, error: "GitHub did not take the report (" + created.status + ")" } };
  }
  await kv.put("fp:" + fp, JSON.stringify({ issue: created.data.number, count: 1 }), { expirationTtl: 180 * 86400 });
  return { status: 201, body: { ok: true, issue: created.data.number, duplicate: false, count: 1 }, title: titleFor(clean) };
}

// A user's report (Reports page > Send report): always a new issue (no duplicates: every user report is
// its own). Its zip is named by id only when this relay took it (KV "file:<id>"); the issue never links to it.
async function handleUserReport(clean, env, github, deps) {
  const kv = env.REPORTS;
  let file = null;
  if (clean.reportFile) {
    file = await kv.get("file:" + clean.reportFile, { type: "json" });
    if (!file || file.issue) {
      // unknown, expired or already used: the issue does not claim a file
      file = null;
      clean.reportFile = undefined;
    }
  }
  const fp = (await sha256Hex("user|" + (clean.reportFile || "") + "|" + (clean.created || "") + "|" + (clean.description || ""))).slice(0, 16);
  const created = await github.createIssue(titleFor(clean), bodyFor(clean, fp), labelsFor(clean));
  if (!created.ok || !created.data || !Number.isInteger(created.data.number)) {
    return { status: 502, body: { ok: false, error: "GitHub did not take the report (" + created.status + ")" } };
  }
  const number = created.data.number;
  if (file) {
    await kv.put("file:" + clean.reportFile, JSON.stringify({ ...file, issue: number }), { expirationTtl: 2 * 86400 });
    // The asset's label names the issue (in the private repository; a failure changes nothing for the user).
    if (deps.files && Number.isInteger(file.asset)) {
      try {
        await deps.files.labelAsset(file.asset, "issue #" + number);
      } catch (error) {
        console.error("label error:", String(error));
      }
    }
  }
  return { status: 201, body: { ok: true, issue: number, duplicate: false, count: 1, file: file ? clean.reportFile : null }, title: titleFor(clean) };
}

// The draft release's id (KV caches it); made when it is missing.
async function reportsRelease(env, files, fresh = false) {
  const tag = env.REPORTS_RELEASE || "problem-reports";
  const key = "reports:release:" + env.REPORTS_REPO + ":" + tag;
  if (!fresh) {
    const cached = parseInt((await env.REPORTS.get(key)) ?? "", 10);
    if (Number.isInteger(cached) && cached > 0) return cached;
  }
  const found = await files.findDraftRelease(tag);
  if (found.error) return null;
  let id = found.id;
  if (id === null) {
    const made = await files.createDraftRelease(tag);
    if (!made.ok || !made.data || !Number.isInteger(made.data.id)) return null;
    id = made.data.id;
  }
  await env.REPORTS.put(key, String(id), { expirationTtl: 30 * 86400 });
  return id;
}

// POST /report-file: the zip (application/zip, at most MAX_FILE_BYTES) -> an asset "<id>.zip" of the draft release of
// the private REPORTS_REPO. { ok, id } (201). Not set up (no REPORTS_TOKEN / REPORTS_REPO): 503, nothing kept.
export async function handleFile(request, env, deps = {}) {
  const type = (request.headers.get("content-type") || "").toLowerCase();
  if (!type.startsWith("application/zip") && !type.startsWith("application/octet-stream")) return reply(415, { ok: false, error: "zip only" });
  if (request.headers.get("x-joypro-report") !== "1") return reply(400, { ok: false, error: "not a JoyPro report" });
  const declared = parseInt(request.headers.get("content-length") || "0", 10);
  if (declared > MAX_FILE_BYTES) return reply(413, { ok: false, error: "too large" });
  if (!env.REPORTS_TOKEN || !env.REPORTS_REPO || !env.REPORTS) return reply(503, { ok: false, error: "uploads not set up" });

  const bytes = new Uint8Array(await request.arrayBuffer());
  if (bytes.byteLength > MAX_FILE_BYTES) return reply(413, { ok: false, error: "too large" });
  if (!isZip(bytes)) return reply(400, { ok: false, error: "not a zip" });

  const ip = request.headers.get("cf-connecting-ip") || "";
  const now = deps.now ? deps.now() : new Date();
  const limit = await rateLimit(env, ip, now, "file");
  if (limit.limited) return reply(429, { ok: false, error: "too many reports, later please" }, { "retry-after": String(limit.retryAfter) });

  const files = deps.files || new GitHub(env.REPORTS_TOKEN, env.REPORTS_REPO, deps.fetch || fetch);
  try {
    let release = await reportsRelease(env, files);
    if (release === null) return reply(502, { ok: false, error: "the report store did not answer" });
    for (let attempt = 0; attempt < 3; attempt++) {
      const id = deps.newId ? deps.newId() : newReportFileId(now);
      const uploaded = await files.uploadAsset(release, id + ".zip", bytes);
      if (uploaded.ok && uploaded.data && Number.isInteger(uploaded.data.id)) {
        await env.REPORTS.put("file:" + id, JSON.stringify({ asset: uploaded.data.id, size: bytes.byteLength }), { expirationTtl: 2 * 86400 });
        return reply(201, { ok: true, id, size: bytes.byteLength });
      }
      if (uploaded.status === 404) {
        // the release was deleted: find or make it again
        release = await reportsRelease(env, files, true);
        if (release === null) break;
      } else if (uploaded.status !== 422) {
        break; // 422: the name is taken, another id
      }
    }
    return reply(502, { ok: false, error: "the report store did not take the file" });
  } catch (error) {
    console.error("relay file error:", error && error.stack ? error.stack : String(error));
    return reply(502, { ok: false, error: "relay error" });
  }
}

export async function handle(request, env, deps = {}) {
  if (request.method !== "POST") return reply(405, { ok: false, error: "POST only" }, { allow: "POST" });
  const url = new URL(request.url);
  if (url.pathname === "/report-file") return handleFile(request, env, deps);
  if (url.pathname === "/my-reports") return handleMyReports(request, env, deps);
  if (url.pathname === "/reply") return handleReply(request, env, deps);
  if (url.pathname !== "/" && url.pathname !== "/report") return reply(404, { ok: false, error: "not found" });
  const type = (request.headers.get("content-type") || "").toLowerCase();
  if (!type.startsWith("application/json")) return reply(415, { ok: false, error: "JSON only" });
  if (request.headers.get("x-joypro-report") !== "1") return reply(400, { ok: false, error: "not a JoyPro report" });
  const declared = parseInt(request.headers.get("content-length") || "0", 10);
  if (declared > MAX_BODY_BYTES) return reply(413, { ok: false, error: "too large" });
  if (!env.GITHUB_TOKEN || !env.GITHUB_REPO || !env.REPORTS) return reply(503, { ok: false, error: "relay not set up" });

  // Read at most the limit (a missing or wrong content-length does not get around it).
  const buffer = await request.arrayBuffer();
  if (buffer.byteLength > MAX_BODY_BYTES) return reply(413, { ok: false, error: "too large" });
  let report;
  try {
    report = JSON.parse(new TextDecoder("utf-8", { fatal: true }).decode(buffer));
  } catch {
    return reply(400, { ok: false, error: "not valid JSON" });
  }
  const checked = validate(report);
  if (!checked.ok) return reply(400, { ok: false, error: "does not fit the schema", details: checked.errors });

  const ip = request.headers.get("cf-connecting-ip") || "";
  const limit = await rateLimit(env, ip, deps.now ? deps.now() : new Date());
  if (limit.limited) return reply(429, { ok: false, error: "too many reports, later please" }, { "retry-after": String(limit.retryAfter) });

  const github = deps.github || new GitHub(env.GITHUB_TOKEN, env.GITHUB_REPO, deps.fetch || fetch);
  try {
    const files = deps.files || (env.REPORTS_TOKEN && env.REPORTS_REPO ? new GitHub(env.REPORTS_TOKEN, env.REPORTS_REPO, deps.fetch || fetch) : null);
    const result = await handleReport(checked.report, env, github, { files });
    if (result.status < 300 && Number.isInteger(result.body.issue)) {
      // The reporter gets the issue (a failure here never fails the report: it is made already).
      try {
        await giveToReporter(request, env, { ...deps, files }, result.body.issue, result.title, deps.now ? deps.now() : new Date());
      } catch (error) {
        console.error("owner error:", String(error));
      }
    }
    return reply(result.status, result.body);
  } catch (error) {
    // (for `wrangler tail`; the reply stays plain)
    console.error("relay error:", error && error.stack ? error.stack : String(error));
    return reply(502, { ok: false, error: "relay error" });
  }
}

// ---- the reporter's issues (KV and the private repository) ----

// The reporter's ownerId from the header (null: no or no valid key, or REPORTER_SALT not set).
async function ownerOf(request, env) {
  const key = (request.headers.get("x-joypro-reporter") || "").trim().toLowerCase();
  if (!env.REPORTER_SALT || !REPORTER_KEY.test(key)) return null;
  return ownerIdFor(env.REPORTER_SALT, key);
}

function ownerFile(owner) {
  return "reporters/" + owner + ".json";
}

// The store of the reporters' lists in the private repository (null: REPORTS_TOKEN / REPORTS_REPO not set: KV only).
function ownerStore(env, deps) {
  if (deps.files) return deps.files;
  return env.REPORTS_TOKEN && env.REPORTS_REPO ? new GitHub(env.REPORTS_TOKEN, env.REPORTS_REPO, deps.fetch || fetch) : null;
}

function parseOwned(text) {
  try {
    const data = JSON.parse(text);
    return data && Array.isArray(data.reports) ? data.reports : [];
  } catch {
    return [];
  }
}

// The owner's issues: KV, else the private repository's file (then KV again).
export async function loadOwned(env, owner, deps = {}) {
  const cached = await env.REPORTS.get("own:" + owner, { type: "json" });
  if (cached && Array.isArray(cached.reports)) return mergeOwned(cached.reports);
  const store = ownerStore(env, deps);
  if (!store) return [];
  const file = await store.readFile(ownerFile(owner));
  const reports = file.exists ? mergeOwned(parseOwned(file.text)) : [];
  // (an empty answer is not kept: a file put back into the repository counts at once)
  if (reports.length > 0) await env.REPORTS.put("own:" + owner, JSON.stringify({ reports }));
  return reports;
}

// Adds an issue to the owner's list in KV and in the private repository (create or update with its sha; a write that
// came in between is merged once more), and the owner to the issue's own file threads/<issue>.json (the other
// direction: a lost reporters file still knows whose thread it is).
async function giveToReporter(request, env, deps, issue, title, now) {
  const owner = await ownerOf(request, env);
  if (owner) await recordOwnership(env, deps, owner, issue, title, now);
}

async function recordOwnership(env, deps, owner, issue, title, now) {
  const entry = { issue, title: String(title || "").slice(0, 200), created: now.toISOString() };
  const cached = await env.REPORTS.get("own:" + owner, { type: "json" });
  let reports = mergeOwned(cached && cached.reports, [entry]);
  const store = ownerStore(env, deps);
  if (store) {
    reports = await updateRepoJson(store, ownerFile(owner), "Reporter " + owner.slice(0, 12) + ": issue #" + issue,
      (text) => ({ reports: mergeOwned(reports, text === null ? [] : parseOwned(text)) }), reports, (data) => data.reports);
    await updateRepoJson(store, threadFile(issue), "Thread #" + issue,
      (text) => ({ issue, owners: [...new Set([...(text === null ? [] : parseOwners(text)), owner])] }), null, () => null);
  }
  await env.REPORTS.put("own:" + owner, JSON.stringify({ reports }));
}

// Reads a JSON file of the private repository, changes it and writes it back (two tries when another write came in
// between). Returns pick(the written data), or fallback when the store did not answer.
async function updateRepoJson(store, path, message, change, fallback, pick) {
  for (let attempt = 0; attempt < 2; attempt++) {
    const file = await store.readFile(path);
    if (file.error) return fallback;
    const data = change(file.exists ? file.text : null);
    const written = await store.writeFile(path, JSON.stringify(data, null, 1) + "\n", file.exists ? file.sha : undefined, message);
    if (written.ok || (written.status !== 409 && written.status !== 422)) return pick(data);
  }
  return fallback;
}

function threadFile(issue) {
  return "threads/" + issue + ".json";
}

function parseOwners(text) {
  try {
    const data = JSON.parse(text);
    return data && Array.isArray(data.owners) ? data.owners.filter((o) => typeof o === "string") : [];
  } catch {
    return [];
  }
}

// Is this the owner's thread? His list (KV, else reporters/<ownerId>.json), else the thread's own file
// (threads/<issue>.json): a hit there puts the issue back into his list. Nothing found: not his.
export async function ownsIssue(env, owner, issue, deps = {}, now = new Date()) {
  const owned = await loadOwned(env, owner, deps);
  if (owned.some((e) => e.issue === issue)) return true;
  const store = ownerStore(env, deps);
  if (!store) return false;
  const file = await store.readFile(threadFile(issue));
  if (!file.exists || !parseOwners(file.text).includes(owner)) return false;
  await recordOwnership(env, deps, owner, issue, "", now);
  return true;
}

// What /my-reports and /reply check first: JSON, the header, the size, set up, the reporter's key, the rate limit.
// { response } to answer at once, else { owner, text, now }.
async function reporterRequest(request, env, deps, scope) {
  const type = (request.headers.get("content-type") || "").toLowerCase();
  if (!type.startsWith("application/json")) return { response: reply(415, { ok: false, error: "JSON only" }) };
  if (request.headers.get("x-joypro-report") !== "1") return { response: reply(400, { ok: false, error: "not a JoyPro request" }) };
  const declared = parseInt(request.headers.get("content-length") || "0", 10);
  if (declared > MAX_REPLY_BODY_BYTES) return { response: reply(413, { ok: false, error: "too large" }) };
  if (!env.GITHUB_TOKEN || !env.GITHUB_REPO || !env.REPORTS || !env.REPORTER_SALT) return { response: reply(503, { ok: false, error: "reporter features not set up" }) };
  const owner = await ownerOf(request, env);
  if (!owner) return { response: reply(400, { ok: false, error: "no reporter id" }) };
  const buffer = await request.arrayBuffer();
  if (buffer.byteLength > MAX_REPLY_BODY_BYTES) return { response: reply(413, { ok: false, error: "too large" }) };
  let body;
  try {
    body = JSON.parse(new TextDecoder("utf-8", { fatal: true }).decode(buffer) || "{}");
  } catch {
    return { response: reply(400, { ok: false, error: "not valid JSON" }) };
  }
  if (!body || typeof body !== "object" || Array.isArray(body)) return { response: reply(400, { ok: false, error: "not an object" }) };
  return { owner, body, now: deps.now ? deps.now() : new Date() };
}

function limited(limit) {
  return reply(429, { ok: false, error: "too many requests, later please" }, { "retry-after": String(limit.retryAfter) });
}

// One issue for /my-reports ({ issue, state: "unknown" } when it could not be read: the app keeps what it knew).
function reportOf(entry, data, comments, repo) {
  return {
    issue: entry.issue,
    title: typeof data.title === "string" ? data.title : entry.title,
    url: typeof data.html_url === "string" ? data.html_url : "https://github.com/" + repo + "/issues/" + entry.issue,
    body: clip(stripHidden(data.body), 20000),
    state: data.state === "closed" ? "closed" : "open",
    stateReason: typeof data.state_reason === "string" ? data.state_reason : null,
    createdAt: data.created_at || entry.created || null,
    updatedAt: data.updated_at || null,
    locked: data.locked === true,
    ...(comments ? { comments } : {}),
  };
}

// POST /my-reports {}: the newest MAX_MY_REPORTS issues of this reporter with their state and comments. GitHub calls
// stop at MY_REPORTS_SUBREQUESTS (a Worker's limit); the issues after that come as state "unknown" without comments
// (the app keeps its copy). A deleted or moved-away issue (404 / 410): state "deleted". The relay's own duplicate
// counts are left out of the comments (they are no answer to the reporter).
export async function handleMyReports(request, env, deps = {}) {
  const pre = await reporterRequest(request, env, deps, "mine");
  if (pre.response) return pre.response;
  const { owner, now } = pre;
  const limit = await reporterLimit(env, "mine", owner, request.headers.get("cf-connecting-ip") || "", now);
  if (limit.limited) return limited(limit);
  const github = deps.github || new GitHub(env.GITHUB_TOKEN, env.GITHUB_REPO, deps.fetch || fetch);
  try {
    const owned = (await loadOwned(env, owner, deps)).slice(0, MAX_MY_REPORTS);
    let budget = intVar(env.MY_REPORTS_SUBREQUESTS, 40);
    const reports = [];
    for (const entry of owned) {
      const unknown = { issue: entry.issue, title: entry.title, url: "https://github.com/" + env.GITHUB_REPO + "/issues/" + entry.issue, state: "unknown", createdAt: entry.created || null };
      if (budget < 1) {
        reports.push(unknown);
        continue;
      }
      budget--;
      const issue = await github.issue(entry.issue);
      if (issue.status === 404 || issue.status === 410) {
        reports.push({ ...unknown, state: "deleted", comments: [] });
        continue;
      }
      if (!issue.ok || !issue.data) {
        reports.push(unknown);
        continue;
      }
      let comments = (issue.data.comments | 0) > 0 ? null : [];
      if (comments === null && budget >= 1) {
        budget--;
        const listed = await github.comments(entry.issue);
        if (listed.ok && Array.isArray(listed.data)) {
          const tag = await replyTagFor(env.REPORTER_SALT, owner, entry.issue);
          comments = listed.data.slice(0, MAX_MY_COMMENTS).map((c) => commentFor(c, tag)).filter((c) => c !== null);
        }
      }
      reports.push(reportOf(entry, issue.data, comments, env.GITHUB_REPO));
    }
    return reply(200, { ok: true, reports });
  } catch (error) {
    console.error("my-reports error:", error && error.stack ? error.stack : String(error));
    return reply(502, { ok: false, error: "relay error" });
  }
}

// POST /reply { issue, text, appVersion }: the reporter's reply as a comment on his own issue: "**Reply from the
// reporter** (sent from JoyPro <version>):", the text (scrubbed like the reports) in a code block and the hidden mark.
// Not his issue: 403. Deleted: 410. Locked: 423. Text: 1 to MAX_REPLY_CHARS characters.
export async function handleReply(request, env, deps = {}) {
  const pre = await reporterRequest(request, env, deps, "reply");
  if (pre.response) return pre.response;
  const { owner, body, now } = pre;
  const issueNumber = body.issue;
  const text = typeof body.text === "string" ? body.text.replace(/\r\n/g, "\n").trim() : "";
  if (!Number.isInteger(issueNumber) || issueNumber <= 0) return reply(400, { ok: false, error: "no issue" });
  if (text.length === 0 || text.length > MAX_REPLY_CHARS) return reply(400, { ok: false, error: "the text must have 1 to " + MAX_REPLY_CHARS + " characters" });
  const limit = await reporterLimit(env, "reply", owner, request.headers.get("cf-connecting-ip") || "", now);
  if (limit.limited) return limited(limit);
  const github = deps.github || new GitHub(env.GITHUB_TOKEN, env.GITHUB_REPO, deps.fetch || fetch);
  try {
    if (!(await ownsIssue(env, owner, issueNumber, deps, now))) return reply(403, { ok: false, error: "not your report" });
    const issue = await github.issue(issueNumber);
    if (issue.status === 404 || issue.status === 410) return reply(410, { ok: false, error: "the issue is gone" });
    if (!issue.ok || !issue.data) return reply(502, { ok: false, error: "GitHub did not answer (" + issue.status + ")" });
    if (issue.data.locked === true) return reply(423, { ok: false, error: "the issue is locked" });
    const clean = scrub(text);
    const tag = await replyTagFor(env.REPORTER_SALT, owner, issueNumber);
    const posted = await github.comment(issueNumber, replyCommentFor(clean, body.appVersion, tag));
    if (!posted.ok || !posted.data) return reply(502, { ok: false, error: "GitHub did not take the reply (" + posted.status + ")" });
    return reply(201, {
      ok: true,
      comment: { id: Number.isInteger(posted.data.id) ? posted.data.id : 0, at: posted.data.created_at || now.toISOString(), who: "reporter", text: clean },
    });
  } catch (error) {
    console.error("reply error:", error && error.stack ? error.stack : String(error));
    return reply(502, { ok: false, error: "relay error" });
  }
}

// Base64 of UTF-8 text and back (the Contents API; GitHub's base64 has line breaks).
function toBase64(text) {
  const bytes = new TextEncoder().encode(text);
  let binary = "";
  for (const b of bytes) binary += String.fromCharCode(b);
  return btoa(binary);
}

function fromBase64(text) {
  const binary = atob(String(text).replace(/\s+/g, ""));
  const bytes = new Uint8Array(binary.length);
  for (let i = 0; i < binary.length; i++) bytes[i] = binary.charCodeAt(i);
  return new TextDecoder("utf-8").decode(bytes);
}

export default {
  fetch(request, env) {
    return handle(request, env);
  },
};
