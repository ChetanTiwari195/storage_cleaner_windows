# Storage Analyzer & Cleaner

An offline, lightweight Windows desktop utility built with **C# + WPF (.NET Framework 4.8)** to analyze disk usage, categorize files safely using configurable JSON rules, and move unnecessary items to the **Windows Recycle Bin**.

## Features

- **Drive & Folder Selection:** Inspect available local/removable drives (`C:`, `D:`, `E:`, etc.) with total, used, and free space, or browse to any specific folder.
- **Fast Recursive Scanner:**
  - Scans asynchronously in the background with bounded parallel workers and live progress.
  - Calculates folder sizes bottom-up (no double-counting) and sorts largest items first.
  - Handles Windows paths longer than 260 characters via Win32 extended-path APIs.
  - Skips symbolic links and directory junctions (`ReparsePoint`) to prevent loops and duplicate totals, and logs inaccessible directories without aborting.
- **Rule-Based Categorization (`rules.json`):**
  - Categories: `Temporary`, `Cache`, `Logs`, `Downloads`, `System`, `Application`, `EmptyFolder`, `UserData`, and `Unknown`.
  - Three safety levels:
    - **Safe Candidate:** Known temp, cache, or log/crash-dump locations (selectable).
    - **Review Required:** User files, downloads, empty folders outside system/app paths, or loose `.tmp`/`.log`/`.cache` extensions outside known folders (manual selection).
    - **Protected:** Windows OS paths (`C:\Windows`), `Program Files`, `Program Files (x86)`, boot/recovery paths, application directories, and protected system extensions (selection disabled and deletion blocked).
- **Storage Explorer & Treemap:**
  - Expandable folder tree sorted by size alongside file listings, plus **Rescan Folder** for targeted updates.
  - Interactive squarified **Treemap** visualization with click-to-drill-down and hover tooltips.
  - Search by filename/path, filter by safety level, bulk-select safe items or selectable items in view, open item location in Windows Explorer, and view real-time selected item count and size.
- **Duplicate File Finder:**
  - Two-stage size + SHA-256 partial/full hashing (`Duplicates`) to detect exact copies among non-protected files, with **Select Extra Copies (Keep Oldest)** for quick review.
- **Incremental Rescan, Export & History:**
  - **Rescan Changed** checks directory timestamps and rescans only modified subtrees.
  - **Export** scan results to CSV or JSON.
  - Saves settings, **Scan History** (with **Scan Again**), and **Cleanup History** offline under `%LOCALAPPDATA%\StorageCleaner`.

---

## Prerequisites

- **OS:** Windows 10 or Windows 11 (x64)
- **Build Tools:** Built-in Windows .NET Framework 4.8 MSBuild (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe`) — no separate Visual Studio or .NET SDK download required.

---

## Setup & Build

1. Open PowerShell in the repository root (`d:\storage_cleaner`):

```powershell
cd d:\storage_cleaner
```

2. Build the solution (`StorageCleaner.Core`, `StorageCleaner.App`, and `StorageCleaner.Tests`) and run the unit tests:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Configuration Release -RunTests
```

3. Build and immediately launch the desktop app:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Configuration Release -LaunchApp
```

Or run the compiled executable directly at:
`src\StorageCleaner.App\bin\Release\StorageCleaner.exe`

*(Note: `build.ps1` intentionally runs single-node MSBuild without `/m` so it works reliably across restricted environments as well as standard terminals.)*

---

## Building the Distributable Installer

Generate the standalone Windows installer (`dist\StorageCleaner-Setup.exe`) and portable archive (`dist\StorageCleaner-Portable-v1.0.0.zip`), and run an isolated install/launch/uninstall verification:

```powershell
powershell -ExecutionPolicy Bypass -File .\build-installer.ps1 -VerifyInstaller
```

### Installing & Distributing

- **Standard Installer (`dist\StorageCleaner-Setup.exe`):**
  - Single-file self-extracting setup wizard with no external dependencies.
  - Installs per-user by default to `%LOCALAPPDATA%\Programs\StorageCleaner` (no admin UAC prompt needed), or any custom folder you choose.
  - Creates optional Desktop & Start Menu shortcuts, registers **Storage Analyzer & Cleaner** in Windows **Apps & Features**, preserves any existing `Config\rules.json` on upgrades, and includes `Uninstall.exe`.
  - Supports unattended/silent install & uninstall via `--silent --dir "<path>"` and `--uninstall --silent`.
- **Portable ZIP (`dist\StorageCleaner-Portable-v1.0.0.zip`):**
  - Extract anywhere and run `StorageCleaner.exe` directly with no installation.

---

## How to Use

1. **Choose a Target (`Drives & Target`)**
   - Review drive cards showing total, used, and free space, then click **Scan Drive**.
   - Or click **Browse...** in the top bar (or type a path in **Target**) and click **Scan Target** to scan a specific folder.
   - Click **Cancel Scan** at any time to stop an in-progress scan.

2. **Review Overview (`Dashboard`)**
   - Check total scanned size, safe recoverable space, scanned file/folder counts, category-wise storage distribution bars, **Top 10 Largest Files**, and **Top 10 Largest Folders**.

3. **Explore, Visualize & Select Items**
   - **Storage Explorer:** Expand folders on the left tree (sorted largest first), click **Rescan Folder** to refresh a subtree, and inspect or check files/subfolders on the right.
   - **Treemap:** Click any folder tile to drill down into nested storage usage; use **Up One Level** or **Reset to Root** to navigate back.
   - **Duplicates:** Set a minimum file size (MB), click **Find Duplicates (SHA-256)**, and optionally click **Select Extra Copies (Keep Oldest)** to queue redundant copies for review.
   - **Category Views:** Switch to **Temporary Files**, **Cache Files**, **Logs & Dumps**, **Empty Folders**, **Large Files**, or **Large Folders**.
   - **Protected Files:** Read-only view of system and application files that are locked from selection.
   - Use the search box, safety filter (`All`, `Safe Candidate`, `Review Required`, `Protected`), **Select Safe Candidates**, **Select All Selectable**, **Clear Selection**, **Open** (reveals the item in Windows Explorer), **Rescan Changed**, and **Export** (CSV or JSON).

4. **Clean Up Safely**
   - Verify the **Selected** item count and size in the top-right action bar.
   - Click **Move to Recycle Bin** and confirm the prompt.
   - Review the **Cleanup Summary** page for per-item results (succeeded, blocked/failed, skipped, and total space reclaimed) and **History** for past scan and cleanup runs.

---

## Customizing Settings & Classification Rules

All thresholds, safety settings, and classification rules are editable directly in the **Settings & Rules** UI (backed locally by `rules.json` and `settings.json`):

1. Open **Settings & Rules** in the app sidebar.
2. Adjust thresholds (**Large File Threshold**, **Large Folder Threshold**, **Parallel Scanner Workers**) and confirmation preferences.
3. Use the **Safe Mode** toggle in the sidebar or Settings page to switch between Recycle Bin / protected mode (ON, default) and permanent / unrestricted mode (OFF, displays a warning alert before disabling).
4. Edit any rule category (`Protected System`, `Applications`, `Temporary`, `Cache`, `Logs & Dumps`, `User & Downloads`) using the form fields (`+ Add`, `Browse...`, `Remove Selected`), then click **Save Settings & Rules** (or **Reset Rules to Defaults**).

Local app settings, user rules overrides, scan history, and cleanup history are stored offline under `%LOCALAPPDATA%\StorageCleaner\`.

---

## Project Structure

```text
d:\storage_cleaner\
├── StorageCleaner.sln
├── build.ps1
├── build-installer.ps1
├── README.md
├── dist\
│   ├── StorageCleaner-Setup.exe            # Standalone Windows installer
│   └── StorageCleaner-Portable-v1.0.0.zip  # Portable distribution archive
├── src\
│   ├── StorageCleaner.Core\      # Drive, scanner, rules, cleanup, and local history services
│   │   └── Config\rules.json     # Editable JSON classification rules
│   ├── StorageCleaner.App\       # WPF desktop application (MVVM)
│   └── StorageCleaner.Setup\     # Self-extracting WPF installer & uninstaller
└── tests\
    └── StorageCleaner.Tests\     # Core unit & integration test suite
```
