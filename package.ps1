param([switch]$SkipGitCheck)
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'tests/run.ps1')

$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not ('ReleaseAudit' -as [type])) {
    $auditRefs = @(
        (Join-Path $fx 'System.dll'),
        (Join-Path $fx 'System.Core.dll'),
        (Join-Path $fx 'System.Web.Extensions.dll'),
        (Join-Path $fx 'WPF\PresentationCore.dll'),
        (Join-Path $fx 'WPF\WindowsBase.dll')
    )
    $auditSource = Get-Content -Raw -Encoding UTF8 -LiteralPath (Join-Path $PSScriptRoot 'tests\ReleaseAudit.cs')
    Add-Type -TypeDefinition $auditSource -ReferencedAssemblies $auditRefs
}

$manifest = Get-Content -Raw -Encoding UTF8 -LiteralPath (Join-Path $PSScriptRoot 'plugin.json') | ConvertFrom-Json
$ver = [string]$manifest.version
[ReleaseAudit]::CheckVersions($PSScriptRoot, $ver)

$assetRoot = Join-Path $PSScriptRoot 'assets'
$files = @('plugin.json','hooks.json','mcp_config.json','LICENSE','THIRD_PARTY_NOTICES.md','README.md','CHANGELOG.md','RELEASE.md','HANDOFF.md','scripts/QuotaBuddy.exe','docs/preview.png')
$assetFiles = Get-ChildItem -File -Recurse -LiteralPath $assetRoot | Where-Object {
    $_.Extension -notmatch '^\.(tmp|log|bak)$' -and $_.Name -notin @('settings.txt','history.jsonl','alerts.txt','layout.txt','appearance.txt')
}
$files += $assetFiles | ForEach-Object {
    'assets/' + $_.FullName.Substring($assetRoot.Length + 1).Replace('\','/')
}

if (-not $SkipGitCheck -and (Test-Path -LiteralPath (Join-Path $PSScriptRoot '.git')) -and (Get-Command git -ErrorAction SilentlyContinue)) {
    $trackedList = & git -C $PSScriptRoot ls-files
    if ($LASTEXITCODE -ne 0) { throw "git ls-files failed ($LASTEXITCODE)" }
    $tracked = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
    foreach ($t in $trackedList) { [void]$tracked.Add($t.Replace('\','/')) }
    $untracked = @($files | Where-Object { -not $tracked.Contains($_) })
    if ($untracked.Count -gt 0) {
        throw ('Untracked files would enter release package: ' + ($untracked -join ', '))
    }
}

$name = '{0}-{1}-windows-x64.zip' -f $manifest.name,$ver
$out = New-Item -ItemType Directory -Force -Path (Join-Path $PSScriptRoot 'dist')
$target = Join-Path $out.FullName $name
$temp = Join-Path $out.FullName ([guid]::NewGuid().ToString('N')+'.tmp')
Add-Type -AssemblyName System.IO.Compression.FileSystem
try {
    $zip = [IO.Compression.ZipFile]::Open($temp,'Create')
    try {
        foreach ($entry in $files) {
            $fullPath = Join-Path $PSScriptRoot $entry
            if (-not (Test-Path -LiteralPath $fullPath)) { throw "Missing package entry: $entry" }
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$fullPath,$entry)
        }
    } finally { $zip.Dispose() }

    $verifyZip = [IO.Compression.ZipFile]::OpenRead($temp)
    try {
        $audit = New-Object ReleaseAudit
        foreach ($zipEntry in $verifyZip.Entries) {
            $stream = $zipEntry.Open()
            try {
                $audit.CheckEntry($zipEntry.FullName, $zipEntry.Length, $stream)
            } finally { $stream.Dispose() }
        }
        $audit.CheckMatrix()
    } finally { $verifyZip.Dispose() }

    Copy-Item -LiteralPath $temp -Destination $target -Force
    $digest = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText($target+'.sha256',"$digest  $name"+[Environment]::NewLine)
    Write-Output $target
} finally {
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp }
}
