param([string]$DotnetRoot = 'C:\Program Files\dotnet')
$ErrorActionPreference = 'Stop'
$repo = $PSScriptRoot
$env:DOTNET_CLI_HOME = Join-Path $repo '.build'
$env:APPDATA = Join-Path $repo '.build\AppData'
$env:NUGET_PACKAGES = Join-Path $repo '.build\packages'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$project = Join-Path $repo 'ReferenceDesk\ReferenceDesk.csproj'
& "$DotnetRoot\dotnet.exe" restore $project --configfile (Join-Path $repo 'NuGet.Config')
if ($LASTEXITCODE) { throw 'Restore failed' }
& "$DotnetRoot\dotnet.exe" build $project -c Release --no-restore
if ($LASTEXITCODE) { throw 'Build failed' }
$version = '0.1.0'
$output = Join-Path $repo "dist\ReferenceDesk-$version-win-x64"
if (Test-Path $output) { throw "Output exists: $output. Move it before rebuilding to protect portable Data." }
New-Item -ItemType Directory -Path $output -Force | Out-Null
$binary = Join-Path $repo 'ReferenceDesk\bin\Release\net11.0-windows'
Get-ChildItem $binary -File | Where-Object { $_.Extension -in '.exe','.dll','.json' } | Copy-Item -Destination $output
# Bundle the installed Microsoft runtime intact; no runtime NuGet download required.
$runtime = Join-Path $output 'runtime'
New-Item -ItemType Directory -Path "$runtime\host\fxr", "$runtime\shared\Microsoft.NETCore.App", "$runtime\shared\Microsoft.WindowsDesktop.App" -Force | Out-Null
Copy-Item "$DotnetRoot\dotnet.exe" $runtime
$runtimeVersion = Get-ChildItem "$DotnetRoot\shared\Microsoft.NETCore.App" -Directory | Where-Object { $_.Name -like '11.*' -and $_.Name -notlike '*-*' } | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1 -ExpandProperty Name
if (!$runtimeVersion) { throw 'A .NET 11 x64 desktop runtime is required on the build machine.' }
Copy-Item "$DotnetRoot\host\fxr\$runtimeVersion" "$runtime\host\fxr" -Recurse
Copy-Item "$DotnetRoot\shared\Microsoft.NETCore.App\$runtimeVersion" "$runtime\shared\Microsoft.NETCore.App" -Recurse
Copy-Item "$DotnetRoot\shared\Microsoft.WindowsDesktop.App\$runtimeVersion" "$runtime\shared\Microsoft.WindowsDesktop.App" -Recurse
@'
@echo off
setlocal
set "DOTNET_ROOT=%~dp0runtime"
set "DOTNET_ROOT_X64=%~dp0runtime"
set "DOTNET_MULTILEVEL_LOOKUP=0"
start "" "%~dp0ReferenceDesk.exe" %*
'@ | Set-Content (Join-Path $output 'Start-ReferenceDesk.cmd') -Encoding ascii
Copy-Item (Join-Path $repo 'README.md') (Join-Path $output 'README.md')
Compress-Archive -LiteralPath $output -DestinationPath "$output.zip" -CompressionLevel Optimal
Get-FileHash "$output.zip" -Algorithm SHA256 | Format-List
