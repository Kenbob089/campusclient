NOCTUA
======
A Windows app for Infinite Campus: grades, assignments, schedule, a live "Now" countdown, inbox, attendance,
documents and tools. Source is in wpf\ (C#, .NET 8, UI built in code). It builds to Noctua.exe, one portable
file with the runtime inside, so there is nothing to install. A separate installer (installer\) is also available.

BUILDING
- .github\workflows\build-noctua.yml builds Noctua.exe and publishes the "latest" release (title "Noctua v<version>").
  The version comes from <Version> in wpf\CampusMidnight.csproj and the release notes from the newest block of
  wpf\CHANGELOG.txt, so the workflow never needs editing for a new release.
  The release also holds version.txt and changelog.txt, which the installer and the in-app updater read.
- .github\workflows\delete-files.yml is a manual workflow (type DELETE) that removes every file except the workflows, so a fresh set can be uploaded.
- .github\workflows\build-installer.yml builds NoctuaSetup.exe into the "installer-latest" release.
- Every release: bump <Version> and Updates (PagesSettings.cs), add an entry at the top of wpf\CHANGELOG.txt
  (heading line like "v1.0.37", then "- " lines, then a blank line), and add a note below.

USING NOCTUA
- Sign in with your school's Campus link (password or cookie). Settings are stored in %APPDATA%\Noctua, or in
  Noctua\Data next to the app when it was put in place by the installer.
- Demo account: use the link example.com on the sign-in screen. Username demo (or demo2, a struggling student),
  password midnight. It shows a pretend school and clears its sample schedule when you sign out.
- Zoom: Ctrl + mouse wheel, or Ctrl + Plus / Minus (Ctrl + 0 resets). The version shows at the bottom of Settings.
- Sidebar: drag a button to move it, right-click it to hide it (Settings > Sidebar brings it back).
- Notifications: new assignments, grades and messages are checked for every minute and show in the bell and in Windows.
- Several schedules, letter days, import/export and the setup wizard are in the first-run setup and Settings.
- "Open Campus" opens Campus in a window inside Noctua (needs the Microsoft WebView2 runtime, already on Windows 10/11).
- Updates: Settings > Updates checks GitHub every 10 minutes, can update automatically when you are not using Noctua, and
  shows what's new.

INSTALLER (installer\)
- NoctuaSetup.exe installs Noctua for the current user only (no admin prompt) into %LOCALAPPDATA%\Programs\Noctua\App,
  with data in ...\Noctua\Data. It downloads Noctua.exe from the "latest" release of Kenbob089/campusclient, or uses a
  Noctua.exe next to it for offline installs.
- Adds a Start menu shortcut, an optional desktop shortcut and an entry in Settings > Apps. Running it again updates in place.
- It is a .NET Framework 4.8 exe (built into Windows 10 and 11), follows Windows light/dark mode and shows what's new.
- Crash details are saved to %TEMP%\NoctuaSetup-error.txt.

This code is built by GitHub Actions; if a build fails, send the error text.

CHANGES (the full list is in wpf\CHANGELOG.txt)
v1.0.40.7: snow back to the 1.0.40.2 behaviour (no delay; ring and floor piling removed).
v1.0.40.6: update install no longer freezes the window.
v1.0.40.4: snow starts at once, Christmas colour choices.
v1.0.40.3: logotype spacing, red-and-green Christmas accent on wine, natural snow layer, logo settings under Pictures.
v1.0.40.2: snow physics and piling toggle, holiday theme switch, logo picker rework, sign-in tweaks, Check now no longer downloads, installer copy kept current.
v1.0.40.1: build fix for the logo code.
v1.0.40: new logo and logotype with a picker in Settings, Christmas theme with snow in December, adaptive accent on by default, unread fix, notifications open the right place (installer 2.2.0, Midnight look).
v1.0.39.1: automatic updates download in the background again; manual updates use the update page.
v1.0.39: update downloads on the update page, custom sidebar colour, Adaptive theme removed, Verdant darker, forgotUsername link, smooth Now card.
v1.0.38.1: build error and warnings fixed.
v1.0.38: split-screen sign-in with school announcements and forgot username/password, theme list trimmed (Verdant), adaptive accent toggle, dithered gradients, deeper light backgrounds, tray left-click and crash fix.
v1.0.37.3: More notices filtered, duplicates merged, school Quick links, searchable contact list, assignment search tags, text box hint alignment.
v1.0.37.2: More window uses the real general-info addresses and finds custom tabs; Diagnostics lists them.
v1.0.37.1: crash fix, More window now finds the portal's own pages and quick links, small look fixes.
v1.0.37: update page with progress and change list, auto-update when you are away from Noctua, notification icons and "missed while closed", message pictures, new More window, list arrows and tidier documents, touch support, many fixes.
v1.0.36 + installer 2.1.2
- Notification panel placement, assignment comments, faster assignment search, document icons/year/category, document windows centred in Noctua.
- "More pages" window (3-dot menu) with quick links. Inbox messages keep links, bold, italics and bullets and no longer repeat the title and date.
- Smarter half day / delayed opening detection. Setup fills in classes from Campus automatically; rotating periods wording rewritten.
- Period names default to Periods. App icon changes need special features. Taskbar icon fix (fixed app id).
- Workflow renamed to build-noctua.yml; release title and notes come from version.txt and the changelog; release tag is now "latest".
- Installer: more room under "Updating Noctua", the done heading is no longer green, "Version ... is ready" is its own line.

v1.0.35.1: update results are handed to the UI thread (installer 2.1.1 fixes its own crash the same way). Zips are separate.
v1.0.35: What's new, bug fix numbers, documents in separate windows, second launch opens the existing window, tray "Open Now view" (installer 2.1.0, net48).
v1.0.34: Updates section, auto-update, installer data folder layout (installer 2.0.0).

v1.0.41: realistic snow (also on the Now ring and window bottom), update-check retries, More page fixes, optional weight in the grade calculator, full screen tooltip fix.

v1.0.42: no title bar, Windows Hello quick sign-in, full screen button, holiday greetings, snow blinking fix, more reliable school announcements and logo.
v1.0.42.1: build fix.
v1.0.42.2: sidebar spacing and window button size.

v1.0.43-beta.1: beta channel, quick sign-in with the Windows password, show password, smooth scrolling, less memory in the tray.
Versions: 1.0.N-beta.X goes to the "beta" pre-release, anything without "-beta" goes to "latest".

v1.0.43: stable release of the 1.0.43 beta, with smoother scrolling and settings that only switch when clicked directly. Beta change entries show only on beta versions.
