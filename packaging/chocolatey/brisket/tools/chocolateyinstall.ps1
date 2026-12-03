$ErrorActionPreference = 'Stop'
$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Definition
Install-ChocolateyZipPackage -PackageName 'brisket' -Url64bit 'https://github.com/aogunwoolu/brisket/releases/download/v0.3.0/Brisket-0.3.0-standalone.zip' -Checksum64 '5ab1246654495bb59bf801bb615e29f07c5d1789260f39b7f2131a12ab38b6d5' -ChecksumType64 'sha256' -UnzipLocation $toolsDir
Install-ChocolateyShortcut -ShortcutFilePath "$([Environment]::GetFolderPath('Programs'))\Brisket.lnk" -TargetPath "$toolsDir\Brisket.exe"
