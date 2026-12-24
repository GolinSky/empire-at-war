# Local Windows builds

- Jenkins: `http://localhost:8080/job/EmpireAtWar-Windows-Local/`.
- Runs as the signed-in Windows user, bound only to `127.0.0.1:8080`.
- Admin credentials: `F:\Jenkins\admin-login.json`, restricted to the current user and SYSTEM. Never commit this file.
- Start: `powershell.exe -NoProfile -ExecutionPolicy Bypass -File F:\Jenkins\Start-Jenkins.ps1`.
- Stop: `powershell.exe -NoProfile -ExecutionPolicy Bypass -File F:\Jenkins\Stop-Jenkins.ps1`. Use while builds are idle; this terminates the Jenkins Java process, verifies its exit, and removes the PID file.
- Runtime: `F:\Jenkins\app`; home: `F:\Jenkins\data`; startup logs: `F:\Jenkins\logs`.
- Installation versions and SHA256 hashes: `F:\Jenkins\app\installation.json`.

## Request a build without signing in

- `pwsh -File Tools/Jenkins/Request-Build.ps1 [-PublishGitHub] [-UploadDiagnosticsSymbols]` writes `F:\Jenkins\requests\build.json`. Push `main` first when publishing to GitHub.
- Job `EmpireAtWar-Build-Request` checks for that file once a minute, deletes it and queues `EmpireAtWar-Windows-Local` with those options. Jenkins must be running; a request made during a build waits until that build ends.
- Invalid request → that one run fails and the file is gone; nothing is queued.
- Any program that can write to `F:\Jenkins\requests` can start a build.
- Job source: `BuildRequestJob.xml`. To update it: stop Jenkins while idle, copy the file to `F:\Jenkins\data\jobs\EmpireAtWar-Build-Request\config.xml`, start Jenkins.
- `Configure-GitHubPublish.ps1` needs an idle Jenkins; if it hits a poll run, run it again.

## Snapshot and build

- Each run pins `refs/heads/main` once; development edits stay outside that snapshot.
- CI uses the dedicated detached worktree `F:\UnityCI\empire-at-war` and its own persistent `Library`.
- The worktree must share the source Git directory, remain detached, and contain no reparse points. Cleanup rejects other roots and active CI Editors.
- Submodules, external `file:` packages, and Git packages without a full commit pin matching the lock file are rejected. Git LFS hydration and integrity checks precede the build.
- Unity CLI reads the committed Editor version; builds Windows x64 using the shared scene list and the committed IL2CPP backend (managed stripping Minimal).
- IL2CPP needs the Editor's `windows-il2cpp` module (`unity install-modules -e <version> -m windows-il2cpp`) and Visual Studio's MSVC x64 tools + a Windows 10/11 SDK on the build machine.
- Player validation requires `GameAssembly.dll` and `il2cpp_data\Metadata\global-metadata.dat` and rejects a `Managed` folder (Mono output). IL2CPP's `EmpireAtWar_BackUpThisFolder_ButDontShipItWithYourGame` is moved to `$WORKSPACE\player-symbols` before packaging; it is not archived and is replaced by the next build.
- Addressables must use committed `BuildWithPlayer`. The installed 2.9.1 player processor throws on content-build errors.
- The Windows job starts the player build after snapshot preparation. Run EditMode and PlayMode tests separately in the Unity Test Runner.
- Build, package, and archive phases use `Tools/Jenkins` from that same committed snapshot. The installed scripts only bootstrap preparation; artifacts record both installed and snapshot tool commits.
- Preparation verifies the installed scripts against the installer’s hash manifest before snapshot mutation. Changes to bootstrap/preparation itself require reinstalling committed tools; later phases automatically follow committed `main`.
- Test scripts remain under `Assets/Scripts/Tests/Editor` in `Assembly-CSharp-Editor` because they reference runtime code in `Assembly-CSharp`; an isolated test asmdef requires a separate runtime assembly migration. The test framework is an explicit manifest dependency. The player validation rejects an accidentally packaged `Assembly-CSharp-Editor.dll`.
- Acceptance still requires cold/warm builds and a manual extracted-player check.

## Historical test failures

- Full project-owned test file/category inventory: [TEST_INVENTORY.md](TEST_INVENTORY.md). Mandatory agent test-maintenance and rebuild rules: [AGENTS.md](../../AGENTS.md#test-maintenance-with-every-change).
- Through build 65, the Test phase selected `EditMode` without a category, fixture, or assembly filter. A failure stopped the job before `Build Windows x64`.
- Archived evidence inspected on 2026-11-14: build **57** had **3,102 passed / 0 failed / 4 skipped**; build **61** had **3,363 passed / 1 failed / 4 skipped**. These are historical runtime cases, not current source-file counts or verification of later commits.
- Build 61 failed `ShipNavigationServiceTests.FacingRefreshQueueCarriesExcessRequestsToNextFrame`: expected 1–2 callbacks, observed 3. Its snapshot was `7fcb6078bd03af9f5e7b42bb347a8d8dbf865f97`; source allows up to 8 callbacks within a 1 ms budget. Commit `822babf2e` subsequently updates the test to queue 9 requests and check overflow/order; no fresh test result was obtained during this audit.
- Diagnose the archived `EditMode-results.xml`, `EditMode.log`, `Test-process.log`, and `commit.txt` before retrying. Keep valid regression assertions; update stale assumptions alongside intentional changes. Repeating the same failed snapshot is not a fix.
- A publish retry can reuse a successful build's archived ZIP.

## Diagnostics symbols

- `UPLOAD_DIAGNOSTICS_SYMBOLS` defaults to `false` while the Unity Cloud project and upload credentials are unconfigured. When selected, the Pipeline uploads after a successful Windows build and before packaging; upload failure fails the job and preserves the player for recovery.
- Link the committed Unity project and enable Diagnostic Data before using this stage. No live job configuration, build or upload is changed by editing these files.
- Unity Cloud: organization **Service Accounts** → service account `jenkins-symbol-upload` with project role **LiveOps → Observability Symbols Uploader** on `EmpireAtWar`. **Keys → Add key** shows the Authorization header once.
- Add Jenkins **Secret text** credential `unity-diagnostics-service-account` containing that Authorization header (`Basic ...`, no `Authorization:` prefix). The Pipeline binds it as `UNITY_SA_AUTH_HEADER` only during upload; do not enter credentials in parameters or source.
- Each run requests a fresh upload token (valid `7 days`) from `services.unity.com/api/cloud-diagnostics/crash-service/v1/projects/<cloudProjectId>/symbols/token`, the endpoint used by Unity's official Windows CI script (**View Diagnostics → Debugging Symbols → Download CI script**). No manual token renewal.
- `Upload-DiagnosticsSymbols.ps1` uses the committed Editor version's `Editor/Data/Tools/usymtool.exe`, `$WORKSPACE/player-symbols` filtered to `GameAssembly.pdb`, retained `il2cppOutput`, and `-il2cppFileRoot <CI project>/Library/Bee/artifacts/WinPlayerBuildProgram/il2cppOutput/cpp` as in the official script. Verify C# file/line resolution in a matching player crash before release.
- The `Symbols` phase uses the existing monitored Windows Job Object, resource checks and kill-on-close behavior; the stage has a `20 min` timeout.
- The token is requested for the committed `cloudProjectId` and selects the destination project. Never add `-projectId`: that selects the tool's different cloud-storage credential mode.
- `artifacts/symbol-upload.json` records command completion, project/build/commit and PDB SHA-256. Raw tool output stays at `$WORKSPACE/symbol-upload.log`; it is not archived. A successful command alone does not prove resolved stacks.
- Verify a fresh standalone native crash after symbol processing: native function names plus C# file names/line numbers. CI uploads do not appear in the Dashboard's manually uploaded symbol list.
- Setup reference: [Unity CI symbol upload](https://docs.unity.com/en-us/cloud/developer-data/upload-symbol-files-ci); [environment variables and flags](https://docs.unity.com/en-us/cloud/developer-data/upload-symbol-files-ci-reference).

## Resource policy

- `ResourcePolicy.json`: disk reserve 20 GiB per used volume. Available RAM is recorded; RAM start/stop restrictions are disabled by user request.
- Startup requires 20 GiB free on F: and 35 GiB free on C:. C: includes a 15 GiB peak growth estimate.
- CI Library budget: 48 GiB; over-budget preparation fails. Review/rebuild only that cache while idle; automatic cache deletion is disabled.
- Preparation/build/package processes run in a Windows Job Object, assigned while suspended, with BelowNormal priority and kill-on-close; child processes inherit membership.
- Unity job workers: 4. Resource sampling: every 5 seconds. Build limit: 6,600 seconds; job limit: 120 minutes.
- Sampled group memory and process IDs are archived. Polling leaves a margin; it does not enforce a hard RAM/storage quota.
- No hard CPU percentage or committed-memory limit until successful measurements justify one.

## Artifacts and recovery

- **Compiler Issues** (Warnings Next Generation plugin `warnings-ng`): every build, including failed ones, parses `artifacts/Unity.log` with the MSBuild parser. The build page shows a **Unity Compiler** tab with C# errors/warnings, file/line links into the copied sources, and a trend chart. Issues never change the build result. Sources resolve from `F:/UnityCI/empire-at-war`, which must stay in Warnings NG's permitted source directories (Manage Jenkins → System).
- Archives: entire `EmpireAtWar-Windows.zip`, Unity/CLI logs, commit SHA, `build-info.json`, CLI provenance, ZIP inventory/checksum, resource policy and measurements.
- Packaging uses .NET `ZipFile` with player files at the archive root; Windows' ZIP handler must recognize `EmpireAtWar.exe` before archiving. `tar -C player .` produced ZIPs that Windows Explorer could not extract.
- Retention: 10 runs; artifacts from 3 runs. Retention limits counts, not total bytes.
- Player output and workspace ZIP are deleted only after Jenkins confirms archiving; archived files remain downloadable.
- A complete player without its ZIP is preserved if packaging fails. Archival monitors disk reserve and records RAM without blocking failure-log recovery on low memory.
- `archive-pending.json` blocks a new snapshot when the only output copy still needs recovery. Recover/archive that output before removing the marker.
- Cancellation closes the monitor's Job Object and kills only its CI group. Preparation refuses to reuse a worktree with an active CI Editor or held Unity lock.
- Sign-in startup remains disabled until cold/warm builds, player navigation, cancellation, queued builds and resource rejection pass acceptance.
- Local install: `Deploy-Player.ps1 [-Build <n>] [-Destination <dir>] [-Launch]` extracts the archived ZIP (default: last successful build) into `<Destination>\Game`. It replaces only a `Game` folder carrying its `eaw-deployment.json` marker and refuses while that copy is running.

## Velopack installer and launcher

- Players install with `EmpireAtWar-win-Setup.exe` (per-user, no admin) into `%LocalAppData%\EmpireAtWar`. `current\` is replaced on every update; saves/settings/telemetry live in `AppData\LocalLow\GolinSkyCompany\EmpireAtWar` and survive updates and uninstall.
- Main exe: `EmpireAtWarLauncher.exe` from `Tools/Launcher` (.NET 10 WinForms, self-contained single file, ~50 MB, `Velopack` NuGet `1.2.161` = `vpk` version). It handles Velopack hooks, checks GitHub Releases (prereleases included), downloads delta/full, restarts on the new version, then starts `EmpireAtWar.exe`. Offline/GitHub failure → log + Play button; never blocks play. Log: `LocalLow\GolinSkyCompany\EmpireAtWar\launcher.log`.
- Launchers only see **published** releases; the manual GitHub Publish stays the release gate.
- `New-VelopackRelease.ps1` (called by `Publish-GitHubRelease.ps1` after the commit check, before any GitHub mutation):
  1. Publishes the launcher from `Tools/Launcher` at the **source commit** (`git archive`); commits without `Tools/Launcher` are rejected.
  2. Extracts the archived player ZIP, adds the launcher.
  3. Downloads the newest published release's `*-full.nupkg` anonymously (size + SHA-256 checked) as delta base; none → full-only release.
  4. `vpk pack --packId EmpireAtWar --packVersion <tag without v> --mainExe EmpireAtWarLauncher.exe --runtime win-x64 --noPortable`. No portable ZIP: nothing uses it and it added ~1.5 GB per upload.
  5. Rewrites `releases.win.json` to this version's entries only (`GithubSource` resolves each feed entry inside the release hosting the feed).
- Output cache: `F:\Jenkins\velopack-cache\<tag>`, reused on resume when tag/commit/ZIP hash match so re-uploaded assets stay byte-identical; deleted after `VerifiedDraft`.
- Binaries are unsigned → SmartScreen "Unknown publisher" on `Setup.exe` until `vpk pack --signParams` gets a certificate.
- Changing the Velopack version: bump `Tools/Launcher/EmpireAtWarLauncher.csproj` and reinstall `vpk` at the same version together.

## Versioning

- Set the major, minor, and optional prerelease suffix in Unity’s `PlayerSettings.bundleVersion`. Before building the player, Jenkins replaces the patch in its isolated checkout with the highest released patch of that MAJOR.MINOR + 1 (`EAW_VERSION_PATCH`, read from `origin` tags `vM.m.P`, drafts included). The first build after a bump is `.0`; each published release moves the next build up by one: `0.4.0` → `0.4.1` → `0.4.2`. Unpublished builds reuse the next number. The Jenkins build number is not part of the version; it is `build` in `build-info.json` and shows in the main menu as `v0.3.5 | Build 112 | <commit>`. Local builds use the configured version.
- `Assets/Scripts/Editor/Versioning/BuildInfoWriter.cs` writes `EmpireAtWar_Data/StreamingAssets/build-info.json` into the player after every build: `version`, `build` (`BUILD_NUMBER`, else `local`), `commit` (`EAW_BUILD_COMMIT`, else `git rev-parse HEAD`), `builtAtUtc`.
- The build phase sets `EAW_BUILD_COMMIT`, rejects a player whose stamp does not match the commit/build number, and archives `artifacts/build-info.json`.
- The main menu shows `v<version> | Build <n> | <short sha>` (Editor: `Build Editor | dev`).
- The release tag is always `v` + the embedded version, read from the source build's archived `build-info.json`; it is never typed. To change major/minor, edit `PlayerSettings.bundleVersion` and commit. Builds made before stamping existed cannot be published.

## Updating the installed job

1. Review and commit changes to this folder on `main`.
2. While Jenkins is idle, run `Tools/Jenkins/Install-BuildTools.ps1`. It exports `refs/heads/main` with `git archive`, verifies installed hashes, and writes `build-tools-commit.txt` and `build-tools-installation.json` automatically; uncommitted edits are never copied.
3. Update the job's Pipeline script to the installed `Jenkinsfile` through its authenticated configuration UI/API, or run `Configure-GitHubPublish.ps1` to update both existing jobs from a clean committed tools directory.
4. If launch scripts changed, copy the installed `Start-Jenkins.ps1` / `Stop-Jenkins.ps1` to `F:\Jenkins`. Restarting Jenkins does not automatically update the job.

`Configure-Jenkins.ps1` is a first-install bootstrap and refuses an existing configuration. It provisions authenticated access and the job through Jenkins' supported Groovy init hook instead of requiring manual setup-wizard clicks.

## GitHub draft releases

- Publish job: [EmpireAtWar-Publish-GitHub](http://localhost:8080/job/EmpireAtWar-Publish-GitHub/).
- Destination: `GolinSky/empire-at-war`. Always a draft; review and publish manually on GitHub.
- Copies the selected successful build's archived ZIP and metadata. Never rebuilds Unity or pushes local commits.
- Workspace: Jenkins assigns the separate `EmpireAtWar-Publish-GitHub` workspace. Copied files are removed after the run; original build archives are unchanged.
- Installed dependencies: GitHub CLI `2.102.0` at `F:\Jenkins\app\gh\bin\gh.exe`; Copy Artifact `805.v9d1393350780` in Production mode; Velopack `vpk` `1.2.161` (`dotnet tool install vpk --version 1.2.161 --tool-path F:\Jenkins\app\vpk`); .NET SDK `10.0.103` (system install) for the launcher. Versions, official download URLs, and SHA-256 values: `F:\Jenkins\app\release-installation.json`.
- Build retention remains 10 run records / artifacts from 3 runs. Mark a release candidate **Keep this build forever** before its artifacts expire.

### Add the credential once

1. Create a fine-grained GitHub token restricted to `GolinSky/empire-at-war`, with repository **Contents: Read and write** permission.
2. Open Jenkins → Manage Jenkins → Credentials → System → Global credentials → Add Credentials.
3. Choose **Secret text**, set ID to `github-releases`, and enter the token in the Secret field. Do not put it in source, parameters, build files, or chat.

`GH_TOKEN` is bound only during GitHub operations. Missing/expired credentials fail the job; no interactive CLI login is used.

### Create a draft

- **One click:** run `EmpireAtWar-Windows-Local` with **`PUBLISH_GITHUB`** ticked (default off). On SUCCESS, after archiving, it queues the publish job with `SOURCE_BUILD` = its own build number and `PRERELEASE=true` (`wait: false`: the publish job waits for the build to finish and needs the single executor). A failed upload can be retried from the publish job alone, without rebuilding Unity.
- **Manual / retry:** open the publish job → **Build with Parameters**, enter `SOURCE_BUILD` (a positive build number, never `latest`). The tag comes from that build's version (build 26 → `v0.1.26`). `PRERELEASE` defaults to `true`.

1. Optionally download and verify the build from `EmpireAtWar-Windows-Local` first.
2. Run the publish job (one click or manual, above). Follow the release URL in its description, console, or archived `release-url.txt`.
3. Confirm `release-result.json` reports `VerifiedDraft`, inspect the draft on GitHub, then publish manually when ready.
   - Publish from the draft's own page (release URL from the job → **Edit** → **Publish release**). Never use **Create release** on the tag page: drafts live at `untagged-…` URLs, so the tag page creates a second, empty release with the same tag. Launchers then read that release and fail to update, and `gh release upload` (which resolves by tag) can send assets into it. Uploads now refuse while another release uses the tag.

Before changing GitHub, the job requires SUCCESS, all four archived inputs, matching Windows build provenance/commit (CLI `source.dirty` is ignored: version stamping and Unity reserialization always dirty the snapshot; preparation already rejects a dirty snapshot before building), the ZIP's archived SHA-256, and nonempty assets below 2 GiB. The archived commit must already exist in GitHub; push the intended commit separately if needed.

- Uploaded assets: `EmpireAtWar-win-Setup.exe`, `EmpireAtWar-<version>-full.nupkg`, `EmpireAtWar-<version>-delta.nupkg` (when a published Velopack release exists), `releases.win.json`, `commit.txt`, `zip-sha256.json`. The raw player ZIP is not uploaded; `zip-sha256.json` still identifies the Jenkins archive. Unity provenance is used for validation and remains in Jenkins.
- The tag resolves to the archived commit. An existing tag pointing elsewhere is rejected, including annotated tags after dereferencing.
- Draft notes identify the source build, commit, and ZIP hash. Keep the embedded provenance marker when editing notes if you intend to resume the job.
- Uploaded asset names, sizes, states, and SHA-256 digests must match before the job succeeds.
- The release tag does not change the already-built player's internal version or ZIP filename.

### Resume and troubleshoot

- Retry with the same build, tag, and prerelease setting. A matching draft is reused; verified assets are skipped and missing assets are uploaded.
- Published too early (before `VerifiedDraft`) → launchers can't see the release (no `releases.win.json`). Rerun the publish job with the same `SOURCE_BUILD`: it uploads only the missing assets to the published release and reports `VerifiedPublished`. It needs `F:\Jenkins\velopack-cache\<tag>` (kept until success); without it the repack differs and the job fails on mismatched assets.
- Existing assets, conflicting source markers/tags, and mismatched/incomplete assets are never overwritten or deleted. Inspect the release and resolve conflicts manually before retrying.
- Expired artifacts fail explicitly; the job does not substitute a newer build. Preserve the source build while publishing or recovering an upload.
- A failed upload leaves its tag/draft on GitHub. The archived report includes the release URL once resolved and the failure reason; failures before credential binding can leave the earlier `ArtifactsValidated` report.
- Job timeout: 180 minutes (pack + ~3.5 GiB upload); concurrent publish runs queue. The existing single Windows executor serializes copying/uploading with Unity builds.

### Update the publishing job

1. Review changes in `Tools/Jenkins/Jenkinsfile`, `Jenkinsfile.Publish`, `Publish-GitHubRelease.ps1`, and `Configure-GitHubPublish.ps1`.
2. With Jenkins running and no running or queued builds, run from the source checkout:

   ```powershell
   powershell.exe -NoProfile -ExecutionPolicy Bypass -File F:\Private\empire-at-war\Tools\Jenkins\Configure-GitHubPublish.ps1
   ```

3. The script rejects uncommitted tools, validates both Pipelines, backs up the affected job XML under `F:\Jenkins\app\release-config-backups`, installs all tools from the resolved commit, and updates only the two jobs through the authenticated API.
4. Verify `F:\Jenkins\app\release-tools-installation.json`: source commit, exact file hashes, Pipeline validation, and configuration readback. The installer also records the base build-tools commit and hashes automatically.

Configuration does not create a GitHub token or start any build/upload. Initial verification covers PowerShell parsing and Jenkins configuration; live upload and recovery acceptance remain pending until a credential and source build/tag are supplied. No automated tests are run by setup.
