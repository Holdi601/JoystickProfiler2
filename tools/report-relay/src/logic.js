// JoyPro report relay: the pure logic (no Cloudflare, no network), tested with node:test (test/logic.test.js).
// The schema of a report, its validation, the scrubbing of personal data, the fingerprint that finds duplicates and
// the issue's title, body and labels.

export const MAX_BODY_BYTES = 64 * 1024;
// A problem report's zip (Reports page > Send report): POST /report-file, kept in a PRIVATE repository.
export const MAX_FILE_BYTES = 50 * 1024 * 1024;
export const SCHEMA_VERSION = 1;
// "user": a report the user wrote and sent from the Reports page (with its zip, kept private).
export const KINDS = ["crash", "error", "wrong-detection", "user"];
// The id of a report file: "r-<yyyymmdd>-<12 hex>" (the Worker makes it; also the release asset's name with ".zip").
export const REPORT_FILE_ID = /^r-\d{8}-[0-9a-f]{12}$/;

// The fixed schema: every field with its type and limit. Anything else is rejected.
const STR = (max, required = false) => ({ type: "string", max, required });
const INT = (min, max) => ({ type: "int", min, max });
const ARR = (of, maxItems) => ({ type: "array", of, maxItems });
const OBJ = (fields, required = false) => ({ type: "object", fields, required });

const DEVICE = OBJ({
  vidPid: STR(20),
  hidName: STR(200),
  axes: INT(0, 64),
  buttons: INT(0, 256),
  hats: INT(0, 8),
  axisNames: ARR(STR(40), 16),
  guessedId: STR(120),
  guessedName: STR(200),
  pickedId: STR(120),
  pickedName: STR(200),
  where: STR(60),
});

export const SCHEMA = OBJ({
  schema: INT(1, 1),
  kind: STR(20, true),
  appVersion: STR(40, true),
  os: STR(200),
  dotnet: STR(40),
  language: STR(20),
  created: STR(40),
  context: STR(300),
  exception: OBJ({
    type: STR(200, true),
    message: STR(2000),
    frames: ARR(STR(400), 40),
    text: STR(16000),
  }),
  problem: OBJ({
    kind: STR(40, true),
    folder: STR(400),
    detail: STR(400),
  }),
  device: DEVICE,
  devices: ARR(OBJ({ name: STR(200), vidPid: STR(20), model: STR(200) }), 40),
  files: ARR(STR(400), 100),
  fileContents: ARR(OBJ({ name: STR(400, true), text: STR(12000) }), 10),
  log: STR(12000),
  description: STR(8000),
  reportFile: STR(40),
}, true);

function check(value, rule, path, errors) {
  if (value === undefined || value === null) {
    if (rule.required) errors.push(path + " is missing");
    return;
  }
  switch (rule.type) {
    case "string":
      if (typeof value !== "string") errors.push(path + " is not a string");
      else if (value.length > rule.max) errors.push(path + " is longer than " + rule.max);
      else if (rule.required && value.trim().length === 0) errors.push(path + " is empty");
      return;
    case "int":
      if (!Number.isInteger(value) || value < rule.min || value > rule.max) errors.push(path + " is not a whole number from " + rule.min + " to " + rule.max);
      return;
    case "array":
      if (!Array.isArray(value)) errors.push(path + " is not a list");
      else if (value.length > rule.maxItems) errors.push(path + " has more than " + rule.maxItems + " items");
      else value.forEach((item, i) => check(item, rule.of, path + "[" + i + "]", errors));
      return;
    case "object":
      if (typeof value !== "object" || Array.isArray(value)) {
        errors.push(path + " is not an object");
        return;
      }
      for (const key of Object.keys(value)) {
        if (!Object.prototype.hasOwnProperty.call(rule.fields, key)) errors.push(path + "." + key + " is not allowed");
      }
      for (const [key, sub] of Object.entries(rule.fields)) check(value[key], sub, path + "." + key, errors);
      return;
    default:
      errors.push(path + ": unknown rule");
  }
}

// { ok, errors, report }: the parsed report when it fits the schema and its kind has what the kind needs.
export function validate(report) {
  const errors = [];
  check(report, SCHEMA, "report", errors);
  if (errors.length === 0) {
    if (!KINDS.includes(report.kind)) errors.push("report.kind is not one of " + KINDS.join(", "));
    else if (report.kind === "crash" && !report.exception) errors.push("a crash needs report.exception");
    else if (report.kind === "error" && !report.exception && !report.problem) errors.push("an error needs report.exception or report.problem");
    else if (report.kind === "wrong-detection" && (!report.device || !report.device.vidPid || !report.device.pickedId)) errors.push("a wrong detection needs report.device with vidPid and pickedId");
    else if (report.kind === "user" && !(report.description && report.description.trim()) && !report.reportFile) errors.push("a user report needs report.description or report.reportFile");
    if (report.reportFile !== undefined && report.reportFile !== null && !REPORT_FILE_ID.test(report.reportFile)) errors.push("report.reportFile is not a report file id");
    if (report.schema !== undefined && report.schema !== SCHEMA_VERSION) errors.push("unknown schema " + report.schema);
  }
  return { ok: errors.length === 0, errors: errors.slice(0, 10), report: errors.length === 0 ? report : null };
}

// Personal data out of every text: the user folder (C:\Users\<name> -> %USERPROFILE%, also with / or \\), e-mail
// addresses, tokens and passwords. The app scrubs before it sends; this is the second pass.
const SCRUBBERS = [
  // Windows user folders, also JSON-escaped (\\) and with forward slashes; "Public" and "Default" stay.
  [/[A-Za-z]:(?:\\\\|\\|\/)(?:Users|Documents and Settings)(?:\\\\|\\|\/)(?!Public\b|Default\b|%)[^\\/:*?"<>|\r\n\t]+/gi, "%USERPROFILE%"],
  // Unix-like home folders (Wine, a mapped drive in a log)
  [/\/(?:home|Users)\/[^/\s"'<>]+/g, "/home/<user>"],
  // UNC paths name the PC
  [/\\\\[A-Za-z0-9._-]+\\/g, "\\\\<pc>\\"],
  [/[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)*\.[A-Za-z]{2,}/g, "<email>"],
  // GitHub, Slack, OpenAI-like, AWS, JWT
  [/\b(?:gh[pousr]_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,}|xox[abpr]-[A-Za-z0-9-]{10,}|sk-[A-Za-z0-9_-]{20,}|AKIA[A-Z0-9]{16})\b/g, "<redacted>"],
  [/\beyJ[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{5,}/g, "<redacted>"],
  [/\b(Bearer|Basic)\s+[A-Za-z0-9._~+/=-]{12,}/gi, "$1 <redacted>"],
  [/\b(password|passwd|pwd|secret|token|api[_-]?key|access[_-]?key|auth)(\s*[:=]\s*)("?)[^\s"';,&]+/gi, "$1$2$3<redacted>"],
  // webhook addresses carry their secret in the path
  [/https?:\/\/(?:discord(?:app)?\.com\/api\/webhooks|hooks\.slack\.com)\/\S+/gi, "<redacted-webhook>"],
];

export function scrub(text) {
  if (typeof text !== "string" || text.length === 0) return text;
  let out = text;
  for (const [pattern, replacement] of SCRUBBERS) out = out.replace(pattern, replacement);
  return out;
}

// Every string of the report scrubbed (a deep copy).
export function scrubReport(value) {
  if (typeof value === "string") return scrub(value);
  if (Array.isArray(value)) return value.map(scrubReport);
  if (value && typeof value === "object") {
    const out = {};
    for (const [key, sub] of Object.entries(value)) out[key] = scrubReport(sub);
    return out;
  }
  return value;
}

// A stack frame without what changes from build to build or PC to PC: " in <file>:line N", IL offsets, lambda numbers.
export function normalizeFrame(frame) {
  return String(frame || "")
    .replace(/^\s*at\s+/, "")
    .replace(/\s+in\s+.*$/, "")
    .replace(/\s*\+\s*0x[0-9a-f]+/gi, "")
    .replace(/<>c__DisplayClass\d+_\d+/g, "<>c__DisplayClass")
    .replace(/b__\d+_\d+/g, "b__")
    .replace(/d__\d+/g, "d__")
    .trim();
}

export function topFrames(exception, count = 5) {
  const frames = (exception && Array.isArray(exception.frames) ? exception.frames : []).map(normalizeFrame).filter((f) => f.length > 0);
  // JoyPro's own frames first: the framework's frames are the same for many different bugs.
  const own = frames.filter((f) => /^JoyPro\./.test(f));
  return (own.length > 0 ? own : frames).slice(0, count);
}

export function normalizeName(name) {
  return String(name || "").replace(/\{[0-9a-f-]{36}\}/gi, "").replace(/\s+/g, " ").trim().toLowerCase();
}

export function versionOf(report) {
  return String(report.appVersion || "").trim().replace(/^v/i, "").replace(/\+.*$/, "");
}

// What makes two reports the same problem:
//   crash / error:   kind + exception type + top frames (JoyPro's own first) + version (+ the write problem's kind)
//   wrong-detection: VID:PID + HID name + the model the user picked
export function fingerprintSource(report) {
  if (report.kind === "wrong-detection") {
    const d = report.device || {};
    return ["wrong-detection", String(d.vidPid || "").toUpperCase(), normalizeName(d.hidName), String(d.pickedId || "").toLowerCase()].join("|");
  }
  const ex = report.exception || {};
  const parts = [report.kind, String(ex.type || "").trim()];
  if (report.problem) parts.push(String(report.problem.kind || "").trim());
  parts.push(...topFrames(ex));
  parts.push(versionOf(report));
  return parts.join("|");
}

export async function sha256Hex(text) {
  const data = new TextEncoder().encode(text);
  const digest = await crypto.subtle.digest("SHA-256", data);
  return [...new Uint8Array(digest)].map((b) => b.toString(16).padStart(2, "0")).join("");
}

export async function fingerprint(report) {
  return (await sha256Hex(fingerprintSource(report))).slice(0, 16);
}

// Labels: auto-report, the kind (a user's report: user-report), the version ("v2.7.7").
export function labelsFor(report) {
  const labels = ["auto-report", report.kind === "user" ? "user-report" : report.kind];
  const version = versionOf(report);
  if (/^\d+(\.\d+){1,3}$/.test(version)) labels.push("v" + version);
  return labels;
}

// Text a user sent never pings anyone or links issues: "@name" and "#12" lose their meaning outside code blocks.
export function neutralize(text) {
  return String(text ?? "").replace(/@(?=[A-Za-z0-9_-])/g, "@\u200b").replace(/#(?=\d)/g, "#\u200b").replace(/[\r\n]+/g, " ");
}

// A code block that the text cannot close (a longer fence than any run of backticks inside).
export function fence(text, lang = "") {
  const body = String(text ?? "");
  const longest = Math.max(2, ...[...body.matchAll(/`+/g)].map((m) => m[0].length));
  const ticks = "`".repeat(longest + 1);
  return ticks + lang + "\n" + body + "\n" + ticks;
}

function cell(text) {
  return neutralize(text).replace(/\|/g, "\\|").slice(0, 200) || "-";
}

export function titleFor(report) {
  const version = versionOf(report) || "?";
  let title;
  if (report.kind === "user") {
    const first = String(report.description || "").trim().split(/\r?\n/)[0].trim();
    title = "Problem: " + (first.length > 80 ? first.slice(0, 80) + "..." : first || "(no description)");
  } else if (report.kind === "wrong-detection") {
    const d = report.device || {};
    title = "Wrong device: " + (d.hidName || "?") + " (" + (d.vidPid || "?") + ") is " + (d.pickedName || d.pickedId || "?");
  } else {
    const ex = report.exception || {};
    const type = String(ex.type || (report.problem ? "write problem: " + report.problem.kind : "error")).split(".").pop();
    const where = topFrames(ex, 1)[0] || report.context || "";
    title = (report.kind === "crash" ? "Crash: " : "Error: ") + type + (where ? " in " + where.replace(/\(.*$/, "") : "");
  }
  return neutralize(title).slice(0, 200) + " [" + version + "]";
}

export function bodyFor(report, fp) {
  const lines = [];
  lines.push(report.kind === "user"
    ? "Problem report from JoyPro " + neutralize(versionOf(report) || "?") + " (sent by the user from the Reports page)."
    : "Automatic report from JoyPro " + neutralize(versionOf(report) || "?") + " (" + report.kind + ").");
  lines.push("");
  lines.push("| | |");
  lines.push("|---|---|");
  lines.push("| Version | " + cell(report.appVersion) + " |");
  if (report.os) lines.push("| Windows | " + cell(report.os) + " |");
  if (report.dotnet) lines.push("| .NET | " + cell(report.dotnet) + " |");
  if (report.language) lines.push("| Language | " + cell(report.language) + " |");
  if (report.context) lines.push("| Where | " + cell(report.context) + " |");
  if (report.created) lines.push("| When (UTC) | " + cell(report.created) + " |");
  lines.push("| Fingerprint | `" + fp + "` |");
  lines.push("");
  if (report.kind === "user") {
    lines.push("### What happened");
    lines.push(fence(report.description && report.description.trim() ? report.description.trim() : "(no description)"));
    lines.push("");
    // Never a link: the file stays in the private repository (pull_open_reports.ps1 fetches it with the owner's login).
    lines.push(report.reportFile ? "Report file received (id `" + report.reportFile + "`), kept private." : "No report file.");
    lines.push("");
  }
  if (report.kind === "wrong-detection" && report.device) {
    const d = report.device;
    lines.push("### Device");
    lines.push("| | |");
    lines.push("|---|---|");
    lines.push("| VID:PID | " + cell(d.vidPid) + " |");
    lines.push("| HID name | " + cell(d.hidName) + " |");
    lines.push("| Inputs | " + (d.axes ?? 0) + " axes, " + (d.buttons ?? 0) + " buttons, " + (d.hats ?? 0) + " hats |");
    if (d.axisNames && d.axisNames.length) lines.push("| Axes | " + cell(d.axisNames.join(", ")) + " |");
    lines.push("| JoyPro guessed | " + cell(d.guessedName || d.guessedId || "(nothing)") + " `" + cell(d.guessedId || "-") + "` |");
    lines.push("| User picked | " + cell(d.pickedName || d.pickedId) + " `" + cell(d.pickedId) + "` |");
    if (d.where) lines.push("| Picked on | " + cell(d.where) + " |");
    lines.push("");
  }
  if (report.problem) {
    lines.push("### Write problem");
    lines.push("Kind: `" + cell(report.problem.kind) + "`" + (report.problem.folder ? ", folder: `" + cell(report.problem.folder) + "`" : ""));
    if (report.problem.detail) lines.push("Detail: " + cell(report.problem.detail));
    lines.push("");
  }
  if (report.exception) {
    const ex = report.exception;
    lines.push("### Exception");
    lines.push(fence((ex.text && ex.text.length > 0 ? ex.text : ex.type + ": " + (ex.message || "") + "\n" + (ex.frames || []).map((f) => "   at " + f).join("\n")).slice(0, 16000)));
    lines.push("");
  }
  if (report.devices && report.devices.length) {
    lines.push("<details><summary>Devices (" + report.devices.length + ")</summary>");
    lines.push("");
    lines.push("| Name | VID:PID | Model |");
    lines.push("|---|---|---|");
    for (const d of report.devices) lines.push("| " + cell(d.name) + " | " + cell(d.vidPid) + " | " + cell(d.model) + " |");
    lines.push("");
    lines.push("</details>");
    lines.push("");
  }
  if (report.files && report.files.length) {
    lines.push("<details><summary>Files JoyPro touched (" + report.files.length + ")</summary>");
    lines.push("");
    lines.push(fence(report.files.join("\n")));
    lines.push("</details>");
    lines.push("");
  }
  for (const file of report.fileContents || []) {
    lines.push("<details><summary>" + cell(file.name) + "</summary>");
    lines.push("");
    lines.push(fence(file.text || ""));
    lines.push("</details>");
    lines.push("");
  }
  if (report.log) {
    lines.push("<details><summary>Recent activity</summary>");
    lines.push("");
    lines.push(fence(report.log));
    lines.push("</details>");
    lines.push("");
  }
  if (report.kind === "user" && report.reportFile) lines.push("<!-- joypro-report-file:" + report.reportFile + " -->");
  lines.push("<!-- joypro-auto-report fp:" + fp + " -->");
  // GitHub's limit for an issue body is 65536 characters.
  const body = lines.join("\n");
  return body.length > 60000 ? body.slice(0, 60000) + "\n\n(cut to fit)" : body;
}

// A short comment for one more report of an open issue. The hidden marker tells /my-reports that the relay wrote it
// (the relay's token is the maintainer's, so GitHub names the maintainer as its author): it is left out of the thread.
export const DUPLICATE_MARKER = "<!-- joypro-relay-duplicate -->";

export function duplicateCommentFor(report, count) {
  const parts = ["Seen again (" + count + " reports so far): JoyPro " + neutralize(versionOf(report) || "?")];
  if (report.os) parts.push(neutralize(report.os));
  if (report.context) parts.push(neutralize(report.context).slice(0, 120));
  if (report.kind === "wrong-detection" && report.device && report.device.guessedId) parts.push("guessed " + neutralize(report.device.guessedId));
  if (report.devices && report.devices.length) parts.push(report.devices.length + " device(s): " + report.devices.slice(0, 6).map((d) => neutralize(d.vidPid || "?")).join(", "));
  return parts.join(" · ") + "\n\n" + DUPLICATE_MARKER;
}

// Not every duplicate gets a comment (a hot crash would flood the issue): the first five, then every tenth.
export function shouldComment(count) {
  return count <= 5 || count % 10 === 0;
}

// ---- the reporter: "my reports" and replies from inside JoyPro (POST /my-reports, /reply) ----

// The app's reporter key: lowercase hex of HMAC-SHA256(MachineGuid, "JoyPro2 reports v1") (or of a random key kept on
// the PC). The relay never stores or logs it: only ownerIdFor(salt, key) is kept.
export const REPORTER_KEY = /^[0-9a-f]{64}$/;
export const MAX_REPLY_CHARS = 4000;
export const MAX_REPLY_BODY_BYTES = 32 * 1024;
// /my-reports: at most this many issues (the newest), each with at most this many comments.
export const MAX_MY_REPORTS = 50;
export const MAX_MY_COMMENTS = 100;
// The hidden mark of a reply the relay posted for a reporter: "<!-- joypro-reporter-reply r:<tag> -->". The tag is
// replyTagFor(salt, owner, issue): the same owner on another issue has another tag, so the public issues cannot be
// linked to one person; only the relay (with the salt) knows whose reply it is.
export const REPLY_MARKER = /<!-- joypro-reporter-reply(?: r:([0-9a-f]{16}))? -->/;
// The maintainer's comments: written by the repository's owner, a member or a collaborator (GitHub's author_association).
const MAINTAINER = ["OWNER", "MEMBER", "COLLABORATOR"];

// ownerId = hex SHA-256(REPORTER_SALT + ":" + key): the only form the reporter is kept in (KV, the private repository).
export async function ownerIdFor(salt, key) {
  return sha256Hex(String(salt) + ":" + key);
}

export async function replyTagFor(salt, owner, issue) {
  return (await sha256Hex(String(salt) + ":reply:" + owner + ":" + issue)).slice(0, 16);
}

// A version as the app names it ("2.7.8"), never more than letters, digits, dots, plus and minus.
export function cleanVersion(value) {
  const text = typeof value === "string" ? value.trim().replace(/^v/i, "").replace(/\+.*$/, "") : "";
  return /^[0-9A-Za-z.-]{1,40}$/.test(text) ? text : "";
}

// The comment of a reporter's reply: a line who sent it, the text in a code block (it cannot ping, link or format
// anything) and the hidden mark.
export function replyCommentFor(text, version, tag) {
  return "**Reply from the reporter** (sent from JoyPro " + (cleanVersion(version) || "?") + "):\n\n" + fence(text) + "\n\n<!-- joypro-reporter-reply r:" + tag + " -->";
}

// The text of a reply comment as the reporter wrote it (the code block's inside).
export function replyTextOf(body) {
  const m = String(body || "").match(/^(`{3,})[^\n]*\n([\s\S]*?)\n\1[ \t]*$/m);
  return m ? m[2] : stripHidden(body);
}

// A text without the hidden marks (HTML comments) and without blank lines at its ends.
export function stripHidden(text) {
  return String(text ?? "").replace(/<!--[\s\S]*?-->/g, "").replace(/\r\n/g, "\n").trim();
}

export function clip(text, max) {
  const t = String(text ?? "");
  return t.length > max ? t.slice(0, max) + "\n(cut)" : t;
}

// A duplicate count of the relay ("Seen again (N reports so far)", older ones without the mark).
export function isRelayDuplicate(body) {
  const text = String(body || "");
  return text.includes(DUPLICATE_MARKER) || /^Seen again \(\d+ reports? so far\)/.test(text);
}

// One comment as /my-reports answers it (null: left out, the relay's own duplicate counts).
//   who "maintainer": the owner, a member or a collaborator of the repository (not a comment the relay made);
//   who "reporter":   a reply the relay posted for this owner (ownTag);
//   who "other":      anyone else, also another reporter's reply on a shared (duplicate) issue.
export function commentFor(comment, ownTag) {
  if (!comment || typeof comment !== "object") return null;
  const body = String(comment.body || "");
  const base = { id: Number.isInteger(comment.id) ? comment.id : 0, at: typeof comment.created_at === "string" ? comment.created_at : "" };
  const reply = body.match(REPLY_MARKER);
  if (reply) return { ...base, who: reply[1] && reply[1] === ownTag ? "reporter" : "other", text: clip(replyTextOf(body), 8000) };
  if (isRelayDuplicate(body)) return null;
  const association = String(comment.author_association || "").toUpperCase();
  return { ...base, who: MAINTAINER.includes(association) ? "maintainer" : "other", text: clip(stripHidden(body), 8000) };
}

// The owner's list of issues (KV "own:<ownerId>" and reporters/<ownerId>.json of the private repository): every issue
// once (the first time it was given to the owner), newest first, at most 200.
export function mergeOwned(...lists) {
  const byIssue = new Map();
  for (const list of lists) {
    for (const entry of Array.isArray(list) ? list : []) {
      if (!entry || !Number.isInteger(entry.issue) || entry.issue <= 0) continue;
      const known = byIssue.get(entry.issue);
      if (!known) byIssue.set(entry.issue, { issue: entry.issue, title: String(entry.title || "").slice(0, 200), created: String(entry.created || "") });
      else if (!known.title && entry.title) known.title = String(entry.title).slice(0, 200);
    }
  }
  return [...byIssue.values()].sort((a, b) => b.issue - a.issue).slice(0, 200);
}

// A zip begins with a local file header ("PK\x03\x04"); an empty zip (only the end record) is no report.
export function isZip(bytes) {
  return bytes instanceof Uint8Array && bytes.length >= 30 && bytes[0] === 0x50 && bytes[1] === 0x4b && bytes[2] === 0x03 && bytes[3] === 0x04;
}

// "r-20261207-0123456789ab": the day (UTC) and 48 random bits.
export function newReportFileId(now = new Date(), random = crypto.getRandomValues(new Uint8Array(6))) {
  const day = now.toISOString().slice(0, 10).replace(/-/g, "");
  return "r-" + day + "-" + [...random].map((b) => b.toString(16).padStart(2, "0")).join("");
}

export function hourKey(now = new Date()) {
  return now.toISOString().slice(0, 13);
}

export function dayKey(now = new Date()) {
  return now.toISOString().slice(0, 10);
}
