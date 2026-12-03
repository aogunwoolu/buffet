$ErrorActionPreference = 'Stop'
$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Definition
Install-ChocolateyZipPackage -PackageName 'toastie' -Url64bit 'https://github.com/aogunwoolu/toastie/releases/download/v0.1.0/Toastie-0.1.0-standalone.zip' -Checksum64 '91cb63590ede8b54194555370319f03ee55a8ddf3f5844aa766a500b73671c3e' -ChecksumType64 'sha256' -UnzipLocation $toolsDir
Install-ChocolateyShortcut -ShortcutFilePath "$([Environment]::GetFolderPath('Programs'))\Toastie.lnk" -TargetPath "$toolsDir\Toastie.exe"
