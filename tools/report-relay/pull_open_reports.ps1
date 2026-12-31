# Lists the open automatic problem reports (GitHub issues with the label auto-report), grouped by kind
# (crash / error / wrong-detection / user-report) with counts, and downloads the private zip of each open user report
# (Settings > Report a problem > Send report: the issue names "Report file received (id r-...)"; the zip is an asset
# of the draft release -ReleaseTag in the private -ReportsRepo) with the owner's own gh login into
#   <BugsFolder>\<yyMMdd>_<issue>_<short title>\<id>.zip      (one new folder per report; nothing is extracted or run)
# and adds one line per downloaded zip to <BugsFolder>\reports-index.tsv (issue, title, version, zip path), so the smoke
# tests and the next session pick them up. Already downloaded zips are skipped. Read-only on GitHub.
# Copies of reports whose issue has been closed for -KeepClosedDays (30; 0 = never) are deleted again: only folders of
# the form above that hold an <id>.zip, never one with a file keep.txt. (The files on GitHub: clean-report-files.yml.)
# Informational: it never fails (exit code 0 also without gh, without a login or offline), so release and smoke scripts
# can call it as a step that only prints.
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\report-relay\pull_open_reports.ps1 [-Repo owner/name] [-Limit 200] [-Json <file>]
#       [-BugsFolder <folder>] [-ReportsRepo owner/private-name] [-ReleaseTag problem-reports] [-NoDownload]
param(
    [string]$Repo = "",
    [int]$Limit = 200,
    [string]$Json = "",
    # (default: the environment variable JOYPRO_BUGS_FOLDER; without a folder the reports are only listed, not downloaded)
    [string]$BugsFolder = $env:JOYPRO_BUGS_FOLDER,
    [string]$ReportsRepo = "Holdi601/JoystickProfiler2-private",
    [string]$ReleaseTag = "problem-reports",
    [int]$KeepClosedDays = 30,
    # (only say which copies would be deleted)
    [switch]$CleanDryRun,
    [switch]$NoDownload
)

$ErrorActionPreference = "Continue"

function Write-Note([string]$text) { Write-Host ("Open auto-reports: " + $text) }

# "Export to DCS hangs!" -> "export-to-dcs-hangs" (at most 40 characters, safe as a folder name)
function Get-Slug([string]$text) {
    $slug = ([regex]::Replace(($text -replace '^Problem:\s*', '' -replace '\s*\[[^\]]*\]\s*$', '').ToLowerInvariant(), '[^a-z0-9]+', '-')).Trim('-')
    if ($slug.Length -gt 40) { $slug = $slug.Substring(0, 40).Trim('-') }
    if (-not $slug) { $slug = "report" }
    return $slug
}

# Deletes the local copies of reports whose issue was closed long ago (see the top of the file).
function Remove-OldReportCopies([string]$repository) {
    if ($KeepClosedDays -le 0 -or [string]::IsNullOrWhiteSpace($BugsFolder) -or -not (Test-Path $BugsFolder)) { return }
    $limit = [datetime]::UtcNow.AddDays(-$KeepClosedDays)
    $removed = 0
    foreach ($folder in @(Get-ChildItem -LiteralPath $BugsFolder -Directory | Where-Object { $_.Name -match '^\d{6}_\d+_.+' })) {
        $number = [regex]::Match($folder.Name, '^\d{6}_(\d+)_').Groups[1].Value
        if (($folder.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -or (Test-Path (Join-Path $folder.FullName "keep.txt"))) { continue }
        if (@(Get-ChildItem -LiteralPath $folder.FullName -File | Where-Object { $_.Name -match '^r-\d{8}-[0-9a-f]{12}\.zip$' }).Count -eq 0) { continue }
        $answer = (& gh issue view $number --repo $repository --json "state,closedAt" 2>$null | Out-String)
        if ($LASTEXITCODE -ne 0 -or -not $answer.Trim()) { continue }
        $issue = $answer | ConvertFrom-Json
        if ($issue.state -ne "CLOSED" -or -not $issue.closedAt) { continue }
        $closed = ([datetime]$issue.closedAt).ToUniversalTime()
        if ($closed -gt $limit) { continue }
        if ($CleanDryRun) { Write-Host ("  would delete the copy of #{0} (closed {1:yyyy-MM-dd}): {2}" -f $number, $closed, $folder.FullName); continue }
        try { Remove-Item -LiteralPath $folder.FullName -Recurse -Force -ErrorAction Stop; $removed++ }
        catch { Write-Host ("  copy of #{0} could not be deleted: {1}" -f $number, $_.Exception.Message) }
    }
    if ($removed -gt 0) { Write-Note ("{0} copies of reports closed more than {1} days ago deleted from {2}" -f $removed, $KeepClosedDays, $BugsFolder) }
}

# The zip <id>.zip of the draft release into $folder; $true when it is there and starts with "PK".
function Get-ReportZip([string]$id, [string]$folder) {
    $target = Join-Path $folder ($id + ".zip")
    New-Item -ItemType Directory -Force -Path $folder | Out-Null
    $null = & gh release download $ReleaseTag --repo $ReportsRepo --pattern ($id + ".zip") --dir $folder --skip-existing 2>&1
    if (-not (Test-Path $target)) {
        # (older gh without drafts in "release download": the asset by its API id; cmd's redirection keeps the bytes)
        $releases = (& gh api ("repos/" + $ReportsRepo + "/releases?per_page=100") 2>$null | Out-String) | ConvertFrom-Json
        $asset = @($releases | Where-Object { $_.tag_name -eq $ReleaseTag } | ForEach-Object { $_.assets } | Where-Object { $_.name -eq ($id + ".zip") }) | Select-Object -First 1
        if ($asset) {
            & cmd /c ('gh api -H "Accept: application/octet-stream" repos/' + $ReportsRepo + '/releases/assets/' + $asset.id + ' > "' + $target + '"') 2>$null
        }
    }
    if (-not (Test-Path $target)) { return $false }
    $head = New-Object byte[] 2
    $stream = [System.IO.File]::OpenRead($target)
    try { $null = $stream.Read($head, 0, 2) } finally { $stream.Dispose() }
    if ($head[0] -ne 0x50 -or $head[1] -ne 0x4B) { Remove-Item -Force $target; return $false }
    return $true
}

try {
    if (-not $Repo) {
        # The public repository the app reports to (AppInfo.RepositoryOwner / RepositoryName).
        $appInfo = Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) "gui\JoyPro.Gui\Services\AppInfo.cs"
        if (Test-Path $appInfo) {
            $text = Get-Content -Raw $appInfo
            $owner = [regex]::Match($text, 'RepositoryOwner\s*=\s*"([^"]+)"').Groups[1].Value
            $name = [regex]::Match($text, 'RepositoryName\s*=\s*"([^"]+)"').Groups[1].Value
            if ($owner -and $name) { $Repo = "$owner/$name" }
        }
    }
    if (-not $Repo) { Write-Note "skipped (no repository known; pass -Repo owner/name)"; exit 0 }
    if (-not (Get-Command gh -ErrorAction SilentlyContinue)) { Write-Note "skipped (the GitHub CLI gh is not installed)"; exit 0 }
    if (-not $NoDownload) { Remove-OldReportCopies $Repo }

    $raw = & gh issue list --repo $Repo --label auto-report --state open --limit $Limit --json "number,title,labels,createdAt,updatedAt,comments,body" 2>&1
    if ($LASTEXITCODE -ne 0) {
        Write-Note ("skipped (gh could not read the issues: " + (($raw | Out-String).Trim() -split "`n" | Select-Object -First 1) + ")")
        exit 0
    }
    # (Windows PowerShell 5.1 hands "[]" on as one empty array: unrolled here)
    $parsed = ($raw | Out-String) | ConvertFrom-Json
    $issues = @($parsed | Where-Object { $null -ne $_ -and $_.number })
    if ($Json) { $issues | ConvertTo-Json -Depth 6 | Set-Content -Encoding utf8 $Json }
    if ($issues.Count -eq 0) { Write-Note "none ($Repo)"; exit 0 }

    $kinds = @("crash", "error", "wrong-detection", "user-report")
    $rows = foreach ($issue in $issues) {
        $labels = @($issue.labels | ForEach-Object { $_.name })
        $kind = ($kinds | Where-Object { $labels -contains $_ } | Select-Object -First 1)
        if (-not $kind) { $kind = "other" }
        $version = ($labels | Where-Object { $_ -match '^v\d' } | Select-Object -First 1)
        # "Seen again (N reports so far)" comments: the newest number, else 1 report.
        $seen = 1
        foreach ($comment in @($issue.comments)) {
            $m = [regex]::Match([string]$comment.body, 'Seen again \((\d+) reports so far\)')
            if ($m.Success) { $seen = [math]::Max($seen, [int]$m.Groups[1].Value) }
        }
        [pscustomobject]@{ Kind = $kind; Number = $issue.number; Seen = $seen; Version = $version; Updated = $issue.updatedAt; Title = $issue.title }
    }

    Write-Note ("{0} open in {1}" -f $issues.Count, $Repo)
    foreach ($group in ($rows | Group-Object Kind | Sort-Object Name)) {
        $reports = ($group.Group | Measure-Object Seen -Sum).Sum
        Write-Host ("  {0}: {1} issue(s), {2} report(s)" -f $group.Name, $group.Count, $reports)
        foreach ($row in ($group.Group | Sort-Object Seen -Descending | Select-Object -First 10)) {
            Write-Host ("    #{0} x{1} {2} {3}" -f $row.Number, $row.Seen, $(if ($row.Version) { "[" + $row.Version + "]" } else { "" }), $row.Title)
        }
        if ($group.Count -gt 10) { Write-Host ("    ... and {0} more" -f ($group.Count - 10)) }
    }

    # The private zips of the open user reports.
    if (-not $NoDownload -and [string]::IsNullOrWhiteSpace($BugsFolder)) {
        Write-Note "report zips: not downloaded (give -BugsFolder or set JOYPRO_BUGS_FOLDER)"
    }
    elseif (-not $NoDownload) {
        $index = Join-Path $BugsFolder "reports-index.tsv"
        $known = @()
        if (Test-Path $index) { $known = @(Get-Content $index) }
        $got = 0; $had = 0; $failed = 0
        foreach ($issue in $issues) {
            $m = [regex]::Match([string]$issue.body, 'joypro-report-file:(r-\d{8}-[0-9a-f]{12})')
            if (-not $m.Success) { $m = [regex]::Match([string]$issue.body, 'Report file received \(id `(r-\d{8}-[0-9a-f]{12})`\)') }
            if (-not $m.Success) { continue }
            $id = $m.Groups[1].Value
            $day = ([datetime]$issue.createdAt).ToUniversalTime().ToString("yyMMdd")
            $existing = @(Get-ChildItem -Path $BugsFolder -Directory -Filter ("*_" + $issue.number + "_*") -ErrorAction SilentlyContinue |
                    Where-Object { Test-Path (Join-Path $_.FullName ($id + ".zip")) })
            if ($existing.Count -gt 0) { $had++; continue }
            $folder = Join-Path $BugsFolder ("{0}_{1}_{2}" -f $day, $issue.number, (Get-Slug $issue.title))
            if (Get-ReportZip $id $folder) {
                $got++
                $zip = Join-Path $folder ($id + ".zip")
                $version = (@($issue.labels | ForEach-Object { $_.name }) | Where-Object { $_ -match '^v\d' } | Select-Object -First 1)
                $line = ("{0}`t{1}`t{2}`t{3}" -f $issue.number, ($issue.title -replace "[`t`r`n]", " "), $version, $zip)
                if (-not (Test-Path $index)) { Set-Content -Encoding utf8 -Path $index -Value "issue`ttitle`tversion`tzip" }
                if ($known -notcontains $line) { Add-Content -Encoding utf8 -Path $index -Value $line }
                Write-Host ("  zip of #{0}: {1}" -f $issue.number, $zip)
            }
            else {
                $failed++
                # an empty folder of a failed download goes again
                if ((Test-Path $folder) -and -not (Get-ChildItem $folder -Force)) { Remove-Item $folder -Force }
                Write-Host ("  zip of #{0} ({1}) could not be downloaded from {2} (gh login with access to it?)" -f $issue.number, $id, $ReportsRepo)
            }
        }
        if ($got + $had + $failed -gt 0) { Write-Note ("report zips: {0} new, {1} already in {2}, {3} failed" -f $got, $had, $BugsFolder, $failed) }
    }
}
catch {
    Write-Note ("skipped (" + $_.Exception.Message + ")")
}
exit 0
