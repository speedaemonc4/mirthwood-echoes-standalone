[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [string]$Archive,
    [string]$RuntimeArchive,
    [string]$CacheDirectory = (Join-Path $PSScriptRoot '../../../.work/standalone-db-downloads')
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$Destination = [IO.Path]::GetFullPath($Destination)
if (Test-Path -LiteralPath $Destination) {
    throw "Use an unused PostgreSQL destination: $Destination"
}
$parent = Split-Path $Destination
[IO.Directory]::CreateDirectory($parent) | Out-Null

function Get-VerifiedArchive([string]$Path, [string]$Url, [string]$Digest) {
    if (!$Path) {
        [IO.Directory]::CreateDirectory($CacheDirectory) | Out-Null
        $Path = Join-Path $CacheDirectory ([IO.Path]::GetFileName($Url))
        if (!(Test-Path -LiteralPath $Path)) {
            $partial = "$Path.$([guid]::NewGuid().ToString('N')).part"
            try {
                Invoke-WebRequest -Uri $Url -OutFile $partial -TimeoutSec 300 -UseBasicParsing
                if ((Get-FileHash -LiteralPath $partial -Algorithm SHA256).Hash -ne $Digest) {
                    throw "Unexpected download checksum for $Url."
                }
                [IO.File]::Move($partial, $Path)
            } finally {
                if ([IO.File]::Exists($partial)) { [IO.File]::Delete($partial) }
            }
        }
    }
    if ((Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -ne $Digest) {
        throw "Unexpected download checksum for $Url."
    }
    return [IO.Compression.ZipFile]::OpenRead((Get-Item -LiteralPath $Path).FullName)
}

function Export-Entry($Entry, [string]$Path) {
    if (!$Entry) { throw "Missing PostgreSQL dependency: $Path" }
    $output = Join-Path $Destination $Path
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($output)) | Out-Null
    [IO.Compression.ZipFileExtensions]::ExtractToFile($Entry, $output, $false)
}

# EDB's checksum is published beside the binary archive with a .sha256 suffix.
$pgUrl = 'https://get.enterprisedb.com/postgresql/postgresql-17.12-4-windows-x64-binaries.zip'
$vcUrl = 'https://aka.ms/Microsoft.VCLibs.x64.14.00.Desktop.appx'
$pg = Get-VerifiedArchive $Archive $pgUrl 'A8CC32B7B87F849FE02F53A07A08F5F3FEA1941BD607D347F1454E0502806A08'
try {
    $vc = Get-VerifiedArchive $RuntimeArchive $vcUrl 'B56A9101F706F9D95F815F5B7FA6EFBAC972E86573D378B96A07CFF5540C5961'
    try {
        foreach ($file in 'msvcp140.dll','vcruntime140.dll','vcruntime140_1.dll') {
            Export-Entry $vc.GetEntry($file) "bin/$file"
        }
    } finally { $vc.Dispose() }
    foreach ($file in @(
        'postgres.exe','initdb.exe','pg_ctl.exe','psql.exe',
        'icudt67.dll','icuin67.dll','icuuc67.dll','libcrypto-3-x64.dll','libiconv-2.dll',
        'libintl-9.dll','liblz4.dll','libpq.dll','libssl-3-x64.dll','libxml2.dll','libzstd.dll','zlib1.dll'
    )) {
        Export-Entry $pg.GetEntry("pgsql/bin/$file") "bin/$file"
    }
    foreach ($file in 'plpgsql.dll','dict_snowball.dll','utf8_and_win.dll') {
        Export-Entry $pg.GetEntry("pgsql/lib/$file") "lib/$file"
    }
    foreach ($entry in $pg.Entries) {
        if ($entry.Name -and $entry.FullName -match '^pgsql/share/([^/]+|timezone/.+|timezonesets/.+|tsearch_data/.+|extension/plpgsql[^/]*)$') {
            Export-Entry $entry $entry.FullName.Substring(6)
        }
    }
    foreach ($file in 'server_license.txt','commandlinetools_3rd_party_licenses.txt') {
        Export-Entry $pg.GetEntry("pgsql/$file") $file
    }
    @(
        "PostgreSQL 17.12 for Windows x64, distributed by EDB. $pgUrl"
        "Microsoft Visual C++ runtime libraries 14.0.33321.0, Microsoft Corporation. $vcUrl"
        'https://visualstudio.microsoft.com/license-terms/'
    ) | Set-Content -LiteralPath (Join-Path $Destination 'Sources.txt') -Encoding UTF8
} finally { $pg.Dispose() }
