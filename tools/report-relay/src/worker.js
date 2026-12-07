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

import {
  MAX_BODY_BYTES,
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

  async call(method, path, body) {
    const response = await this.fetch("https://api.github.com" + path, {
      method,
      headers: {
        authorization: "Bearer " + this.token,
        accept: "application/vnd.github+json",
        "x-github-api-version": "2022-11-28",
        "user-agent": "joypro-report-relay",
        ...(body ? { "content-type": "application/json" } : {}),
      },
      body: body ? JSON.stringify(body) : undefined,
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
export async function rateLimit(env, ip, now = new Date()) {
  const kv = env.REPORTS;
  const perIp = intVar(env.PER_IP_PER_HOUR, 6);
  const perDay = intVar(env.PER_DAY, 150);
  const ipKey = "rl:ip:" + (await sha256Hex(dayKey(now) + "|" + (ip || "unknown"))).slice(0, 24) + ":" + hourKey(now);
  const dayCountKey = "rl:day:" + dayKey(now);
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
export async function handleReport(report, env, github) {
  const kv = env.REPORTS;
  const clean = scrubReport(report);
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

export async function handle(request, env, deps = {}) {
  if (request.method !== "POST") return reply(405, { ok: false, error: "POST only" }, { allow: "POST" });
  const url = new URL(request.url);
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
    const result = await handleReport(checked.report, env, github);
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
