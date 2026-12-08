# Project setup, build, packaging, distribution

Everything here is either in the verified template ([../templates/MyApp](../templates/MyApp)) or marked
with its source. Versions as of December 2026.

## 1. Solution layout

```
MyApp.slnx
global.json                 SDK 10.0.404, rollForward latestFeature, test runner = Microsoft.Testing.Platform
Directory.Build.props       Nullable, TreatWarningsAsErrors, AnalysisLevel latest, lock files, RuntimeIdentifiers win-x64;win-arm64
Directory.Build.rsp         -maxcpucount -nologo -graph
Directory.Packages.props    every version (CPM)
src/MyApp/                  WinUI: App, MainWindow, Views, Services (UI implementations), Infrastructure
src/MyApp.Core/             net10.0: ViewModels, abstractions, settings, domain services — no WinUI types
tests/MyApp.Core.Tests/     net10.0 xUnit v3 + NSubstitute — runs anywhere, no UI thread
(optional) src/MyApp.Infrastructure/   net10.0: EF Core SQLite, HttpClients
(optional) tests/MyApp.UiTests/        MSTest [UITestMethod] or UI automation smoke (testing.md)
```

Using the template:

1. Copy `templates/MyApp`.
2. Replace `MyApp` (namespaces, folders, file names) and `"MyCompany", "MyApp"` in `AppPaths.cs`.
3. Run `dotnet restore MyApp.slnx -p:Configuration=Release` (creates `packages.lock.json`; commit them).
   Restore as **Release**: trimming/ReadyToRun are Release-only and add implicit packages (ILLink,
   crossgen). A Debug restore gives different lock files, and `publish --no-restore` then fails with
   NETSDK1094. The implicit ILLink version follows the SDK, so after an SDK patch bump regenerate the
   lock files.
4. Run `dotnet build -c Release` and `dotnet test --project tests/…`.
5. Publish and run the smoke test (testing.md §3).

It was verified with `-graph`, lock files, locked-mode restore and cross-publishing win-arm64 from x64.

`RuntimeIdentifiers` belongs in `Directory.Build.props` for all projects (same reasoning as
`noobit:aspnet-backend`). The WinUI project additionally defaults `RuntimeIdentifier` to the host
architecture, so a plain `dotnet build` works without `-p:Platform`.

## 2. The WinUI csproj, property by property

From the template (unpackaged, self-contained, the skill default):

```xml
<OutputType>WinExe</OutputType>
<TargetFramework>net10.0-windows10.0.26100.0</TargetFramework>   <!-- revision .0 = CsWinRT 2.x; .1 opts into CsWinRT 3 preview (NETSDK1229) -->
<TargetPlatformMinVersion>10.0.17763.0</TargetPlatformMinVersion>
<WindowsSdkPackageVersion>10.0.26100.87</WindowsSdkPackageVersion>   <!-- pin the C#/WinRT projection (see below) -->
<ApplicationManifest>app.manifest</ApplicationManifest>             <!-- supportedOS + PerMonitorV2; asInvoker by default -->
<Platforms>x64;ARM64</Platforms>                                     <!-- AnyCPU is not supported -->
<RuntimeIdentifier Condition="'$(RuntimeIdentifier)' == ''">win-$([System.Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture.ToString().ToLowerInvariant())</RuntimeIdentifier>
<UseWinUI>true</UseWinUI>
<AllowUnsafeBlocks>true</AllowUnsafeBlocks>                          <!-- CsWinRT generated vtables (rule 4) -->
<WinUISDKReferences>false</WinUISDKReferences>                       <!-- as in Microsoft's template -->
<WindowsPackageType>None</WindowsPackageType>                        <!-- unpackaged -->
<EnableMsixTooling>true</EnableMsixTooling>                          <!-- needed for unpackaged single-file/resources too -->
<WindowsAppSDKSelfContained>true</WindowsAppSDKSelfContained>        <!-- Windows App SDK binaries in the output -->
<SelfContained>true</SelfContained>                                  <!-- .NET runtime in the output (separate switch!) -->
<PublishReadyToRun Condition="'$(Configuration)' != 'Debug'">true</PublishReadyToRun>
<PublishTrimmed Condition="'$(Configuration)' != 'Debug'">true</PublishTrimmed>
```

- **Pin `WindowsSdkPackageVersion`** *(verified)*. Without it, a `dotnet publish -r win-x64` that
  restores implicitly resolved the old `Microsoft.Windows.SDK.NET.Ref 10.0.26100.57` (net8.0 lib). Its
  trim warnings (IL2104 for `Microsoft.Windows.SDK.NET` and `WinRT.Runtime`) then fail a
  warnings-as-errors publish, while a RID-less restore + `--no-restore` publish picked the current pack.
  `.87` is the current pack for .NET 9/10; bump it deliberately like any package.
- .NET 10 dropped `win10-x64` RIDs: use `win-x64`/`win-arm64`, otherwise NETSDK1083. Old publish
  profiles named `win10-*.pubxml` must be renamed.
- `app.manifest` keeps the `supportedOS {8e0f7a12-…}` entry (unpackaged apps otherwise get Windows 8
  behaviour) and `PerMonitorV2` DPI awareness. Don't add `requireAdministrator`.
- The `Microsoft.Windows.SDK.BuildTools.WinUIAnalyzer` package (Microsoft's runtime-issue analyzer,
  `PrivateAssets="all"`) is optional; it was not evaluated here.

## 3. Packaging model — decide once, early

| Need | Model |
|---|---|
| Internal tool, xcopy/zip or your own installer, no Developer Mode on dev machines, fastest dev loop | **Unpackaged + self-contained** (template default, verified) |
| Microsoft Store, App Installer auto-update, clean install/uninstall | **Packaged (MSIX)** |
| Background tasks, share target, startup task, file-type/protocol associations via manifest, Windows AI APIs, push notifications (WNS) | **Packaged (MSIX)** (these need package identity) |
| Existing installer but identity needed | Packaged with external location (sparse package) |
| Small download, shared runtime | Framework-dependent. Unpackaged: ship/run `WindowsAppRuntimeInstall-x64.exe --quiet` (plus the VC++ redist); MSIX: the framework is a package dependency |

App notifications (`AppNotificationManager`) work unpackaged. Framework-dependent unpackaged apps also need
the Singleton package for them; self-contained apps don't.

### Switching the template to MSIX

1. Remove `WindowsPackageType=None`.
2. Keep `EnableMsixTooling=true`. Add `<AppxPackageSigningEnabled>false</AppxPackageSigningEnabled>`
   (sign in CI instead) and `<ProjectCapability Include="Msix" />`.
3. Add `Package.appxmanifest` (from `dotnet new winui`) and the logo assets as `Content`.
   - `Identity Name` is free text, but `mp:PhoneIdentity PhoneProductId` must be a GUID (MakeAppx
     C00CE169 otherwise, verified).
   - `Identity Publisher` must equal the signing certificate's subject exactly.
   - Replace `<Resource Language="x-generate"/>` with your real languages.
4. Reference `Microsoft.Windows.SDK.BuildTools.WinApp` (0.8.0) so `dotnet run` registers and launches
   the app with identity. This needs Developer Mode.
5. Decide `WindowsAppSDKSelfContained`. The Store handles the framework dependency; for sideloading,
   the build output contains `Dependencies\<arch>\Microsoft.WindowsAppRuntime.2.msix` *(verified)*.

Build an MSIX from the CLI (verified, unsigned sideload package, 30 MB for the demo app):

```powershell
dotnet build src/MyApp/MyApp.csproj -c Release -p:GenerateAppxPackageOnBuild=true `
  -p:UapAppxPackageBuildMode=SideloadOnly -p:AppxBundle=Never -p:AppxPackageDir="$PWD\artifacts\msix\"
# Store upload: -p:UapAppxPackageBuildMode=StoreUpload -p:AppxBundle=Always -p:AppxBundlePlatforms="x64|ARM64"
```

Without `GenerateAppxPackageOnBuild=true` the build succeeds but produces no MSIX. Microsoft's own Azure
Pipelines sample omits it. Installing and running a packaged app requires Developer Mode (loose layout)
or a trusted signed package. Running `bin\…\MyApp.exe` of a packaged project directly fails with
`COMException 0x80040154 Class not registered` from the Deployment Manager auto-initializer *(verified)*.

## 4. Run, build, publish

```powershell
dotnet build MyApp.slnx -c Debug                                           # F5 equivalent output in src/MyApp/bin/Debug/.../win-x64/
dotnet test --project tests/MyApp.Core.Tests/MyApp.Core.Tests.csproj       # MTP runner (global.json)
dotnet publish src/MyApp/MyApp.csproj -c Release -r win-x64 -o artifacts/win-x64        # trimmed + R2R
dotnet publish src/MyApp/MyApp.csproj -c Release -r win-arm64 -o artifacts/win-arm64    # cross-arch works
dotnet publish src/MyApp/MyApp.csproj -c Release -r win-x64 -p:PublishAot=true -p:PublishReadyToRun=false -o artifacts/aot
```

- **Never `dotnet build -o <dir>` a WinUI app** *(verified)*. The redirected output starts, then dies
  with `XamlParseException: XAML parsing failed` (the XAML resources are laid out wrongly). Run from
  `bin\…\win-x64\` or use `dotnet publish -o`.
- Run `dotnet` commands from the repo root so `global.json` applies. On a machine with a newer SDK
  (e.g. 11.0) installed, running elsewhere picks that SDK.
- **Native AOT** needs the MSVC "Desktop development with C++" tools. If ILCompiler fails with
  `'vswhere.exe' is not recognized`, put `C:\Program Files (x86)\Microsoft Visual Studio\Installer` on
  PATH *(verified)*. AOT worked for the full template (Hosting, Serilog, MVVM Toolkit, SettingsCard)
  once rules 4 and 6 were applied. Decide AOT on day one, keep `PublishAot` in the csproj (F5 deploy
  runs publish targets) and smoke-test the AOT output on every release.
- Sizes: self-contained trimmed + R2R ≈ 153 MB (template) / 154 MB (a notes app); Native AOT is **not**
  smaller (176–184 MB), so choose it for startup time, not size; untrimmed ≈ 260 MB; framework-dependent
  output ≈ 90 files plus the installed runtime.
- Hot Reload needs the debugger (F5, not Ctrl+F5) and an unelevated app. There is no XAML designer:
  use Hot Reload, Live Visual Tree and a playground page.

## 5. Signing and distribution

- **Sign everything that ships**: the MSIX, or for unpackaged apps every EXE/DLL you produce plus the
  installer. This matters for SmartScreen, Smart App Control and App Control for Business.
- **Azure Artifact Signing** (formerly Trusted Signing) is Microsoft's recommended CA-backed signer.
  Its certificates are short-lived, so **always timestamp** (`/tr http://timestamp.acs.microsoft.com
  /td SHA256`). Use SignTool with `/dlib Azure.CodeSigning.Dlib.dll /dmdf metadata.json`; the
  endpoint in `metadata.json` must match the account region.
- Secrets: the certificate/PFX lives in Azure DevOps Secure Files or a Key Vault, never in the repo.
- **Store**: upload `.msixupload` (Store re-signs). **Direct MSIX**: an `.appinstaller` file (2021
  schema) with `OnLaunch`/`AutomaticBackgroundTask` gives auto-update. The server must send MIME types
  `application/msix`, `application/msixbundle`, `application/appinstaller`. Link the `.appinstaller`
  file directly, because `ms-appinstaller:` links are disabled by default.
- **winget**: `wingetcreate new` against a signed installer URL.
- **Unpackaged**: zip the whole publish folder, or wrap it in your own installer. The folder includes
  `<AssemblyName>.pri` (e.g. `MyApp.pri`, the compiled XAML/resources) next to `Microsoft.UI*.pri`;
  a missing `.pri` gives a silent startup failure. No DLL in the self-contained output imports
  `vcruntime140`/`msvcp140` (checked), so it needs no VC++ redistributable. A clean-machine run was
  not done here; do one before the first release. ClickOnce doesn't support WinUI.
  Single-file EXE works only unpackaged + self-contained (`PublishSingleFile`,
  `IncludeAllContentForSelfExtract`, `EnableMsixTooling`) and extracts to temp on first run; not
  verified here.

## 6. CI (Azure DevOps — conventions from `noobit:ci-pipelines`)

Not run on a hosted agent here; the commands are the verified local ones. Hosted `windows-latest`
agents have VS and the Windows SDK.

```yaml
pool: { vmImage: windows-latest }
steps:
  - task: UseDotNet@2
    inputs: { packageType: sdk, useGlobalJson: true }
  - task: Cache@2
    inputs:
      key: 'nuget | "$(Agent.OS)" | **/packages.lock.json'
      path: $(NUGET_PACKAGES)
  - pwsh: dotnet restore MyApp.slnx -p:Configuration=Release --locked-mode   # Release: R2R/trim packages
  - pwsh: dotnet build MyApp.slnx -c Release --no-restore
  - pwsh: dotnet test --project tests/MyApp.Core.Tests/MyApp.Core.Tests.csproj -c Release --no-build --report-trx
  - pwsh: |
      dotnet publish src/MyApp/MyApp.csproj -c Release -r win-x64 --no-restore -o $(Build.ArtifactStagingDirectory)/win-x64
      dotnet publish src/MyApp/MyApp.csproj -c Release -r win-arm64 --no-restore -o $(Build.ArtifactStagingDirectory)/win-arm64
  - publish: $(Build.ArtifactStagingDirectory)
    artifact: app
```

Set `NUGET_PACKAGES: $(Pipeline.Workspace)/.nuget/packages` as a pipeline variable. The UI smoke test
needs an interactive desktop session: run it on a self-hosted agent configured to run interactively, or
as a manual release check. Signing runs as a separate step with the `AzureArtifactSigning` task or
SignTool.

## 7. Build and deploy errors

| Symptom | Cause | Fix |
|---|---|---|
| `MSB3073 XamlCompiler.exe … exited with code 1`, no XAML error shown | Older SDKs swallowed XAML compiler errors under `dotnet build` (fixed 1.8.8 / 2.1.3) | Update to latest 2.x; build in VS or with `-bl` and inspect; usual culprits: `x:Bind` path to a missing/non-public member, missing `x:DataType`, wrong `using:` namespace |
| `NETSDK1083` RID not recognized | `win10-x64` on .NET 10 | `win-x64` |
| `NETSDK1229` warning | TFM revision `.1` → CsWinRT 3 preview | Use `…26100.0` |
| `0x8007000B` bad image format | AnyCPU / wrong arch | x64 / ARM64 |
| `Class not registered (0x80040154)` in `WinRT.ActivationFactory` | Packaged app's exe launched directly, or unpackaged framework-dependent app without the runtime | Run through F5/`dotnet run`/installed MSIX; install `Microsoft.WindowsAppRuntime.2` or go self-contained |
| `0x80073D54 The process has no package identity` | Identity-only API unpackaged | `GetForUnpackaged`, JSON settings, or package the app |
| MakeAppx `C00CE169 … violates pattern constraint` | `PhoneProductId` not a GUID | GUID |
| SignTool `0x8007000B` / AppxPackagingOM event 150 | Manifest `Publisher` ≠ certificate subject | Make them identical |
| `0x800B0109` on install | Self-signed cert not trusted | Import into `LocalMachine\TrustedPeople` on test machines |
| `0x80073CFB` / `0x80073D02` | Conflicting registered package / app running during update | `Remove-AppxPackage` / close the app (`-ForceTargetApplicationShutdown`) |
| `0x800704EC` on `dotnet run`/`winapp run` | Developer Mode off | Enable it, or develop unpackaged |
| "The project doesn't know how to run the profile" | VS launch profile `MsixPackage` on an unpackaged project | Use the `(Unpackaged)` profile (`commandName: Project`) |
| Works in Debug, empty list / crash when published | Trimming/AOT: rule 4 or 6, or `{Binding}` | Assembly attribute, `GetOverlappedPresenter()`, `x:Bind`; read the app log |
| Publish fails: `IL2104 Assembly 'Microsoft.Windows.SDK.NET' / 'WinRT.Runtime' produced trim warnings` (path `…sdk.net.ref\10.0.26100.57\lib\net8.0`) | Old projection pack chosen during a RID-specific restore | `<WindowsSdkPackageVersion>10.0.26100.87</WindowsSdkPackageVersion>` |
| App built with `dotnet build -o` dies at start: `XamlParseException: XAML parsing failed` | Redirected build output breaks XAML resources | Run from `bin`, or `dotnet publish -o` |
| AOT: `'vswhere.exe' is not recognized` then link error 123 | ILCompiler can't find MSVC | VS Installer folder on PATH, C++ workload installed |
| `dotnet test` fails or picks the wrong SDK | Run outside the repo root / xUnit v3 with VSTest | Run from the root; MTP runner in `global.json` |

Deployment logs: Event Viewer → Applications and Services Logs → Microsoft → Windows →
AppxDeployment-Server → Operational.
