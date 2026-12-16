# SessionStart hook (startup, /clear, compaction):
#   1. Reminds Claude that the noobit skills carry house rules that override general knowledge,
#      so it loads them instead of answering stack questions from memory. Plugins cannot ship
#      CLAUDE.md, and evals showed the skills fired in about half the cases without this line
#      and in all of them with it, with no extra firing on unrelated prompts. ~70 tokens.
#      Re-sent after /clear and compaction, which drop it from context.
#   2. On startup only, and at most once a day: compares the installed noobit version with the
#      published one and tells Claude to mention an available update. Plugins from third-party
#      marketplaces don't auto-update unless the marketplace has autoUpdate enabled, so a stale
#      install silently runs old skills.
# Fail-soft: offline, slow, or malformed responses are ignored, and a failed check still counts
# as today's check (no 4-second penalty on every offline startup).
$ErrorActionPreference = 'SilentlyContinue'
. (Join-Path $PSScriptRoot 'lib/common.ps1')

$SkillNudge = "noobit plugin: its skills encode this team's house rules and known traps for .NET/ASP.NET Core, " +
    'Angular/NgRx, Rust, SQL, Docker/nginx, CI, testing and docs - they override general knowledge. Before answering ' +
    'or reviewing anything in those areas, load the matching noobit skill with the Skill tool, even for a quick ' +
    'or brief answer.'

function ConvertTo-Version([string]$text) {
    # 1.11.0, 1.11.0-beta.1, 1.11.0+build -> [version] of the numeric core
    if ($text -match '^\s*v?(\d+)\.(\d+)(?:\.(\d+))?') {
        return [version]::new([int]$Matches[1], [int]$Matches[2], [int]($Matches[3] ?? 0))
    }
    return $null
}

function Get-UpdateNotice {
    try {
        $manifest = Join-Path $PSScriptRoot '../.claude-plugin/plugin.json'
        $installedText = [string](Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json).version
        $installed = ConvertTo-Version $installedText
        if (-not $installed) { return $null }

        $stamp = Join-Path (Get-StateDir) 'update-check.json'
        $cache = $null
        try { if (Test-Path -LiteralPath $stamp) { $cache = Get-Content -LiteralPath $stamp -Raw | ConvertFrom-Json } } catch { $cache = $null }   # corrupt stamp = no stamp
        if ($cache -and ([datetime]$cache.checkedAt) -gt (Get-Date).AddHours(-24)) { return $null }
        @{ checkedAt = (Get-Date).ToString('o'); latest = $null } | ConvertTo-Json -Compress | Set-Content -LiteralPath $stamp

        # NOOBIT_UPDATE_URL exists for tests; the default is the published manifest
        $url = if ($env:NOOBIT_UPDATE_URL) { $env:NOOBIT_UPDATE_URL } else { 'https://raw.githubusercontent.com/cmxl/noobit-plugin/main/.claude-plugin/plugin.json' }
        $latestText = [string](Invoke-RestMethod -Uri $url -TimeoutSec 4).version
        # the value ends up in model context: accept plain semver only, never free text
        if ($latestText -notmatch '^\d+\.\d+(\.\d+)?(-[0-9A-Za-z.-]{1,32})?$') { return $null }
        $latest = ConvertTo-Version $latestText
        @{ checkedAt = (Get-Date).ToString('o'); latest = $latestText } | ConvertTo-Json -Compress | Set-Content -LiteralPath $stamp
        if (-not $latest -or $latest -le $installed) { return $null }

        return "The noobit plugin is outdated (installed $installedText, published $latestText). " +
            'Mention this once to the user at a natural point, with the update commands: ' +
            '`claude plugin marketplace update noobit` then `claude plugin update noobit@noobit`, then /reload-plugins.'
    } catch { return $null }
}

try {
    $data = Read-HookInput
    $parts = @($SkillNudge)
    # an absent source counts as startup (older clients); /clear and compaction skip the network
    if (-not $data -or -not $data.source -or $data.source -eq 'startup') {
        $notice = Get-UpdateNotice
        if ($notice) { $parts += $notice }
    }
    @{ hookSpecificOutput = @{ hookEventName = 'SessionStart'; additionalContext = ($parts -join "`n`n") } } |
        ConvertTo-Json -Compress -Depth 3
} catch {}
exit 0
