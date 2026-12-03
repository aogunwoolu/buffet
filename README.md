<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/readme/banner-dark.png">
  <img src="docs/readme/banner-light.png" alt="Buffet. One place for small Windows apps that each bring over something a Mac does well. Beside the name, Buffet's window with Chowder selected.">
</picture>

Buffet installs and updates a set of small Windows apps, each one bringing over something a Mac does well. Pick the ones you want and Buffet keeps them up to date from the tray. Each app is named after a dish, and a buffet is where they're all laid out so you can take what you like.

**[Download for Windows](https://github.com/aogunwoolu/buffet/releases/latest)** &emsp; [Website](https://buffet-apps.vercel.app) &emsp; [The apps](#the-apps) &emsp; [Using it](#using-it) &emsp; [Updates](#updates) &emsp; [Adding an app](#adding-an-app)

<br>

## The apps

| | | From the Mac | The name |
|---|---|---|---|
| <img src="https://raw.githubusercontent.com/aogunwoolu/toastie/main/docs/icon.png" width="44" alt=""> | **[Toastie](https://github.com/aogunwoolu/toastie)**<br>Screenshots and screen recording | <kbd>Cmd</kbd> <kbd>Shift</kbd> <kbd>3</kbd>, <kbd>4</kbd> and <kbd>5</kbd>, the thumbnail that waits in the corner, and Markup. Toastie uses <kbd>Ctrl</kbd> <kbd>Shift</kbd> with the same numbers. | A toastie is a cheese toastie, and you say cheese for a photo. |
| <img src="https://raw.githubusercontent.com/aogunwoolu/brisket/main/docs/icon.png" width="44" alt=""> | **[Brisket](https://github.com/aogunwoolu/brisket)**<br>Clipboard history on a shelf | The clipboard shelves Mac people install: everything you've copied, laid out as cards. Press <kbd>Ctrl</kbd> <kbd>Shift</kbd> <kbd>V</kbd>. | Brisket is served in slices. The shelf lays out what you've copied the same way, and the icon is three slices fanned out. |
| <img src="https://raw.githubusercontent.com/aogunwoolu/chowder/main/docs/icon.png" width="44" alt=""> | **[Chowder](https://github.com/aogunwoolu/chowder)**<br>Clamshell mode for laptops | A MacBook's clamshell mode: close the lid at your desk and keep working on the monitor. Unplug, and it sleeps. | Clamshell mode, clam chowder. |

The cloche on Buffet's icon is the lid that keeps a dish warm until it's served.

## Using it

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/readme/browse-dark.gif">
  <img src="docs/readme/browse-light.gif" alt="Clicking through the apps in Buffet's window: Toastie with its editor, then Brisket with its shelf, then Chowder with its window, each above what's new in it.">
</picture>
<sub>Each app's page shows the app, what's new in its latest versions, what it does, its shortcuts, what it brings over from the Mac and where its name comes from.</sub>

Buffet opens on the list of apps. Click one to read about it, then **Install**. It downloads the newest release from GitHub, puts it in `%LOCALAPPDATA%\Programs\<App>`, adds it to the Start menu and starts it.

- **Open** starts the app, or brings up its window if it's already running.
- **Release notes** opens the release on GitHub, and **Website** the app's page on [Buffet's website](https://buffet-apps.vercel.app).
- **Remove** closes the app and deletes it. Its settings and data stay on the PC, so installing it again picks up where you left off.
- Apps Buffet installs also appear in **Settings > Apps > Installed apps** and can be uninstalled from there, even after Buffet itself is gone.
- Already have an app somewhere else? Click **Find App.exe** under the Install button and Buffet updates that copy where it is. Copies that are running or start with Windows are found on their own.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/readme/flyout-dark.png">
  <img src="docs/readme/flyout-light.png" width="360" align="right" alt="Buffet's tray menu: a line saying all three apps are installed, a row for each app with its state, then Check for updates, Open Buffet and Quit.">
</picture>

Buffet lives in the tray. Click the cloche for a menu with each app and whether it's running. Clicking an app opens it, or shows it in Buffet if it isn't installed yet.

A dot on the cloche means updates are waiting.

Closing Buffet's window keeps it in the tray. Quitting it leaves the apps running.

<br clear="right">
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
- Its catalogue entry can list `features`, `keys` (shortcuts, or situations in words with `keys_title`) and `news` (what changed, by version), which make up its page in Buffet. Update `news` when a release goes out.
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

The icons are drawn by `tools/make-icons.ps1`. The pictures in this README are taken from a running Buffet by `tools/ReadmeShots`; see the top of its `Program.cs` for how to run it.

Debug builds don't move themselves to `Programs` or touch the Run key or Installed apps (set `BUFFET_REGISTER=1` to let them write Installed apps entries), and they read a few environment variables for checking the UI: `BUFFET_PREVIEW_THEME` (`light` or `dark`), `BUFFET_PREVIEW_APP` (an app id, such as `chowder`) and `BUFFET_PREVIEW_FLYOUT=1` (opens the tray menu on launch) and `BUFFET_INSTANCE` (any name: runs a second copy beside your own).

## Known limits

- An app found running or starting with Windows, rather than installed by Buffet or pointed at with **Find**, is kept up to date but isn't added to Installed apps.
- Settings stay in `%APPDATA%\Buffet` after Buffet is removed, like the apps' own settings.

## The family

Buffet is made the same way as the apps it installs, and shares their look: ink on paper, hairline borders, a dotted canvas and plain words.

## Licence

MIT. See [LICENSE](LICENSE).
