param([string]$DotnetRoot = 'C:\Program Files\dotnet')
$ErrorActionPreference = 'Stop'
$repo = $PSScriptRoot
$env:DOTNET_CLI_HOME = Join-Path $repo '.build'
$env:APPDATA = Join-Path $repo '.build\AppData'
$env:NUGET_PACKAGES = Join-Path $repo '.build\packages'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$project = Join-Path $repo 'ReferenceDesk\ReferenceDesk.csproj'
$version = '0.8.0'
$output = Join-Path $repo 'dist'
$staging = Join-Path $repo '.build\publish'
$exe = Join-Path $output "ReferenceDesk-$version-win-x64.exe"
if (Test-Path $exe) { throw "Release exists: $exe. Archive it explicitly before rebuilding." }
& "$DotnetRoot\dotnet.exe" restore $project -r win-x64 -p:SelfContained=true -p:PublishSingleFile=true --configfile (Join-Path $repo 'NuGet.Config') --use-lock-file -p:NuGetAudit=false
if ($LASTEXITCODE) { throw 'Restore failed' }
& "$DotnetRoot\dotnet.exe" publish $project -c Release -r win-x64 --self-contained true --no-restore -p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -o $staging
if ($LASTEXITCODE) { throw 'Publish failed' }
New-Item -ItemType Directory -Path $output -Force | Out-Null
Copy-Item (Join-Path $staging 'ReferenceDesk.exe') $exe
Get-FileHash $exe -Algorithm SHA256 | Format-List
