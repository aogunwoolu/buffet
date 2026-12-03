// Writes the winget, Scoop and Chocolatey manifests for Buffet and the apps from their latest GitHub releases.
// Run from the buffet repo: node packaging/make-manifests.mjs
// Each release must carry Name-x.y.z.exe and Name-x.y.z-standalone.zip, with GitHub's SHA-256 digests.
import { mkdirSync, writeFileSync, rmSync } from 'node:fs';
import { execFileSync } from 'node:child_process';

const SITE = 'https://buffet-apps.vercel.app';
const PUBLISHER = 'Abi Ogunwoolu';
const ID = 'AbiOgunwoolu';

const apps = [
  {
    name: 'Buffet', repo: 'buffet', page: `${SITE}/`,
    short: 'Installs and updates small Windows apps that bring over what a Mac does well.',
    long: 'Buffet installs Toastie, Brisket and Chowder from one small download and keeps them up to date from the tray. Each app brings over something a Mac does well: screenshots with Ctrl+Shift+4, a clipboard history shelf and clamshell mode for laptops.',
    tags: ['app-installer', 'updater', 'tray', 'mac', 'utilities'],
  },
  {
    name: 'Toastie', repo: 'toastie', page: `${SITE}/toastie`,
    short: 'Mac-style screenshots and screen recording: Ctrl+Shift+3, 4 and 5, markup, and MP4 or GIF recording.',
    long: 'Toastie captures an area, a window, the whole screen or a scrolling page, puts the result on the clipboard and leaves a thumbnail in the corner. It has an editor with arrows, text, blur and step numbers, pins, text recognition, and screen recording to MP4 or GIF with an editor afterwards.',
    tags: ['screenshot', 'screen-recorder', 'annotation', 'ocr', 'gif'],
  },
  {
    name: 'Brisket', repo: 'brisket', page: `${SITE}/brisket`,
    short: 'Clipboard history on a shelf: Ctrl+Shift+V opens everything you copied, searchable.',
    long: 'Brisket keeps everything you copy (text, links, images, files, code and colours) and lays it out as a shelf of cards along the bottom of the screen. Search it, paste in two keystrokes, keep pinboards that sync through OneDrive, and paste several things in order with a paste stack.',
    tags: ['clipboard', 'clipboard-manager', 'clipboard-history', 'productivity'],
  },
  {
    name: 'Chowder', repo: 'chowder', page: `${SITE}/chowder`,
    short: 'Clamshell mode for Windows laptops: keep working on a monitor with the lid closed.',
    long: 'Chowder keeps a laptop running with the lid closed while an external monitor is connected, and sleeps it a few seconds after the last monitor is unplugged, the way a MacBook does. It has a battery guard, keep awake, and lets the keyboard on your dock wake the laptop.',
    tags: ['laptop', 'clamshell', 'external-monitor', 'power', 'lid'],
  },
];

const gh = args => JSON.parse(execFileSync('gh', args, { encoding: 'utf8' }));
const yaml = obj => Object.entries(obj).map(([k, v]) =>
  Array.isArray(v) ? `${k}:\n${v.map(x => `- ${x}`).join('\n')}` : `${k}: ${v}`).join('\n') + '\n';
const q = s => `"${s.replace(/"/g, '\\"')}"`;

for (const a of apps) {
  const r = gh(['api', `repos/aogunwoolu/${a.repo}/releases/latest`]);
  const v = r.tag_name.replace(/^v/, '');
  const asset = n => r.assets.find(x => x.name === n) || (() => { throw new Error(`${a.name} ${v}: no ${n}`); })();
  const exe = asset(`${a.name}-${v}.exe`), zip = asset(`${a.name}-${v}-standalone.zip`);
  const sha = x => x.digest.replace('sha256:', '');
  const id = `${ID}.${a.name}`;
  const date = r.published_at.slice(0, 10);
  const lower = a.name.toLowerCase();

  // winget: manifests/<first letter>/<publisher>/<name>/<version>/
  const dir = `packaging/winget/manifests/${ID[0].toLowerCase()}/${ID}/${a.name}/${v}`;
  rmSync(`packaging/winget/manifests/${ID[0].toLowerCase()}/${ID}/${a.name}`, { recursive: true, force: true });
  mkdirSync(dir, { recursive: true });
  const head = `# yaml-language-server: $schema=https://aka.ms/winget-manifest.%s.1.6.0.schema.json\n\n`;
  writeFileSync(`${dir}/${id}.yaml`, head.replace('%s', 'version') + yaml({
    PackageIdentifier: id, PackageVersion: v, DefaultLocale: 'en-GB', ManifestType: 'version', ManifestVersion: '1.6.0' }));
  writeFileSync(`${dir}/${id}.installer.yaml`, head.replace('%s', 'installer') +
`PackageIdentifier: ${id}
PackageVersion: ${v}
MinimumOSVersion: 10.0.19041.0
InstallerType: portable
Commands:
- ${lower}
Dependencies:
  PackageDependencies:
  - PackageIdentifier: Microsoft.DotNet.DesktopRuntime.10
ReleaseDate: ${date}
Installers:
- Architecture: x64
  InstallerUrl: ${exe.browser_download_url}
  InstallerSha256: ${sha(exe).toUpperCase()}
ManifestType: installer
ManifestVersion: 1.6.0
`);
  writeFileSync(`${dir}/${id}.locale.en-GB.yaml`, head.replace('%s', 'defaultLocale') +
`PackageIdentifier: ${id}
PackageVersion: ${v}
PackageLocale: en-GB
Publisher: ${PUBLISHER}
PublisherUrl: https://github.com/aogunwoolu
PublisherSupportUrl: https://github.com/aogunwoolu/${a.repo}/issues
Author: ${PUBLISHER}
PackageName: ${a.name}
PackageUrl: ${a.page}
License: MIT
LicenseUrl: https://github.com/aogunwoolu/${a.repo}/blob/main/LICENSE
Copyright: Copyright (c) 2026 ${PUBLISHER}
ShortDescription: ${q(a.short)}
Description: ${q(a.long)}
Moniker: ${lower}
Tags:
${['windows', ...a.tags].map(t => `- ${t}`).join('\n')}
ReleaseNotesUrl: ${r.html_url}
ManifestType: defaultLocale
ManifestVersion: 1.6.0
`);

  // Scoop: the standalone build, so it needs nothing else; checkver and autoupdate follow new releases
  mkdirSync('packaging/scoop/bucket', { recursive: true });
  writeFileSync(`packaging/scoop/bucket/${lower}.json`, JSON.stringify({
    version: v,
    description: a.short,
    homepage: a.page,
    license: 'MIT',
    architecture: { '64bit': { url: zip.browser_download_url, hash: sha(zip) } },
    bin: `${a.name}.exe`,
    shortcuts: [[`${a.name}.exe`, a.name]],
    checkver: { github: `https://github.com/aogunwoolu/${a.repo}` },
    autoupdate: { architecture: { '64bit': { url: `https://github.com/aogunwoolu/${a.repo}/releases/download/v$version/${a.name}-$version-standalone.zip` } } },
  }, null, 4) + '\n');

  // Chocolatey: downloads the standalone zip with its checksum; nothing else to install
  const cdir = `packaging/chocolatey/${lower}`;
  mkdirSync(`${cdir}/tools`, { recursive: true });
  writeFileSync(`${cdir}/${lower}.nuspec`, `<?xml version="1.0" encoding="utf-8"?>
<package xmlns="http://schemas.microsoft.com/packaging/2015/06/nuspec.xsd">
  <metadata>
    <id>${lower}</id>
    <version>${v}</version>
    <title>${a.name}</title>
    <authors>${PUBLISHER}</authors>
    <owners>${PUBLISHER}</owners>
    <projectUrl>${a.page}</projectUrl>
    <projectSourceUrl>https://github.com/aogunwoolu/${a.repo}</projectSourceUrl>
    <bugTrackerUrl>https://github.com/aogunwoolu/${a.repo}/issues</bugTrackerUrl>
    <licenseUrl>https://github.com/aogunwoolu/${a.repo}/blob/main/LICENSE</licenseUrl>
    <requireLicenseAcceptance>false</requireLicenseAcceptance>
    <iconUrl>https://raw.githubusercontent.com/aogunwoolu/${a.repo}/main/docs/icon.png</iconUrl>
    <releaseNotes>${r.html_url}</releaseNotes>
    <tags>windows ${a.tags.join(' ')}</tags>
    <summary>${a.short}</summary>
    <description>${a.long}</description>
  </metadata>
  <files><file src="tools\\**" target="tools" /></files>
</package>
`);
  writeFileSync(`${cdir}/tools/chocolateyinstall.ps1`, `$ErrorActionPreference = 'Stop'
$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Definition
Install-ChocolateyZipPackage -PackageName '${lower}' -Url64bit '${zip.browser_download_url}' -Checksum64 '${sha(zip)}' -ChecksumType64 'sha256' -UnzipLocation $toolsDir
Install-ChocolateyShortcut -ShortcutFilePath "$([Environment]::GetFolderPath('Programs'))\\${a.name}.lnk" -TargetPath "$toolsDir\\${a.name}.exe"
`);
  writeFileSync(`${cdir}/tools/chocolateyuninstall.ps1`, `Remove-Item "$([Environment]::GetFolderPath('Programs'))\\${a.name}.lnk" -ErrorAction SilentlyContinue
`);
  writeFileSync(`${cdir}/tools/VERIFICATION.txt`, `VERIFICATION
The package downloads ${zip.name} from the project's own GitHub release:
${zip.browser_download_url}
SHA-256: ${sha(zip)} (published by GitHub with the release)
`);
  console.log(`${a.name} ${v}: winget, scoop and chocolatey written`);
}
