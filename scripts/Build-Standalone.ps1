[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Receipt,
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][string]$SpeechCache,
    [string]$DatabaseArchive,
    [string]$RuntimeArchive,
    [string]$PublishedPackage
)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$Receipt=(Get-Item -LiteralPath $Receipt).FullName
$validated=Join-Path (Split-Path $Receipt) 'Mirthwood-Echoes-Server'
$report=Get-Content -Raw -LiteralPath $Receipt | ConvertFrom-Json
$Destination=[IO.Path]::GetFullPath($Destination)
if(Test-Path -LiteralPath $Destination){throw 'Choose a new standalone output directory.'}
function Confirm-Source {
    $head=git -C $root rev-parse HEAD
    if($LASTEXITCODE -or $head -ne $report.head){throw 'Validate this exact commit first.'}
    $dirty=git -C $root status --porcelain
    if($LASTEXITCODE -or $dirty){throw 'Commit changes before building a standalone package.'}
}
Confirm-Source
python (Join-Path $PSScriptRoot 'validate-change.py') verify-package $Receipt $validated
if($LASTEXITCODE -or $report.package.kind -ne 'full'){throw 'A validated full package is required.'}
$version=$report.package.version
$name="Mirthwood-Echoes-Standalone-$($report.package.release)-win-x64"
$package=Join-Path $Destination $name
$app=Join-Path $package 'app'
$speech=Join-Path $Destination 'speech-input'
$database=Join-Path $package 'postgres'
& (Join-Path $PSScriptRoot 'standalone/database/Build-Database.ps1') -Destination $database -Archive $DatabaseArchive -RuntimeArchive $RuntimeArchive
python (Join-Path $PSScriptRoot 'standalone/speech/prepare.py') --output $speech --cache $SpeechCache
if($LASTEXITCODE){throw 'Speech preparation failed.'}
$common=@('-c','Release','-r','win-x64','--self-contained','true','--nologo','-m:1',
    '-p:UseSharedCompilation=false','-p:EchoesStandalone=true','-p:DebugType=None',
    "-p:Version=$version","-p:InformationalVersion=$($report.package.release)")
dotnet publish (Join-Path $root 'server') @common "-p:EchoesSpeechDir=$speech" -o $app
if($LASTEXITCODE){throw 'Standalone server publish failed.'}
dotnet publish (Join-Path $root 'launcher') @common -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o $package
if($LASTEXITCODE){throw 'Standalone companion publish failed.'}
Copy-Item -LiteralPath (Join-Path $root 'launcher/mirthwood-echoes.ico') -Destination $package -Force
foreach($dir in 'alignment','bundle'){
    Copy-Item -LiteralPath (Join-Path $validated "app/$dir") -Destination $app -Recurse
}
# The released DLL and a rebuild with a different source revision have distinct hashes.
# Preserve the existing Steam installation byte for byte when the game source is identical.
$manifestPath=Join-Path $app 'bundle/manifest.json'
$manifest=Get-Content -Raw -LiteralPath $manifestPath | ConvertFrom-Json
if($PublishedPackage){
    if($version -ne '0.9.0' -or (Get-FileHash -LiteralPath $PublishedPackage).Hash -ne '88CD8660B68195393AA08D04C4160F9D08C4F85074645DEB4DF3782AFE83F94D'){
        throw 'Expected the published 0.9.0 archive.'
    }
    git -C $root diff --quiet v0.9.0 HEAD -- module shared Directory.Build.props
    if($LASTEXITCODE){throw 'The game source changed. Use the newly validated DLL instead.'}
    $module=$manifest.files | Where-Object kind -eq 'module'
    $archive=[IO.Compression.ZipFile]::OpenRead($PublishedPackage)
    try{
        $entry=$archive.GetEntry("Mirthwood-Echoes-Server/app/bundle/$($module.path)")
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,(Join-Path $app "bundle/$($module.path)"),$true)
    }finally{$archive.Dispose()}
    $module.sha256='B1620C80490EF48CB36F35C89E1204A942D4C1AE678D8F46C7C880C9E50271F1'
    [IO.File]::WriteAllText($manifestPath,($manifest|ConvertTo-Json -Depth 5))
}
foreach($file in $manifest.files){
    if((Get-FileHash -LiteralPath (Join-Path $app "bundle/$($file.path)")).Hash -ne $file.sha256){
        throw "Game payload mismatch for $($file.path)"
    }
}
Copy-Item -LiteralPath (Join-Path $root 'docs/Standalone.md') -Destination (Join-Path $package 'HOW TO INSTALL - READ ME FIRST.txt')
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination $package
$notices=Join-Path $package 'notices'
[IO.Directory]::CreateDirectory($notices) | Out-Null
$nuget=if($env:NUGET_PACKAGES){$env:NUGET_PACKAGES}else{Join-Path $HOME '.nuget/packages'}
$dotnet=Split-Path (Get-Command dotnet).Source
foreach($file in 'LICENSE.txt','ThirdPartyNotices.txt'){
    Copy-Item -LiteralPath (Join-Path $dotnet $file) -Destination (Join-Path $notices "dotnet-$file")
}
foreach($file in 'LICENSE.txt','NOTICE.txt'){
    Copy-Item -LiteralPath (Join-Path $nuget "microsoft.web.webview2/1.0.4314.35/$file") -Destination (Join-Path $notices "webview2-$file")
}
Copy-Item -LiteralPath (Join-Path $nuget 'npgsql/8.0.9/npgsql.nuspec') -Destination $notices
Confirm-Source
$zip="$package.zip"
[IO.Compression.ZipFile]::CreateFromDirectory($package,$zip,[IO.Compression.CompressionLevel]::Optimal,$true)
$archive=[IO.Compression.ZipFile]::OpenRead($zip)
try{
    $files=@(Get-ChildItem -LiteralPath $package -Recurse -Force -File)
    if($archive.Entries.Count -ne $files.Count){throw 'Unexpected standalone ZIP entries.'}
    foreach($file in $files){
        $relative=[IO.Path]::GetRelativePath($Destination,$file.FullName).Replace('\','/')
        $stream=$archive.GetEntry($relative).Open()
        try{if((Get-FileHash -InputStream $stream).Hash -ne (Get-FileHash -LiteralPath $file.FullName).Hash){throw "ZIP mismatch for $relative"}}
        finally{$stream.Dispose()}
    }
}finally{$archive.Dispose()}
$hash=(Get-FileHash -LiteralPath $zip).Hash
[ordered]@{commit=$report.head;validatedRun=$report.runId;moduleSha256=($manifest.files | Where-Object kind -eq 'module').sha256;
    fileCount=$files.Count;bytes=(Get-Item -LiteralPath $zip).Length;sha256=$hash;archive=$zip} |
    ConvertTo-Json | Tee-Object -FilePath (Join-Path $Destination 'standalone.json')
