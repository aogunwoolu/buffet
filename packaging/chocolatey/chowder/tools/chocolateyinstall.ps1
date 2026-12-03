$ErrorActionPreference = 'Stop'
$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Definition
Install-ChocolateyZipPackage -PackageName 'chowder' -Url64bit 'https://github.com/aogunwoolu/chowder/releases/download/v0.2.0/Chowder-0.2.0-standalone.zip' -Checksum64 'beafcb89f8ff62081f86e238ff37c6fe2066c504f231b17b57e1a1c4a77d195b' -ChecksumType64 'sha256' -UnzipLocation $toolsDir
Install-ChocolateyShortcut -ShortcutFilePath "$([Environment]::GetFolderPath('Programs'))\Chowder.lnk" -TargetPath "$toolsDir\Chowder.exe"
