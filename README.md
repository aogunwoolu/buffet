<img src="docs/icon.png" width="72" alt="Buffet icon: a white serving cloche on a black tile">

# Buffet

Installs and updates a set of small Windows apps that each bring over something a Mac does well. Pick the ones you want, and Buffet keeps them up to date from the tray.

<img src="docs/screenshot.png" width="760" alt="Buffet's window: the apps listed on the left, Chowder's details and screenshot on a dotted canvas on the right">

## The apps

Each app is named after a dish, and a buffet is where they're laid out together so you can take what you like.

| | Does | From the Mac | The name |
|---|---|---|---|
| [**Toastie**](https://github.com/aogunwoolu/toastie) | Screenshots and screen recording | Cmd+Shift+3, 4 and 5, the thumbnail in the corner, and Markup. Toastie uses **Ctrl+Shift** with the same numbers. | A toastie is a cheese toastie, and you say cheese for a photo. |
| [**Brisket**](https://github.com/aogunwoolu/brisket) | Clipboard history on a shelf | The clipboard shelves Mac people install. Press **Ctrl+Shift+V**. | Brisket is served in slices. The shelf lays out what you've copied the same way, and the icon is three slices fanned out. |
| [**Chowder**](https://github.com/aogunwoolu/chowder) | Clamshell mode for laptops | A MacBook's clamshell mode: close the lid at your desk and keep working on the monitor. | Clamshell mode, clam chowder. |

The cloche on Buffet's icon is the lid that keeps a dish warm until it's served.

## Using it

Buffet opens on the list of apps. Click one to read about it, then **Install**. It downloads the newest release from GitHub, puts it in `%LOCALAPPDATA%\Programs\<App>`, adds it to the Start menu and starts it.

- **Open** starts the app, or brings up its window if it's already running.
- **Release notes** opens the release on GitHub.
- **Remove** closes the app and deletes it. Its settings and data stay on the PC, so installing it again picks up where you left off.
- Apps Buffet installs also appear in **Settings > Apps > Installed apps**, and can be uninstalled from there. That works even after Buffet itself is gone.
- Already have an app somewhere else? Click **Find App.exe** under the Install button and Buffet will update that copy where it is. Copies that are running or set to start with Windows are found on their own.

Buffet lives in the tray. Click the cloche for a menu with each app, its state and **Check for updates**. A dot on the cloche means updates are waiting.

## Updates

Once a day Buffet asks GitHub for each app's latest release. With **Install updates automatically** on (the default), it installs them straight away:

- An app that isn't running is replaced.
- An app that is running carries on. Windows won't let a running exe be overwritten, but it will let it be renamed, so the old file is moved aside as `App.exe.old` and the new one takes its name. The next time the app starts it's the new version. Buffet says so in its window and offers **Restart**.

Each download is checked against the SHA-256 that GitHub publishes for it before it replaces anything.

Buffet uses the small builds when the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) is installed, and the standalone builds when it isn't.

Buffet updates itself the same way, and restarts into the new version when its window isn't open.

While Buffet is checking, the apps don't: Toastie and Chowder skip their own update check and note, so you only hear about an update once. If Buffet is removed or **Check for updates** is turned off, they go back to checking for themselves.

## Install

Download the latest build from [Releases](https://github.com/aogunwoolu/buffet/releases):

- `Buffet-x.y.z.exe` is small and needs the .NET 10 Desktop Runtime.
- `Buffet-x.y.z-standalone.zip` is larger and runs without installing anything else.

Run it from wherever it downloaded to. On the first run it copies itself to `%LOCALAPPDATA%\Programs\Buffet`, adds itself to the Start menu and to Installed apps, and starts from there, so you can delete the download.

To remove Buffet, uninstall it from **Installed apps** or click **Remove Buffet** at the bottom of its window. It asks whether the apps should go too; by default they stay and keep working.

The only network traffic is to GitHub: the release list for each app, the catalogue, and the downloads you ask for. **Check for updates** turns the daily check off.

## Adding an app

The list of apps is [`catalogue.json`](catalogue.json). Buffet fetches it from this repository with each check, so a new app shows up without a new Buffet. A copy is built into Buffet for the first run.

An app can join if it follows the family's conventions:

- Its releases are tagged `vX.Y.Z` and carry `Name-X.Y.Z.exe` and `Name-X.Y.Z-standalone.zip`. The release workflow in each repository already does this.
- It holds a mutex named `Local\Name.SingleInstance` while it runs, and a second start brings its window forward.
- It writes its **Start with Windows** entry to `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` under its own name.
- It has `docs/icon.png`, and optionally a screenshot named in the catalogue.
- It quits cleanly when the event `Local\Name.Quit` is set. Buffet uses it to restart or remove an app, and waits up to 30 s for it. An app that doesn't listen is ended straight away.
- Optionally, it skips its own update check while `HKCU\Software\Buffet\Updates` has a value named after it that points to an existing file. Buffet writes that value while it's checking for the app.

## Releasing

Push a version tag and GitHub Actions builds both exes and publishes the release:

```powershell
git tag v0.1.0
git push origin v0.1.0
```

Settings are stored in `%APPDATA%\Buffet\settings.json` and the log in `%APPDATA%\Buffet\buffet.log`. Downloads, the fetched catalogue and pictures are cached in `%LOCALAPPDATA%\Buffet`.

## Build

Requires the .NET 10 SDK on Windows 10 or 11.

```powershell
dotnet build src/Buffet
dotnet publish src/Buffet -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

The icons are drawn by `tools/make-icons.ps1`. `tools/shot.ps1` starts a Debug build and saves a picture of its window.

Debug builds don't move themselves to `Programs` or touch the Run key or Installed apps (set `BUFFET_REGISTER=1` to let them write Installed apps entries), and they read a few environment variables for checking the UI: `BUFFET_PREVIEW_THEME` (`light` or `dark`), `BUFFET_PREVIEW_APP` (an app id, such as `chowder`) and `BUFFET_PREVIEW_FLYOUT=1` (opens the tray menu on launch).

## Known limits

- An app found running or starting with Windows, rather than installed by Buffet or pointed at with **Find**, is kept up to date but isn't added to Installed apps.
- Settings stay in `%APPDATA%\Buffet` after Buffet is removed, like the apps' own settings.

## Licence

MIT. See [LICENSE](LICENSE).
