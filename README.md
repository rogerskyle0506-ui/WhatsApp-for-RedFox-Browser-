# WhatsApp Tray for r3dfox (Windows 7)

A self-contained r3dfox / Firefox add-on and Windows 7 system tray helper that keeps **WhatsApp Web** running quietly in the background and pops up clean **Windows 7 corner toast notifications** showing your incoming text messages.

## What's Inside This Folder

- `.github/workflows/build-release.yml` — GitHub Actions workflow that automatically builds your `.xpi` add-on and all-in-one Windows 7 `WhatsApp-r3dfox-Setup.exe` installer.
- `extension/` — The r3dfox / Firefox browser add-on (toolbar button, notification hook, settings menu).
- `native-host/` — The lightweight Windows 7 background helper that hides r3dfox into the system tray and draws corner toast popups.
- `launcher/` — Desktop shortcut / Windows startup launcher for WhatsApp on r3dfox.
- `installer/` — Builds the single all-in-one `WhatsApp-r3dfox-Setup.exe` setup wizard.
- `assets/` — Custom green WhatsApp Tray icon (`app.ico`).
- `build-local.bat` — Optional script if you ever want to build directly on your PC without GitHub.

## Step 1: Upload to GitHub & Build the EXE

1. Unzip `WhatsApp-r3dfox-Tray.zip` on your computer.
2. Create a new empty repository on GitHub (for example `whatsapp-r3dfox-tray`).
3. Click **uploading an existing file** on GitHub, open the `WhatsApp-r3dfox-Tray` folder, select **everything inside it** (including the `.github` folder), and drag-and-drop it into GitHub.
4. Click **Commit changes**.
5. Open the **Actions** tab at the top of your GitHub repository:
   - The build starts automatically on every push!
   - When the green checkmark appears, click the workflow run and download **`WhatsApp-r3dfox-Windows7-Installer`** under **Artifacts** — OR click **Run workflow** to automatically publish a **Release** on your repository's right-hand **Releases** panel.

## Step 2: Install on Windows 7

1. Double-click **`WhatsApp-r3dfox-Setup.exe`**.
2. Confirm it found your `r3dfox.exe` (or click **Browse...** if you use a portable folder).
3. Click **Install & Open Add-on**.
4. r3dfox will open and ask to add **WhatsApp Tray for r3dfox** — click **Add**.
5. Sign in at `https://web.whatsapp.com`, allow notifications in WhatsApp Web (**Settings -> Notifications -> Show previews**), and click the green **W** button on your r3dfox toolbar!
   - Click **Send Test Toast Popup** to test your Windows 7 corner notification right away.
   - Click **Hide to System Tray** (or just click the normal Minimize `-` button) to tuck r3dfox down next to the clock while receiving live text popups.
   - Click any toast popup or the green tray icon to jump straight back to your WhatsApp chat.
