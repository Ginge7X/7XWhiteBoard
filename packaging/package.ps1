param([Parameter(Mandatory)][version]$Version,[switch]$InstallerOnly)
$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot\.."
$out="dist\v$Version"
$stage=".build\stage-$Version"
New-Item -ItemType Directory -Force $stage,$out | Out-Null
$app="dist\ReferenceDesk-$Version-win-x64.exe"
if((Get-Item $app).VersionInfo.ProductVersion.Split('+')[0] -ne "$Version"){throw "Version mismatch"}
if(!$InstallerOnly){
    Copy-Item $app "$out\ReferenceDesk-$Version-Portable-x64.exe"
    Copy-Item $app "$stage\ReferenceDesk.exe"
    Compress-Archive -LiteralPath "$stage\ReferenceDesk.exe" -DestinationPath "$out\ReferenceDesk-$Version-Portable-win-x64.zip" -Force
} elseif((Get-FileHash $app).Hash -ne (Get-FileHash "$out\ReferenceDesk-$Version-Portable-x64.exe").Hash){throw "Desktop payload mismatch"}
$csc="$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$options='/nologo','/target:winexe','/platform:x64','/codepage:65001','/win32icon:ReferenceDesk\001_7X_Whiteboard.ico'
& $csc @options /define:REMOVE "/out:$stage\Uninstall.exe" packaging\Setup.cs
if($LASTEXITCODE){throw 'Uninstaller failed'}
$setup="$out\ReferenceDesk-$Version-Setup-x64.exe"
& $csc @options "/resource:$app,desktop" "/resource:$stage\Uninstall.exe,remove" "/out:$setup" packaging\Setup.cs
if($LASTEXITCODE){throw 'Installer failed'}
if(!$InstallerOnly -and $Version -ge [version]'0.8.0'){
    Compress-Archive extension\* "$out\7X-Clipper-$Version-Chrome-Edge.zip" -Force
}
Get-ChildItem $out -File | Where-Object Extension -in '.exe','.zip' | Sort-Object Name | ForEach-Object {
    (Get-FileHash $_.FullName).Hash.ToLowerInvariant()+'  '+$_.Name
} | Set-Content "$out\SHA256SUMS.txt" -Encoding ascii
