# Lists the open automatic problem reports (GitHub issues with the label auto-report), grouped by kind
# (crash / error / wrong-detection) with counts. Read-only: it only runs "gh issue list".
# Informational: it never fails (exit code 0 also without gh, without a login or offline), so release and smoke scripts
# can call it as a step that only prints.
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\report-relay\pull_open_reports.ps1 [-Repo owner/name] [-Limit 200] [-Json <file>]
param(
    [string]$Repo = "",
    [int]$Limit = 200,
    [string]$Json = ""
)

$ErrorActionPreference = "Continue"

function Write-Note([string]$text) { Write-Host ("Open auto-reports: " + $text) }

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

    $raw = & gh issue list --repo $Repo --label auto-report --state open --limit $Limit --json "number,title,labels,createdAt,updatedAt,comments" 2>&1
    if ($LASTEXITCODE -ne 0) {
        Write-Note ("skipped (gh could not read the issues: " + (($raw | Out-String).Trim() -split "`n" | Select-Object -First 1) + ")")
        exit 0
    }
    # (Windows PowerShell 5.1 hands "[]" on as one empty array: unrolled here)
    $parsed = ($raw | Out-String) | ConvertFrom-Json
    $issues = @($parsed | Where-Object { $null -ne $_ -and $_.number })
    if ($Json) { $issues | ConvertTo-Json -Depth 6 | Set-Content -Encoding utf8 $Json }
    if ($issues.Count -eq 0) { Write-Note "none ($Repo)"; exit 0 }

    $kinds = @("crash", "error", "wrong-detection")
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
}
catch {
    Write-Note ("skipped (" + $_.Exception.Message + ")")
}
exit 0
