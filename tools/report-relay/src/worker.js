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
//
// Endpoints (POST only, header x-joypro-report: 1):
//   /report       JSON of the schema (src/logic.js) -> a public issue (or a comment on the open one)
//   /report-file  a problem report's zip (Settings > Report a problem > Send report, at most 50 MB) -> an asset of the
//                 draft release in the private repository; answers { ok, id }. The public issue (kind "user",
//                 reportFile: id) only names the id, never a link.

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
      body: "JoyPro problem report zips sent from Settings > Report a problem (one asset per report, named after its id). Keep this release a draft.",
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

  if (number !== null) {
    const issue = await github.issue(number);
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
    return { status: 200, body: { ok: true, issue: number, duplicate: true, count: seen } };
  }

  const created = await github.createIssue(titleFor(clean), bodyFor(clean, fp), labelsFor(clean));
  if (!created.ok || !created.data || !Number.isInteger(created.data.number)) {
    return { status: 502, body: { ok: false, error: "GitHub did not take the report (" + created.status + ")" } };
  }
  await kv.put("fp:" + fp, JSON.stringify({ issue: created.data.number, count: 1 }), { expirationTtl: 180 * 86400 });
  return { status: 201, body: { ok: true, issue: created.data.number, duplicate: false, count: 1 } };
}

// A user's report (Settings > Report a problem > Send report): always a new issue (no duplicates: every user report is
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
  return { status: 201, body: { ok: true, issue: number, duplicate: false, count: 1, file: file ? clean.reportFile : null } };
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
    return reply(result.status, result.body);
  } catch (error) {
    // (for `wrangler tail`; the reply stays plain)
    console.error("relay error:", error && error.stack ? error.stack : String(error));
    return reply(502, { ok: false, error: "relay error" });
  }
}

export default {
  fetch(request, env) {
    return handle(request, env);
  },
};
