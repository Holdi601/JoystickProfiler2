# Report relay: setup (about 10 minutes, once)

JoyPro sends its automatic problem reports (crashes, errors, "Wrong device?") to this small Cloudflare Worker. The
Worker checks each report, limits how many come in, finds duplicates and opens a GitHub issue (or adds a comment to
the open one). The GitHub token lives only in the Worker; JoyPro holds no token, only the Worker's public address.

You need: Node.js (for `npm`), a free Cloudflare account, and push rights on the GitHub repository.

1. **Cloudflare account.** Sign up at <https://dash.cloudflare.com/sign-up> (the free plan is enough).
2. **Wrangler, Cloudflare's command line tool.** In a terminal: `npm i -g wrangler`
3. **Log in.** `wrangler login` opens the browser; allow the access.
4. **The KV store** (rate limits and duplicates). In this folder (`tools/report-relay`):
   `wrangler kv namespace create REPORTS`
   It prints an `id`. Put it into `wrangler.toml` instead of `PUT-THE-KV-NAMESPACE-ID-HERE`.
5. **The repository.** In `wrangler.toml` set `GITHUB_REPO` to `<your GitHub name>/JoystickProfiler2`.
6. **A GitHub token for the issues only.** GitHub > Settings > Developer settings > Personal access tokens >
   **Fine-grained tokens** > Generate new token:
   - Repository access: **Only select repositories** > the JoyPro repository.
   - Permissions > Repository permissions > **Issues: Read and write**. Nothing else.
   - Expiration: up to a year; put a reminder in your calendar to renew it (step 7 again).
7. **Give the token to the Worker** (Cloudflare keeps it as a secret of the Worker, never in a file):
   `wrangler secret put GITHUB_TOKEN` and paste the token.
8. **Deploy.** `wrangler deploy`. It prints the Worker's address, e.g.
   `https://joypro-report-relay.<your-subdomain>.workers.dev`.
9. **Check it** (an empty report is refused, nothing reaches GitHub):
   `curl -i -X POST -H "content-type: application/json" -H "x-joypro-report: 1" -d "{}" https://joypro-report-relay.<your-subdomain>.workers.dev/report`
   The answer is `400` with `does not fit the schema`. A `503 relay not set up` means step 4, 5 or 7 is missing.
10. **Tell JoyPro the address.** Put it into `EngineOnly_Runtime/DB/Reports/relay.json`:
    ```json
    { "url": "https://joypro-report-relay.<your-subdomain>.workers.dev/report" }
    ```
    Commit it; the next release ships it. To try it before a release, put the same file into `engine\DB\Reports\` of an
    installed JoyPro. While the address is empty, the reports stay on the users' PCs (Settings > Report a problem
    shows them).

## Problem report zips (Settings > Report a problem > Send report)

The app's **Send report** uploads the report zip to `POST /report-file`; the Worker keeps it as an asset of a **draft**
release (`REPORTS_RELEASE`, default `problem-reports`, made by the Worker when missing, never published) in the
**private** repository `REPORTS_REPO` (default `Holdi601/JoystickProfiler2-private`, `wrangler.toml`), and the public
issue only says "Report file received (id `r-...`), kept private." Until the steps below are done, `/report-file`
answers `503 uploads not set up` and the app shows "Open GitHub Issue Page" instead (the issues keep working).

1. **Token for the private repository.** GitHub > Settings > Developer settings > Personal access tokens >
   Fine-grained tokens: edit the relay's token (or make a new one) so that it also covers
   `JoystickProfiler2-private` with **Contents: Read and write** (releases and their assets). Nothing else.
2. **Give it to the Worker** (its own secret, separate from `GITHUB_TOKEN`): in this folder
   `wrangler secret put REPORTS_TOKEN` and paste the token.
3. **Deploy.** `wrangler deploy`.
4. **Check it** (a non-zip is refused, nothing reaches GitHub):
   `curl -i -X POST -H "content-type: application/zip" -H "x-joypro-report: 1" --data-binary "not a zip" https://joypro-report-relay.<your-subdomain>.workers.dev/report-file`
   The answer is `400 not a zip`. `503 uploads not set up` means step 2 is missing.

Getting the zips: `tools/report-relay/pull_open_reports.ps1` downloads the zip of every open user report with your own
`gh` login (it needs access to the private repository) into `<bugs folder>\<yyMMdd>_<issue>_<short title>\<id>.zip`
(`-BugsFolder` or the environment variable `JOYPRO_BUGS_FOLDER` sets the folder, without one the reports are only listed; already downloaded zips are skipped; nothing is extracted) and adds a line per zip
to `reports-index.tsv` there. By hand: `gh release download problem-reports -R Holdi601/JoystickProfiler2-private -p <id>.zip`.
Old zips: delete their assets in the draft release (GitHub allows 1000 assets per release).

## What the Worker does

- Takes only `POST` with JSON (header `x-joypro-report: 1`), at most 64 KB, of the fixed schema (`src/logic.js`,
  `SCHEMA`). Everything else is refused with 4xx.
- Rate limits: `PER_IP_PER_HOUR` per internet address (stored only as a daily-salted hash) and `PER_DAY` for all
  together (`wrangler.toml`). Over the limit: `429` with `Retry-After`; JoyPro keeps the report and tries later.
- Replaces user folders (`C:\Users\<name>` becomes `%USERPROFILE%`), e-mail addresses, tokens and passwords again
  (JoyPro already did) before anything goes to GitHub. `@name` and `#12` in report texts never ping or link.
- Duplicates: the fingerprint (crash or error: exception type + top frames + version; wrong device: VID:PID + name +
  the picked model) finds the issue; a duplicate adds a short "Seen again (N reports so far)" comment (the first five,
  then every tenth) instead of a new issue.
- Labels: `auto-report`, `crash` / `error` / `wrong-detection` and the version (`v2.7.7`).
- Answers `{ "ok": true, "issue": 123, "duplicate": false }`; JoyPro moves the report to `Reports\sent` with that number.
- `POST /report-file` (header `x-joypro-report: 1`, `content-type: application/zip`): at most 50 MB, must start like a
  zip, own rate limits (`FILES_PER_IP_PER_HOUR`, `FILES_PER_DAY`); answers `{ "ok": true, "id": "r-20261207-..." }`. A
  report of kind `user` (`description`, `reportFile`: that id) then becomes its own issue (label `user-report`, never a
  duplicate); an id the Worker did not take, or one already used, is not named in the issue. After the issue is made,
  the asset's label becomes `issue #N`.

## Tests and changes

`npm test` (Node 20 or later, nothing to install) runs the tests of `test/` without Cloudflare or GitHub. After a
change: `wrangler deploy` again. Logs: `wrangler tail`.

The open reports: `pwsh tools/report-relay/pull_open_reports.ps1` (needs the GitHub CLI `gh`, read-only).
