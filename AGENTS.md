# Fluent Allocation Development Guidelines

This project shares limited places fairly, based on everyone's own list of preferences. It started as a school tool:
every student hands in a priority list, every course has a capacity, and every student needs a fixed number of
courses; the allocation walks the priorities from the top and draws lots wherever a course has more applicants than
seats. The original WPF version 1, `Kurszuteilung/`, does exactly that, reading a source workbook through Excel and
writing the allocation back into one. `FluentAllocation/` rewrites it as a C#/.NET 10 WinUI 3 desktop app with MVVM,
and that rewrite is no longer tied to students and courses: the same principle has to work in any setting, for
example employees picking their vacation days. Its default procedure is a lottery number per participant (each in turn
gets their highest wish that still has a seat); the rank by rank procedure of version 1 stays as a setting. It ships
self-contained, unpackaged through an installer and as a portable zip, and packaged as an MSIX in the Microsoft
Store, and needs no elevation.

- In the WinUI version, keep names, UI strings and docs general. Nothing there may assume a school, students or
  courses; those words belong to the WPF version 1 only.
- Keep the work scoped to what was asked. Avoid opportunistic refactors, formatting churn, dependency
  bumps and drive-by renames.
- Read the surrounding code before adding an abstraction. In the WinUI version prefer the MVVM patterns the file
  already uses: a view binds to a view model, and the view model holds no WinUI type it does not need.
- Preserve existing comments verbatim when you change the code around them.
- Everything is English: code, comments, commit messages, UI strings and release notes. The one exception is the UI
  of the WPF version 1, which is German and stays German.
- Always follow `.editorconfig`. Text files are LF; `.gitattributes` pins the checkout, and the CI
  `format` job fails on CRLF.
- `Kurszuteilung/` is the WPF version 1. Once v1.0.0 is released it is kept for history only; it is not developed
  further and changes to it are not accepted. Its UI and its content, the imprint included, stay exactly as they
  were built at school.
- Never attach `Kurszuteilung/Database/main_database.mdf` to a database server directly. A newer LocalDB upgrades
  the file in place and older ones can no longer open it. The file is a template: the app copies it once per
  Windows user to `%LocalAppData%\Kurszuteilung\Database` and only ever attaches that copy.
- Build and publish `FluentAllocation/FluentAllocation.csproj`, never `FluentAllocation.slnx`. The solution also
  contains the WPF version 1.
- WinUI 3 has no `Any CPU` configuration, so every build and publish of the WinUI project names a platform. `x64`
  is the one that ships.
- Prefer targeted search over full file reads, and cap any command whose output could be large.

## Comment Style

A comment explains what a piece of code does and why it exists, not how the framework works underneath.
Weight scales with how non-obvious the reason is. A helper whose name already says everything needs no
comment at all.

The points below describe the style the code currently follows. They are recommendations, not entry
requirements: bring your own style if you prefer one, and expect these to shift over time.

- XML documentation comments are not used anywhere in this codebase. No `/// <summary>`, `/// <param>`,
  `/// <returns>` or `/// <inheritdoc/>`; plain `//` single-line comments throughout.
- Section headers inside a class are written as `// === section name ===`, lowercase, three equals signs,
  with a blank line above and below, rather than as multi-line banner dividers.
- Related fields are grouped under a `// topic name` or `// --- topic name ---` subheader, with short
  trailing comments on the individual lines.
- A comment that only restates the line below it, or that defends an option nobody took, is usually
  better left out.
- Comments are kept short: one or two lines for what the code does and the one thing that is not
  obvious, the unit once on a group line, a trailing comment in a few words, and no history of how the
  code got to where it is.

Four tags mark code that is not ordinary. Use each only for what it names:

- `// --- workaround: short name ---` for a bug in the platform or a third-party library, never for one
  of ours. State the problem, link the issue or the confirmed repro, then state the fix.
- `// --- memory leak: short name ---` for the WinUI 3 retained-instance pattern, where a window is
  hidden and reused because a real close never releases it.
- `// --- revisit: short name ---` for a deliberate temporary shape that has a named trigger for
  changing it.
- `// KNOWN UNRELIABLE:` for an external data source whose values cannot be trusted, paired with
  `(unreliable)` on the matching UI label.

XAML comments put two spaces inside the markers (`<!--  note  -->`). A section is introduced by one-line
units: its label (`result:`), what it holds, and the reason in parentheses, each on its own line. A unit that
does not fit on one line becomes a block with the markers on their own lines, never one sentence split over
several one-liners. Top-level sections of a page are two blank lines apart. A double hyphen inside a comment
is an XML parse error, so anomaly tags are written plainly there: `<!--  workaround: short name  -->`.

The WPF version 1 predates these conventions and is left as it was written.

## Project Structure

```text
FluentAllocation/
├── Assets/       the app icon, and the tiles and logos of the package manifest in every scale
├── Controls/     SheetPreview, a few rows of a worksheet drawn in XAML for the import dialog, laid out by SheetGrid;
│                 CommandBarOverflow, which moves the commands of a bar into its "more" menu as the room shrinks;
│                 SettingsExpanderRepaintFix, which redraws the items of an expander a quick collapse left blank;
│                 TileValuePanel, the value of a tile with its unit beside it or, when narrow, whole under it;
│                 DialogTheme, which hands a dialog the theme of its window;
│                 VisualTree, which finds a named part in the template of a platform control;
│   ├── InfoPopup/ InfoPopupControl, a title with an info button and the popup that explains it
│   ├── Seats/    SeatSquares, the seats of an option as a square each, outlined while free, gray once taken, framed
│   │             in the accent when taken in the turn shown, in the fill of its cell when drawn as a free seat
│   │             or set by hand
│   ├── Reasons/  ReasonBox, one wish of a participant beside the result as a box like a table cell, green when
│   │             given, red when missed, yellow with a pencil for an option set by hand, violet with a check for
│   │             one drawn as a free seat
│   ├── ChoiceBar/ ChoiceBar, the places of a result split by the wish they were granted for, drawn like a graph
│   │             card with a colored legend under it and what goes past the whole as a dashed bar beside it; ChoiceBarParts draws the parts, also into a bar cell of a table
│   └── Table/    DataTable, the editable table of the app: its rows, cells and column headers, the filter flyout
│                 of a column, ChoiceComboBox, the editor of a choice cell, which lists the items it cannot take
│                 disabled, and TrailingIconPanel, which keeps the sort arrow by the title; DataTableGroups
│                 puts a table into one expander, or one per value while it is grouped, under one DataTable that
│                 shows only its header and sorts, filters and sizes the columns of them all
├── Distribution/ the channel the running build came from, installer, portable or store: AppDistribution; and the
│                 updates: UpdateService (asks GitHub, or the store in the store build, once per start and on a click),
│                 UpdateInstaller and UpdateScripts (download the asset of this build and hand the installation to a
│                 detached powershell script), StoreUpdateSource (the update through the Microsoft Store)
├── Engines/      the allocation, UI-free: SourceWorkbookReader (which also finds the layout of a workbook),
│                 CsvSource (two csv files as a workbook), AllocationEngine (which keeps a record of every draw),
│                 AllocationExplanation (the run again from its seed, and why each participant got what they got),
│                 ResultWorkbookWriter, ResultCsvWriter (both with the record of the draws)
├── Models/       Participant, Option, SheetValue, AllocationInput, AllocationRules, SourceLayout, Project (the
│                 data, the rules and the last result), ProjectData (the tables as typed, read into an
│                 AllocationInput for a run), ProjectResult (the last run by Id, with its seed and lottery
│                 numbers), AllocationResult, DrawEntry (one step of the record of a run), AllocationException (a
│                 message meant for the user)
├── Persistence/  what survives a restart, as json under %LocalAppData%\FluentAllocation, in the LocalState of
│                 the package in the store build, or in a Persistence folder next to the exe in the portable build:
│   ├── Models/   the file shapes, whose initial values are the defaults: AppSettingsData, and ProjectFileData,
│   │             the shape of an .allocation project file
│   └── Services/ PersistenceService (the disk), AppDataFolder, the live SettingsService (which keeps the
│                 recent projects, the window, the open tabs and, behind IProjectViews, how each project was
│                 looked at), and ProjectFile, which reads and writes a project file
├── Properties/   PublishProfiles, launchSettings
├── Services/     IFileDialogService and the Windows App SDK pickers behind it, so no view model touches a
│                 picker; ActivationFiles, the project files a start of the app names; ProjectSession, the project open in one tab, saved after every change and renamed in its
│                 folder, with one undo stack for all of it; ProjectTemplates, the sample projects built into the
│                 app and offered on the start page
├── ViewModels/   StartViewModel (new, open, import, templates, recent), ImportViewModel (the import dialog),
│                 ProjectViewModel (the steps of a project and one run at a time, on the thread pool),
│                 ParticipantTableViewModel, OptionTableViewModel and TableCell (the editable tables, checked on
│                 every edit; the options count the wishes of the participants and draw them per rank against the
│                 capacity as a bar, with the seats against the need as a bar for the lottery step),
│                 and under Table/ the TableModel behind a DataTable (columns, rows, sort, filter, search, the
│                 clipboard and the problems to walk), free of WinUI so the tests cover it,
│                 ResultViewModel (the value tiles, the choice bar and the participants or the options of the
│                 last run, in tables only looked at but for the options of a participant, which are set by hand
│                 there from a list that shows how full every option is and takes none that is full, with the
│                 details of the ticked rows beside them: why a participant got what they got, who got an option),
│                 SettingsViewModel, ExplainExample (the made-up example of the page that explains the allocation,
                 written out by hand as the engine would run it, with the free seats and without them and with a participant moved by hand after the run, as tables of the app)
└── Views/        ProjectsPage (the tabs in the title bar), StartPage (the start of a new tab, its sections folding),
                  InfoTexts (the texts of the info buttons), ExplainPage (how the allocation works: one example in the tables of the
                  app, only shown there, with a bar that switches its free seats and a move by hand after the run, then the points), ImportDialog, ProjectPage (Participants, Options, Lottery and Result in a selector bar), SettingsPage (with the state of the update check),
                  UpdateDialog (offers a waiting update and shows its download);
                  AccentAppBarButton, the brushes that make a bar button an accent button

Kurszuteilung/
├── Classes/      the allocation pipeline and its helpers: EvaluateC runs it, Functions1 reads the workbook
│                 into the database, Functions2 holds the allocation queries, Functions3 writes the result,
│                 Excel wraps the Excel COM automation, Globals carries the form input
├── Database/     main_database.mdf and .ldf, an empty LocalDB database that only carries the schema; the
│                 template the app copies per user
├── Pages/        Menu, Evaluate, Setup and Input (help pages), Imprint
├── Icons/        UI icons and the app icon
└── Images/       the screenshots the help pages show

FluentAllocation.Tests/   the engine tests, plain net10.0, no reference to the app

Samples/          examples with made-up people: for the WinUI version an employees and vacation weeks workbook and
                  two project files (vacation weeks, team day workshops), which the app also embeds as the templates
                  of its start page; students and courses for the WPF version 1
Setup/            the Inno Setup scripts of both versions, the marker of the portable zip, and the script that
                  builds the installer of the WPF version 1
```

`MainWindow` holds nothing but the tabs, the way the Files app is built: their strip lies in the title bar and is
the only navigation. The window carries Mica, applies the theme, sizes itself through `WinUIEx.WindowManager`, comes back
where it closed (its bounds and whether it was maximized, through `Get` and `SetWindowPlacement`) and sets
the drag area by hand (the whole strip, but for the tabs and its buttons) rather than through `SetTitleBar`. Every tab
sits on a `ProjectSession` of its own: a new tab (the plus button, Ctrl+T) starts on the start page and becomes the
project opened, created or imported there; a project that is open in another tab already moves there instead.
`Program` replaces the generated entry point so only one instance runs: a project file opened from Explorer (the
installer registers `.allocation`) starts the app with its path, and a start while the app runs hands the path over
to the window there, which opens it in a tab and comes to the front. The
settings open from the button right after the plus button, as a tab of their own, once; so does the page that
explains the allocation, from a link in the Lottery step.
Ctrl+W closes a tab, Ctrl+Tab moves on, and closing the last one leaves a start tab. A project file dropped onto the
window opens in a tab of its own, and a dropped workbook or csv files open the import dialog filled in. The window
title, seen in the taskbar, names the project of the selected tab. The tabs are saved on every change and open
again at the next start; each project comes back on its step, with the widths, hidden columns, sort, grouping and
closed groups of its tables and the view of its result, kept in the settings by its path, not in the project file. The page under the tabs takes the fill of the
selected tab and starts at the foot of the strip, so tab and page are one surface.

`.github/` holds the workflows, the issue and pull request templates and the public README.

## Build

Build with the .NET CLI. No project has a COM reference, so `dotnet build` resolves everything it needs and none
of the workflows carry an MSBuild setup step.

WinUI 3 has no `Any CPU` configuration, so always pass `-p:Platform=x64`.

```powershell
dotnet restore FluentAllocation/FluentAllocation.csproj -p:Platform=x64 -r win-x64 -p:SelfContained=true
dotnet build FluentAllocation/FluentAllocation.csproj --no-restore -c Release -p:Platform=x64 -r win-x64 -p:SelfContained=true
```

Publish only through the publish profile, and only after a full build pass. The XAML compiler resolves `x:Bind`
against project-local types in `MarkupCompilePass2`, which needs the `LocalAssembly` that a build produces;
publishing a fresh checkout without one fails with `WMC1509` or `WMC9999`.

```powershell
dotnet publish FluentAllocation/FluentAllocation.csproj --no-build -c Release -p:Platform=x64 -p:PublishProfile=win-x64
```

A version tag runs `release.yml`: it builds and publishes as above, compiles `Setup/FluentAllocation_Setup.iss` with
Inno Setup 6 into `FluentAllocation_Installer.exe`, packs the publish output with `Setup/Portable/portable.txt` into
`FluentAllocation_Portable_<version>.zip`, and drafts the release with both. Last it publishes once more with
`WindowsPackageType=MSIX` into an unsigned `.msixupload` for the Store, which signs it; that file is a workflow
artifact, uploaded to Partner Center by hand, never a release asset. `Package.appxmanifest` is read by that build
only, and its identity has to match the product identity in Partner Center exactly. Locally, after a publish:

```powershell
& "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" Setup\FluentAllocation_Setup.iss
```

### The WPF version 1

The WPF version 1 builds with the .NET CLI. Excel is referenced through the primary interop assembly from NuGet
rather than a COM reference, so neither Visual Studio's MSBuild nor an Office installation is needed to build it.

```powershell
dotnet build Kurszuteilung/Kurszuteilung.csproj -c Release
```

Running it needs Microsoft Excel and SQL Server Express LocalDB (the `MSSQLLocalDB` instance) on the machine. The
source workbook format is explained on the Setup help pages inside the app; `Samples/` holds a workbook that
follows it.

The installer is built by one script, which publishes the app self-contained for `win-x64` and compiles
`Setup/KurszuteilungWPF_Setup.iss` with Inno Setup 6, passing it the `<Version>` from the `.csproj`:

```powershell
.\Setup\build-wpf-installer.ps1
```

It writes `Setup/Output/Kurszuteilung_Installer.exe`. The installer warns when Excel or LocalDB is missing but does
not stop.

The `format` check runs `dotnet format whitespace --verify-no-changes` against the `.editorconfig`. It
only passes because `.gitattributes` pins the checkout to LF: Git for Windows sets `core.autocrlf=true`
in its system config and the GitHub runner has the same default, so without that pin the working tree is
CRLF and every line of every file is reported as a violation. Note that `dotnet format` takes no MSBuild
properties; passing `-p:Platform=x64` makes it print its usage help and exit non-zero, so the check would
silently never run.

## Test

`FluentAllocation.Tests/` covers the reader, the allocation, the writer and whole runs against files on disk,
both workbooks in `Samples/` under many seeds, the csv import and export, the project file, the session and
the start, import and project view models together with the pickers faked, and the view state. It targets
plain `net10.0` and links the sources it tests rather than referencing the app, which is a `WinExe` on a
Windows target framework and cannot be referenced from a plain library, so the suite runs on any dotnet
runner. The lottery takes a `Random`, so a test seeds it.

```powershell
dotnet test FluentAllocation.Tests/FluentAllocation.Tests.csproj
```

What is not covered is the interface: no test opens a window. The bar for a change is that the tests
stay green, that the build stays green, and that the screen it touches was opened in a running app and
looked at. Report what you did not verify instead of implying it passed.

## Commit & Push

Run these before committing, and stage only what belongs to the change:

```powershell
git status --short
git diff --check
```

Branches are `feature/`, `fix/`, `chore/`, `refactor/` or `docs/` followed by a short name. Releases use
their own `update/` branch.

A one-line commit message is recommended. Pull requests are squash merged, so the individual commits are
collapsed into one anyway and only the pull request title survives on `main`. The issue reference is
appended in parentheses.

```text
feat: read the source workbook without Excel (#3)
fix: keep the priorities of a student in order after a duplicate is dropped (#3)
refactor: split the allocation out of the page
chore: add an example source workbook
build: v2.1.0
```

## Open a PR

Pull requests target `main` and are squash merged, so the pull request title becomes the commit message
on `main` and has to carry the same prefix a hand-written commit would.

Reference issues without closing them, as `Part of #N`. An issue is closed by hand once the change is
released, not by the merge.

Size the description by the diff, and check the length against this ladder before posting:

- A fix with one cause gets one or two bullets and nothing else. No paragraph.
- A small feature, or a fix whose behaviour change would surprise a reader, gets two sentences and up to
  three bullets.
- A branch that adds a subsystem or a distribution channel gets the full shape.

The opening paragraph carries context the diff cannot. When the title and two bullets already carry it,
the heading stands alone above the bullets. Do not argue the fix in the body: why a change is correct
belongs in the code comment, and if it seems worth saying in both places, the comment is what is missing.

**The prefix decides what reaches users.** Release notes are drafted from `feat:` and `fix:` pull
requests only. `chore:`, `build:`, `docs:` and `refactor:` are left out, because someone downloading the
app cannot notice them.

## Things That Must Not Change

These are load-bearing. Breaking one of them fails at runtime, on a user machine, or invisibly in a
repository setting, not in the build.

- **`PublishTrimmed=False` stays.** Trimming strips the WinRT and COM interop types the Windows App SDK
  resolves at runtime, and the app crashes on start. The `.csproj` sets it to `False` as well, so a publish
  that bypasses the profile cannot hit the trap either.
- **Publish only through the profile in `FluentAllocation/Properties/PublishProfiles/`.** That is what makes a
  publish in CI apply the exact same settings as a local one.
- **Deselect Windows App SDK components with `ExcludeAssets`, never by deleting files from the publish
  output.** Every component ships a package fragment that becomes part of the embedded WinRT manifest; deleting
  only the binaries leaves the manifest declaring classes that are gone, and the process does not start. The
  excluded component versions move together with `Microsoft.WindowsAppSDK`.
- **`EnableMsixTooling=true` stays, although the installer and the zip are unpackaged.** Without it a publish leaves
  `FluentAllocation.pri` out, which holds every page; the build is green and the installed app crashes on start.
  Both workflows fail when the file is missing from the publish output.
- **Every `Microsoft.WindowsAppSDK` package stays on one version.** The metapackage and the components excluded
  with `ExcludeAssets` move together; a dependabot pull request that raises only one side mixes two releases.
- **Never prune the WinUI `.mui` locale folders.** `Microsoft.ui.xaml.dll` keeps its resources only there and
  loads the folder of the Windows UI language; without it the app dies the moment the visual tree is built.

- **No `COMReference` in any project.** `ResolveComReference` exists only in the .NET Framework MSBuild, so a COM
  reference makes `dotnet build` fail with `MSB4803`, and it needs the type library registered on the build machine,
  which the GitHub runner does not have.
- **`System.Data.SQLite` stays in the WPF version 1**, although nothing in it uses SQLite. It is what brings in
  `System.Data.SqlClient` (through `System.Data.SQLite.EF6` and `EntityFramework`), which the database code needs.
- **The `.gitignore` negations stay.** The stock template ignores `*.mdf` and `*.ldf`, which would drop the
  database the WPF version 1 copies next to its executable and fail every fresh build. The macOS `Icon` rule and
  `*.pubxml` would swallow the app icon and the publish profiles of the WinUI version; both are undone for
  `FluentAllocation/` ahead of time.
- **The CodeQL default setup stays switched off in the repository settings.** It collides with the
  advanced setup in `codeql.yml`.
- **Required checks report on every pull request.** `build` and `format` are required on `main`, so
  `pr-build.yml` skips work through a job condition and never through `paths-ignore`; a workflow skipped by
  path filtering never reports and leaves the pull request unmergeable.
- **`<Version>` in a `.csproj` is the only place a version is written**, the WinUI one for v2.0.0 on and the WPF
  one for v1. The installer script reads it from there and passes it to Inno Setup, so the version in Installed
  apps can never drift from the app. It is bumped in its own release pull request, never in a feature branch.
- **The asset names are a contract.** `Kurszuteilung_Installer.exe` is what the Inno Setup script of the WPF
  version 1 produces and what its release notes tell people to download; `FluentAllocation_Installer.exe` and
  `FluentAllocation_Portable_<version>.zip` are the same for the WinUI version. The update check of the app looks
  for exactly these names in a release, expects the zip to hold one top level folder, and its scripts wait for the
  process `FluentAllocation`; a renamed asset or exe leaves every installed copy without updates.
- **The installer never ships `portable.txt` or a `Persistence` folder.** The marker moves the settings next to the
  exe, which in Program Files nobody can write to; the `.iss` excludes both, and the zip gets the marker apart from
  the publish output.
- **The WPF version 1 never writes next to its executable.** An installed copy sits in Program Files, where a normal user
  cannot write; the database works from the per-user copy in `%LocalAppData%\Kurszuteilung`, which is also why the
  app runs without elevation.
- **The installer leaves `%LocalAppData%\Kurszuteilung` behind on uninstall.** LocalDB keeps the database registered
  by its file path, so deleting the file makes the next attach at that path fail after a reinstall.
