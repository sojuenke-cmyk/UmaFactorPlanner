<#
.SYNOPSIS
データだけのリリースに置く data.zip と data-manifest.json を作る。

.DESCRIPTION
src/UmaTrainingPlanner.Core/Data の JSON(data-package.json を除く)を zip にし、
ファイルごとの SHA-256 と、data-package.json の形式・版を manifest に書く。
作ったファイルは、タグ data-<版> のリリースに置く。

.EXAMPLE
./tools/New-DataPackage.ps1 -OutputDirectory out
#>
param(
    [Parameter(Mandatory = $true)]
    [string] $OutputDirectory
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$dataDirectory = Join-Path $PSScriptRoot '..\src\UmaTrainingPlanner.Core\Data' | Resolve-Path
$info = Get-Content (Join-Path $dataDirectory 'data-package.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if ($info.version -notmatch '^\d{4}-\d{2}-\d{2}(\.[1-9]\d{0,2})?$') {
    throw "data-package.json の version の形式が違います: $($info.version)"
}

$files = Get-ChildItem $dataDirectory -Filter '*.json' |
    Where-Object { $_.Name -ne 'data-package.json' } |
    Sort-Object { $_.Name } -Culture ([Globalization.CultureInfo]::InvariantCulture)

New-Item -ItemType Directory -Force $OutputDirectory | Out-Null
$output = Resolve-Path $OutputDirectory
$archivePath = Join-Path $output 'data.zip'
$manifestPath = Join-Path $output 'data-manifest.json'
if (Test-Path $archivePath) { Remove-Item $archivePath }

$zip = [IO.Compression.ZipFile]::Open($archivePath, [IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($file in $files) {
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
            $zip, $file.FullName, $file.Name, [IO.Compression.CompressionLevel]::Optimal) | Out-Null
    }
}
finally {
    $zip.Dispose()
}

$lines = foreach ($file in $files) {
    $hash = (Get-FileHash $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    "    `"$($file.Name)`": `"$hash`""
}
$manifest = "{`n  `"format`": $($info.format),`n  `"version`": `"$($info.version)`",`n  `"files`": {`n" +
    ($lines -join ",`n") + "`n  }`n}`n"
[IO.File]::WriteAllText($manifestPath, $manifest, (New-Object Text.UTF8Encoding $false))

Write-Output "タグ: data-$($info.version)"
Write-Output "ファイル: $archivePath"
Write-Output "ファイル: $manifestPath"
