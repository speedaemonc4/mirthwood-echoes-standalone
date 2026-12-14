[CmdletBinding()]
param(
  [string]$GameDir = 'C:\SteamLibrary\steamapps\common\Mirthwood',
  [string]$LoaderZip = "$env:USERPROFILE\Downloads\BepInEx Mirthwood Pre-Configured (Windows)-1-5-4-23-2-1744307525.zip",
  [string]$Version,
  [ValidateSet('main','beta')][string]$Channel='main',
  [int]$Beta,
  [string]$PackageDirectory,
  # Build the server and companion without the game: no loader archive, game references or module.
  # The manifest declares package=server-only, and the server reports the module as unavailable.
  [switch]$ServerOnly
)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$identity=([xml](Get-Content -Raw -LiteralPath (Join-Path $root 'Directory.Build.props'))).Project.PropertyGroup
if(!$Version){$Version=$identity.Version}
$Channel=$Channel.ToLowerInvariant()
# The module, server and companion keep the numeric version (BepInEx reads it as a System.Version).
# A Beta build adds its prerelease label only to the release name, the manifest and the product version.
if($Version -cnotmatch '^[0-9]+\.[0-9]+\.[0-9]+\z'){throw "Use a numeric major.minor.patch version, not '$Version'."}
if($Channel -eq 'beta'){
  if($Beta -lt 1){throw 'A Beta package needs -Beta 1 or higher.'}
  $Release="$Version-beta.$Beta"
}else{
  if($PSBoundParameters.ContainsKey('Beta')){throw 'Only a Beta package takes -Beta.'}
  $Release=$Version
}
$work=Join-Path $root '.work'
$package=if($PackageDirectory){$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($PackageDirectory)}else{Join-Path $work 'Mirthwood-Echoes-Server'}
$loaderPrefix=''
if(!$ServerOnly){
  if(!(Test-Path -LiteralPath $LoaderZip -PathType Leaf)){throw "The verified loader archive is missing: $LoaderZip. Use -ServerOnly to build without the game module."}
  switch ((Get-FileHash -LiteralPath $LoaderZip).Hash) {
    '93DD0EB72106E42D84FCA0B35ADD863A59ABFB9A5D894D942DF4C41633CE5434' { break }
    # The published 0.9.0 package carries the same original loader. Never import its game module.
    '88CD8660B68195393AA08D04C4160F9D08C4F85074645DEB4DF3782AFE83F94D' { $loaderPrefix='Mirthwood-Echoes-Server/app/bundle/' }
    default { throw 'The supplied loader differs from the verified Mirthwood archive.' }
  }
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$loader=Join-Path $work 'loader'
$archive=$null
$payload=@()
# A previous build's game files must not remain beside a different manifest. Remove only a bundle this script wrote:
# no link or junction on the way, an Echoes manifest, and nothing it does not list. Entries are deleted one by one.
$staleBundle=Join-Path $package 'app\bundle'
if(Test-Path -LiteralPath $staleBundle){
  $refuse={param($why) throw "Refusing to clean $staleBundle because $why. Choose an empty -PackageDirectory or remove it yourself."}
  foreach($dir in $package,(Join-Path $package 'app'),$staleBundle){
    $attributes=[IO.File]::GetAttributes($dir)
    if(($attributes -band [IO.FileAttributes]::ReparsePoint) -or !($attributes -band [IO.FileAttributes]::Directory)){& $refuse "$dir is a link or not a folder"}
  }
  $bundleRoot=[IO.Path]::GetFullPath($staleBundle).TrimEnd('\')
  $manifestFile=Join-Path $bundleRoot 'manifest.json'
  if(![IO.File]::Exists($manifestFile)){& $refuse 'it has no manifest'}
  $old=try{[IO.File]::ReadAllText($manifestFile)|ConvertFrom-Json}catch{$null}
  if(!$old -or $old.id -cne $identity.ModId -or $old.package -notin $null,'full','server-only'){& $refuse 'its manifest is not an Echoes package manifest'}
  $listed=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
  [void]$listed.Add('manifest.json')
  foreach($file in @($old.files)){[void]$listed.Add([string]$file.path)}
  $files=New-Object 'Collections.Generic.List[string]'
  $dirs=New-Object 'Collections.Generic.List[string]'
  $pending=New-Object 'Collections.Generic.Stack[string]'
  $pending.Push($bundleRoot)
  while($pending.Count){
    $dir=$pending.Pop()
    $dirs.Add($dir)
    foreach($entry in [IO.Directory]::GetFileSystemEntries($dir)){
      $attributes=[IO.File]::GetAttributes($entry)
      if($attributes -band [IO.FileAttributes]::ReparsePoint){& $refuse "$entry is a link"}
      if($attributes -band [IO.FileAttributes]::Directory){$pending.Push($entry);continue}
      if(!$listed.Contains($entry.Substring($bundleRoot.Length+1).Replace('\','/'))){& $refuse "its manifest does not list $entry"}
      $files.Add($entry)
    }
  }
  foreach($file in $files){[IO.File]::SetAttributes($file,[IO.FileAttributes]::Normal);[IO.File]::Delete($file)}
  for($i=$dirs.Count-1;$i -ge 0;$i--){[IO.Directory]::Delete($dirs[$i],$false)}
}
try {
  if(!$ServerOnly){
  [IO.Directory]::CreateDirectory($loader) | Out-Null
  $archive=[IO.Compression.ZipFile]::OpenRead($LoaderZip)
  $payload=@(foreach($entry in $archive.Entries){
    if(!$entry.FullName.StartsWith($loaderPrefix,[StringComparison]::Ordinal)){continue}
    $relative=$entry.FullName.Substring($loaderPrefix.Length)
    if($relative -notmatch '^BepInEx/core/[^/]+\.dll$|^(\.doorstop_version|doorstop_config\.ini|winhttp\.dll|BepInEx/config/BepInEx\.cfg)$'){continue}
    $local=Join-Path $loader $relative
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($local)) | Out-Null
    [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$local,$true)
    $relative
  })
  # The game has one plugin path shared by all distributions. Keep the server's
  # channel, repository revision and local symbol paths out of that DLL.
  $moduleBuild=@("-p:Version=$Version","-p:InformationalVersion=$Version",
    '-p:IncludeSourceRevisionInInformationalVersion=false','-p:DebugType=None')
  dotnet build (Join-Path $root 'module') -c Release "-p:GameDir=$GameDir" "-p:LoaderCore=$loader\BepInEx\core" @moduleBuild -m:1 -p:UseSharedCompilation=false --nologo
  if($LASTEXITCODE){throw 'Module build failed.'}
  }
  dotnet publish (Join-Path $root 'server') -c Release "-p:Version=$Version" "-p:InformationalVersion=$Release" -m:1 -p:UseSharedCompilation=false -p:UseAppHost=false -o (Join-Path $package 'app') --nologo
  if($LASTEXITCODE){throw 'Server build failed.'}
  Expand-Archive -LiteralPath (Join-Path $root 'voices/Mirthwood-Echoes-Alignment-linux-x64.zip') -DestinationPath (Join-Path $package 'app') -Force
  dotnet publish (Join-Path $root 'launcher') -c Release "-p:Version=$Version" "-p:InformationalVersion=$Release" -m:1 -p:UseSharedCompilation=false -o (Join-Path $package 'launcher') --nologo
  if($LASTEXITCODE){throw 'Launcher build failed.'}
  $bundle=Join-Path $package 'app\bundle'
  $modulePath='BepInEx/plugins/MirthwoodEchoes/Mirthwood.Echoes.dll'
  $voicesPath='BepInEx/plugins/MirthwoodEchoes/Mirthwood-Echoes-Voices.zip'
  $cast=Get-Content -Raw -LiteralPath (Join-Path $root 'voices/cast.json') | ConvertFrom-Json
  $referencePaths=@((@($cast.voices.id)+'narrator') | ForEach-Object { "BepInEx/plugins/MirthwoodEchoes/Voices/$_.wav" })
  $gamePaths=if($ServerOnly){@()}else{$payload+$modulePath}
  $manifest=@(foreach($path in (@($gamePaths)+@($voicesPath)+$referencePaths)){
    $target=Join-Path $bundle $path
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
    $source=if($path -eq $modulePath){Join-Path $root 'module\bin\Release\net472\Mirthwood.Echoes.dll'}elseif($path -eq $voicesPath){Join-Path $root 'voices\Mirthwood-Echoes-Voices.zip'}elseif($path -in $referencePaths){Join-Path $root ('voices/references/'+[IO.Path]::GetFileName($path))}else{Join-Path $loader $path}
    [IO.File]::Copy($source,$target,$true)
    $kind=if($path -eq $modulePath){'module'}elseif($path -eq $voicesPath -or $path -in $referencePaths){'voices'}elseif($path -in 'doorstop_config.ini','BepInEx/config/BepInEx.cfg'){'default'}else{'loader'}
    [ordered]@{path=$path;sha256=(Get-FileHash -LiteralPath $target).Hash;kind=$kind}
  })
  $json=[ordered]@{id=$identity.ModId;name=$identity.Product;version=$Version;channel=$Channel;release=$Release;package=$(if($ServerOnly){'server-only'}else{'full'});files=$manifest}|ConvertTo-Json -Depth 5
  [IO.File]::WriteAllText((Join-Path $bundle 'manifest.json'),$json)
}finally{if($archive){$archive.Dispose()}}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'install-service.sh') -Destination $package -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'web-control.py') -Destination (Join-Path $package 'app/web-control.py') -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'echoes-runtime.py') -Destination (Join-Path $package 'app/echoes-runtime.py') -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'upgrade-identity.py') -Destination $package -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Update-Server.ps1') -Destination $package -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Test-Game.ps1') -Destination $package -Force
Copy-Item -LiteralPath (Join-Path $root 'README.md') -Destination $package -Force
$kind=if($ServerOnly){'server-only, no game module'}else{'full'}
Write-Output "Built $($identity.Product) $Release ($Channel, $kind) at $package"
