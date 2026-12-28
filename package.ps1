$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'tests/run.ps1')
$manifest = Get-Content -Raw -Encoding UTF8 (Join-Path $PSScriptRoot 'plugin.json') | ConvertFrom-Json
$ver = [string]$manifest.version
$progText = Get-Content -Raw -Encoding UTF8 (Join-Path $PSScriptRoot 'src\Program.cs')
$menuText = Get-Content -Raw -Encoding UTF8 (Join-Path $PSScriptRoot 'src\WidgetMenu.xaml')
if ($progText -notmatch ('version="' + [regex]::Escape($ver) + '"')) { throw "Version mismatch between plugin.json ($ver) and src/Program.cs" }
if ($menuText -notmatch ('v' + [regex]::Escape($ver))) { throw "Version mismatch between plugin.json ($ver) and src/WidgetMenu.xaml" }

$assetRoot = Join-Path $PSScriptRoot 'assets'
$catalog = Get-Content -Raw -Encoding UTF8 (Join-Path $assetRoot 'mascots.json') | ConvertFrom-Json
$referenced = New-Object System.Collections.Generic.List[string]
foreach ($slot in @($catalog.default)) {
    if ($null -eq $slot) { continue }
    foreach ($k in @('image','clickSound','pressSound','tapSound')) {
        if ($slot.PSObject.Properties[$k] -and -not [string]::IsNullOrWhiteSpace($slot.$k)) { $referenced.Add([string]$slot.$k) }
    }
}
if ($catalog.models) {
    foreach ($prop in $catalog.models.PSObject.Properties) {
        $slot = $prop.Value
        foreach ($k in @('image','clickSound','pressSound','tapSound')) {
            if ($slot.PSObject.Properties[$k] -and -not [string]::IsNullOrWhiteSpace($slot.$k)) { $referenced.Add([string]$slot.$k) }
        }
    }
}
foreach ($rel in ($referenced | Select-Object -Unique)) {
    $full = Join-Path $assetRoot $rel
    if (-not (Test-Path -LiteralPath $full)) { throw "Missing asset referenced by mascots.json: $rel" }
}

$name = '{0}-{1}-windows-x64.zip' -f $manifest.name,$ver
$out = New-Item -ItemType Directory -Force -Path (Join-Path $PSScriptRoot 'dist')
$target = Join-Path $out.FullName $name
$temp = Join-Path $out.FullName ([guid]::NewGuid().ToString('N')+'.tmp')
Add-Type -AssemblyName System.IO.Compression.FileSystem
try {
    $zip = [IO.Compression.ZipFile]::Open($temp,'Create')
    try {
        $files = @('plugin.json','hooks.json','mcp_config.json','LICENSE','THIRD_PARTY_NOTICES.md','README.md','CHANGELOG.md','RELEASE.md','HANDOFF.md','scripts/QuotaBuddy.exe','docs/preview.png')
        $assetFiles = Get-ChildItem -File -Recurse -LiteralPath $assetRoot | Where-Object {
            $_.Extension -notmatch '^\.(tmp|log|bak)$' -and $_.Name -notin @('settings.txt','history.jsonl','alerts.txt','layout.txt','appearance.txt')
        }
        $files += $assetFiles | ForEach-Object {
            'assets/'+$_.FullName.Substring($assetRoot.Length+1).Replace('\','/')
        }
        foreach ($entry in $files) {
            $fullPath = Join-Path $PSScriptRoot $entry
            if (-not (Test-Path -LiteralPath $fullPath)) { throw "Missing package entry: $entry" }
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$fullPath,$entry)
        }
    } finally { $zip.Dispose() }
    Copy-Item -LiteralPath $temp -Destination $target -Force
    $digest = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText($target+'.sha256',"$digest  $name"+[Environment]::NewLine)
    Write-Output $target
} finally {
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp }
}
