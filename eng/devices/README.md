# Running the device tests from the command line

These scripts build the device test apps and run them headless on Android, iOS, Mac Catalyst and Windows. They follow dotnet/maui's `eng/devices/*.cake` scripts (same targets, same `TestFilter` syntax, same XHarness arguments, same Windows app contract) and run on every pull request in the device test jobs (`.github/workflows/device-tests.yml`, part of the `Build` workflow), which call [`run.ps1`](#one-command-runps1), one platform per job. To run the tests on your own machine, use the same `run.ps1` and the guide for contributors, [LOCAL.md](LOCAL.md): one command for every platform your machine can run, running an app from Visual Studio, Rider or Visual Studio Code, the tests that need a person, and what a local run does differently from CI.

| Script | Platform | Runner |
| --- | --- | --- |
| `run.ps1` | every platform this machine can run; in CI, the platform of the job | the scripts below, one after the other |
| `android.ps1` | Android emulator or device | `xharness android test` |
| `ios.ps1` | iOS simulator | `xharness apple test --target ios-simulator-64` |
| `catalyst.ps1` | Mac Catalyst on this Mac | `xharness apple test --target maccatalyst` |
| `windows.ps1` | Windows, packaged (MSIX) or unpackaged | the app itself (no XHarness on Windows) |
| `devices-shared.ps1` | shared helpers, dot-sourced by the scripts above | |
| `devices-coverage.ps1` | code coverage (`-Coverage`), dot-sourced by `android.ps1`, `ios.ps1`, `catalyst.ps1` and `windows.ps1` | coverlet |
| `Run-PackagedAppAndWait.ps1` | starts a packaged Windows app and waits for its process | vendored from dotnet/maui (toolkit changes listed in its header) |

There is one test app for every shipped package: `src/CommunityToolkit.Maui.DeviceTests` (`CommunityToolkit.Maui`, `.Core`, `.MediaElement` and `.Camera`). `dotnet test` does not run it.

## Prerequisites

* The .NET SDK from `global.json` and the MAUI workload (`dotnet workload install maui`; `maui-android` is enough on Linux).
* PowerShell 7 (`pwsh`) on macOS and Linux. On Windows use Windows PowerShell 5.1 (`powershell`) or PowerShell 7.
* XHarness is a local tool pinned in `.config/dotnet-tools.json`; the scripts run `dotnet tool restore` themselves. It comes from the public `dotnet-eng` feed, which `NuGet.config` maps to `Microsoft.DotNet.XHarness.*` only. coverlet and ReportGenerator, for [code coverage](#code-coverage), are pinned there too.
* Android: the Android SDK (`ANDROID_HOME`, or the default SDK location) with platform-tools and the emulator, and JDK 21 or later (`JAVA_HOME`; the .NET 11 Android workload declares 21 as its minimum).
* iOS and Mac Catalyst: macOS with the Xcode version that the installed iOS workload requires. To build exactly like CI and avoid error E0191 (wrong Xcode), install the workload set that CI pins (`dotnet workload install maui --version <CommunityToolkitSample_WorkloadSet_Version>`, on an SDK of that set's feature band) and select the Xcode next to it in `.github/workflows/shared.env`.
* Windows: Windows 10 1809 or later. The first packaged run needs an elevated shell to trust its signing certificate.

## Quick start

Run these from the repository root. Each command builds the app and runs its tests.

```bash
# Everything this machine can run: on a Mac the iOS simulator and Mac Catalyst, on Windows the packaged and the unpackaged app, and Android
# when an emulator is running or an AVD exists; then one summary (see run.ps1 below)
pwsh eng/devices/run.ps1

# Android: boot an existing AVD on port 5560, run the tests, shut the emulator down afterwards
pwsh eng/devices/android.ps1 -Avd CTM_DeviceTests -EmulatorPort 5560

# iOS: creates a dedicated simulator (first listed iPhone with one built-in screen, of the newest iOS runtime that lists one), grants the
# test apps the camera, the microphone and speech recognition on it, and deletes it afterwards
pwsh eng/devices/ios.ps1

# Mac Catalyst: the app opens a window on this Mac while it runs
pwsh eng/devices/catalyst.ps1
```

```powershell
# Windows: everything this machine can run
powershell -ExecutionPolicy Bypass -File eng\devices\run.ps1

# Windows, one platform
powershell -ExecutionPolicy Bypass -File eng\devices\windows.ps1 -Packaging unpackaged
powershell -ExecutionPolicy Bypass -File eng\devices\windows.ps1 -Packaging packaged
```

`-Project` takes `Maui` or `All` (both mean the one app, which is the default), the project name or a `.csproj` path. The tests of one package are a category of the app: `-TestFilter 'Category=<name>'` (see [Choosing tests](#choosing-tests-testfilter-and-categories)). Build once and test many times with `-Target buildOnly` and `-Target testOnly`.

Create an AVD for Android once, for example:

```bash
"$ANDROID_HOME/cmdline-tools/latest/bin/sdkmanager" "system-images;android-36;google_apis;arm64-v8a"   # x86_64 on Intel hosts
echo no | "$ANDROID_HOME/cmdline-tools/latest/bin/avdmanager" create avd -n CTM_DeviceTests -k "system-images;android-36;google_apis;arm64-v8a" -d pixel_7
```

## One command: run.ps1

`run.ps1` detects the operating system and the platforms it can run, runs the platform scripts on each with `-Target buildAndTest` (`Debug`), and ends with one summary. It needs no setup beyond the [prerequisites](#prerequisites). [LOCAL.md](LOCAL.md) is the guide for using it, and the [CI](#ci) jobs run it too, one `-Platform` each.

```bash
pwsh eng/devices/run.ps1                                                   # everything this machine can run
pwsh eng/devices/run.ps1 -DryRun                                           # print the plan and run nothing (also -WhatIf)
pwsh eng/devices/run.ps1 -Platform ios,android -Project Maui -TestFilter 'Category=IconTintColorBehavior'
```

| Machine | Runs without `-Platform` |
| --- | --- |
| macOS | `ios` (needs Xcode and an iOS simulator runtime), `maccatalyst` (needs Xcode) and `android` |
| Windows | `windows-packaged`, `windows-unpackaged` and `android` |
| Linux | `android` |

A platform that the machine cannot run is skipped, with the reason in the plan and in the summary. With `-TestFilter 'Category=<name>'` and no `-Platform`, so is a platform that builds no test of the category: `Directory.Build.targets` builds a `*.android.cs`, `*.ios.cs`, `*.macos.cs`, `*.macios.cs` or `*.windows.cs` file, or a file in a folder of that name, for its platforms only, and a platform that runs 0 tests fails with 94. A platform that `-Platform` names and that cannot run is an error: exit code 3 on the wrong operating system, 81 for Android without a device, 71 otherwise. When nothing can run the exit code is 71.

Android runs on, in this order: the device named by `-DeviceId` (without `-Avd`); the AVD named by `-Avd`, or the AVD of the API level that `-ApiLevel` names, which the script boots and stops; the emulator that is running already, when exactly one `emulator-*` is in state `device` (with several running, Android is skipped until `-DeviceId`, `-Avd` or `-ApiLevel` chooses, because one of them may be in use for something else); an AVD that the script picks and boots. Of the AVDs (the `*.ini` files in the emulator's AVD folder, `~/.android/avd` unless `ANDROID_AVD_HOME`, `ANDROID_EMULATOR_HOME`, `ANDROID_USER_HOME` or `ANDROID_SDK_HOME` moves it), it picks one with a system image for this machine's CPU that is not for Wear OS, TV, Automotive, Desktop or XR: one named `CTM_DeviceTests*` first, then the newest API level; with `-ApiLevel`, only the AVDs of that level compete, in the same order. The CI runs every supported Android major version; to reproduce one leg, create an AVD of its API level (see [Quick start](#quick-start)) and pass `-ApiLevel`. A physical device is never used unless `-DeviceId` names it, and the emulator gets a free port from 5554 up unless `-EmulatorPort` says which. With `-Target buildOnly` no platform needs a device, a simulator or an emulator.

Before each attempt the script closes a system ANR or crash dialog that holds the window focus (`CLOSE_SYSTEM_DIALOGS`, then `am force-stop` of its package), records a warning in `gate.json`, and fails with 81 if the dialog stays.
Before each attempt it also waits (120 s at most, then a warning) until the broadcast queues of a freshly booted emulator are idle (`am wait-for-broadcast-idle` on API 26+, polling `dumpsys activity broadcasts` below): in CI, Android relaunched the runner's activity mid-test while it refreshed overlays right after boot. A camera test that reran itself after such a relaunch adds a warning to `gate.json` with the count.

| Parameter | Default | Meaning |
| --- | --- | --- |
| `-Platform` | every platform this machine can run | `ios`, `maccatalyst` (`catalyst`), `android`, `windows-packaged` (`packaged`), `windows-unpackaged` (`unpackaged`) and `windows` for both; comma-separated values are fine |
| `-Project` | `All` | `Maui` or `All` (both mean the one app), the project name or a `.csproj` path; `MediaElement` and `Camera` fail with a message that names the filter to use. A `Category=<name>` filter that no category of the app matches (the names are case-sensitive) is an error, and a platform with no test of the category fails with 94 |
| `-TestFilter` | `$env:TEST_FILTER` | as in the other scripts |
| `-Configuration` | `Debug` | CI builds `Release` |
| `-Target` | `buildAndTest` | `buildOnly`, `testOnly` or `buildAndTest` |
| `-DryRun` (`-WhatIf`) | | print the plan and stop |
| `-Results` | `artifacts/device-tests` | the folder that holds `<platform>/<app>/` |
| `-ResultsFolder` | | the folder of the one platform that runs, in place of `<Results>/<platform>`, for a job whose later steps read an exact folder (`artifacts/device-tests/android-api36`, whose coverage report is named after it). Not with `-Results`; an error when the plan has more than one platform, the skipped ones included, because they would share the folder |
| `-XHarnessArgs` | | extra XHarness arguments, for example `--set-env=NAME=value`; passed to `android.ps1`, `ios.ps1` and `catalyst.ps1` when given, not to `windows.ps1` |
| `-BinlogDir`, `-SkipCapabilities`, `-RequireCapabilities`, `-Timeout`, `-InfraRetries`, `-BuildArgs` | those of the platform scripts | passed to every platform script when given |
| `-Avd`, `-EmulatorPort`, `-DeviceId` | | Android: boot this AVD, on this port; use this device |
| `-ApiLevel` | | Android: boot the existing AVD whose system image has this API level and your CPU, for example `30`, `37` or `36.1` (`36` does not match `36.1`). A level without an AVD (the message lists your AVDs and the commands that create one), or below the Android minimum of the device-test app, is reported as not available. Not with `-Avd` or `-DeviceId` |
| `-Udid`, `-Xcode` | | iOS: use this simulator (nothing is granted on it); iOS and Mac Catalyst: use this Xcode.app |
| `-Runtime` | | iOS: the runtime of the simulator that `ios.ps1` creates, for example `26.5`, `iOS-26-5` or a runtime identifier. Not with `-Udid` |
| `-KeepDevice` | | keep the simulator or the AVD that a script started, and the installed packaged Windows app |

The platform scripts run in the process of `run.ps1`, one after the other, and print as they always do; the summary at the end has one row per platform and app with the tests that passed, failed and were skipped, the time of the platform and the results folder, then the reasons of every failure and the platforms that were skipped. The exit code is the first non-zero exit code of the scripts, or 0. Before `run.ps1` runs a platform it deletes the `gate.json` and `summary.md` (`build-summary.md` for `-Target buildOnly`) of an earlier run, so a script that ends before it writes its verdicts shows no old numbers. Packaged Windows runs first of the two Windows platforms, so that a missing elevation shows within seconds. `-Coverage` is not passed on: use the platform scripts for it. The platform scripts read `TEST_FILTER`, `DEVICE_TEST_SKIP_CAPABILITIES` and `DEVICE_TEST_REQUIRE_CAPABILITIES` from the environment, and all of them read `DEVICE_TEST_COVERAGE`, so `run.ps1` declares capabilities and collects coverage when they are set, as the CI jobs do.

## Parameters

Common to every script:

| Parameter | Default | Meaning |
| --- | --- | --- |
| `-Target` | `buildAndTest` | `buildOnly`, `testOnly` or `buildAndTest` |
| `-Project` | `CommunityToolkit.Maui.DeviceTests` | app to build and run |
| `-Configuration` | `Debug` | build configuration; CI builds and runs `Release` (see [CI](#ci)) |
| `-Results` | `artifacts/device-tests/<platform>` | results root; the app writes to `<Results>/<project name>/` |
| `-BinlogDir` | `artifacts/logs` | one binlog per build |
| `-TestFilter` | `$env:TEST_FILTER` | `Category=<name>` or `SkipCategories=<name>,<name>` (see below) |
| `-SkipCapabilities` | `$env:DEVICE_TEST_SKIP_CAPABILITIES` | capabilities this machine lacks; their tests are skipped (see [Capability declarations](#capability-declarations)) |
| `-RequireCapabilities` | `$env:DEVICE_TEST_REQUIRE_CAPABILITIES` | capabilities this machine must offer; their tests fail instead of skipping without them |
| `-Timeout` | `00:30:00` | limit for one app's test run |
| `-LaunchTimeout` | `00:10:00` | XHarness launch timeout (Android, iOS, Mac Catalyst) |
| `-InfraRetries` | 1 on CI, 0 locally | retries for infrastructure failures; 0 also turns off the retries for known Android platform crashes (see below) |
| `-BuildArgs` | none | extra `dotnet build`/`publish` arguments; write properties as `/p:Name=Value`, because PowerShell reads `-p:...` as a parameter name |

Platform parameters:

| Script | Parameter | Meaning |
| --- | --- | --- |
| `android.ps1` | `-Avd <name>`, `-EmulatorPort` (5554) | boot this AVD for the run, with both cameras emulated as on CI, and stop it afterwards (`-KeepDevice` keeps it running) |
| `android.ps1` | `-DeviceId <serial>` | use this attached device; without `-Avd`/`-DeviceId` the only attached device is used |
| `android.ps1` | `-DeviceArch` | XHarness `--device-arch`; defaults to the device's ABI |
| `android.ps1`, `ios.ps1`, `catalyst.ps1` | `-XHarnessArgs` | extra XHarness arguments, for example `--set-env=NAME=value` |
| `android.ps1`, `ios.ps1`, `catalyst.ps1`, `windows.ps1` | `-Coverage` | collect [code coverage](#code-coverage) of the toolkit assemblies; defaults to `$env:DEVICE_TEST_COVERAGE` (`true`), which only the CI jobs set |
| `ios.ps1` | `-Udid` | use this simulator instead of creating one |
| `ios.ps1` | `-DeviceType`, `-Runtime`, `-SimulatorName` | for the created simulator, for example `-DeviceType 'iPhone 17' -Runtime 27.0`. The device type is always one that the runtime lists as supported, because `simctl create` refuses any other (SimError 403, Incompatible device), and a runtime made for particular devices lists only those: the iOS 27.1 runtime of Xcode 27.1 lists only iPhone Duo. Without `-DeviceType` the simulator is the runtime's first iPhone with one built-in screen (the log lists the runtime's iPhones with their screens): the status bar tests read the status bar from the top of the screen, and iPhone Duo (two screens) shows it on their right edge. Without `-Runtime`, the runtime is the newest one that lists such an iPhone (with `-DeviceType`, the newest one that lists that device type). When several runtimes match `-Runtime` (the xcode-27 runner image has two iOS 27.2 runtimes, one of them listing only iPhone Duo), it is the first that lists such an iPhone (with `-DeviceType`, that lists that device type). If no runtime lists such an iPhone, the runtime is the first (newest, without `-Runtime`) one that lists an iPhone whose screens could not be counted, else any iPhone, else the first match, and the simulator is its first iPhone whose screens could not be counted, else its first iPhone, with a warning |
| `ios.ps1` | `-KeepDevice` | keep the created simulator |
| `ios.ps1`, `catalyst.ps1` | `-Xcode` | Xcode.app to use instead of `xcode-select -p` |
| `windows.ps1` | `-Packaging packaged\|unpackaged` | required |
| `windows.ps1` | `-CategoryTimeout` (`00:08:00`) | limit for one category launch |
| `windows.ps1` | `-CertificateSubject` | MSIX signing certificate subject; defaults to the manifest Publisher |
| `windows.ps1` | `-KeepDevice` | leave the packaged app installed |

## Choosing tests: TestFilter and categories

Every test class has `[Category(TestCategory.X)]`, and `TestFilter` uses dotnet/maui's syntax:

* `Category=X` runs only category X. The app skips every other `TestCategory` constant, so a test without a category would run too.
* `SkipCategories=A,B` runs everything except A and B.

The app has one `TestCategory` class, spread over partial files: the MediaElement constants are in `MediaElement/TestCategory.MediaElement.cs` and the Camera constants in `Camera/TestCategory.Camera.cs`. A platform that has no test of the category runs 0 tests and fails with 94 (this includes `MediaElementAndroid` below API 26, such as the API 25 CI leg and API 24/25 AVDs), so name the platform when you pass a `Category=` filter, for example `-Platform android -TestFilter 'Category=MediaElementAndroid'`.

If one package's tests crash the app and lose the results of the whole platform, rerun everything except that package with `SkipCategories`. These two lists are generated from the two files above; regenerate them with `for f in Camera/TestCategory.Camera.cs MediaElement/TestCategory.MediaElement.cs; do grep -h -o 'const string [A-Za-z]*' src/CommunityToolkit.Maui.DeviceTests/$f | sed 's/const string //' | paste -sd, -; done`:

* Everything but Camera: `SkipCategories=CameraViewExtensionsAndroid,CameraInfoAndroid,CameraProviderAndroid,CameraManagerAndroid,CameraViewHandlerAndroid,CameraViewAndroid,CameraSwitchStopAndroid,CameraPermissionResumeAndroid,CameraStartStopAndroid,CameraWedgeSignatureAndroid,CameraClosedCheckAndroid,ListenableFutureExtensionsAndroid,CameraApple,CameraWindows`
* Everything but MediaElement: `SkipCategories=MediaElementAndroid,MediaElementApple,MediaManagerWindows,MediaManagerPlaybackWindows,MediaManagerSourceWindows,MediaElementHandlerWindows,MauiMediaElementWindows,CustomTransportControlsWindows,HttpRandomAccessStreamWindows,MediaMetadataWindows,AppPackageServiceWindows`

The scripts pass it the way dotnet/maui does: `--arg TestFilter=...` on Android, `--set-env TestFilter=...` on iOS and Mac Catalyst. On Windows a packaged app started through package activation does not inherit the caller's environment, so a filter uses dotnet/maui's category protocol instead: the app is launched once with `-1` to list its categories and then once per selected category, skipping every other category. Without a filter one launch runs every test.

So every test has exactly one feature category (plus, optionally, `RequiresUserInteraction`): a test with two would be skipped by both `Category=` runs and by every Windows category launch. The app's `EveryTestHasOneFeatureCategory` infrastructure test enforces it.

`RequiresUserInteraction` marks tests that need a person. Headless runs never execute them (the app skips that category, and the scripts always add it to `SkipCategories`); run them by hand from the visual runner by starting the app without arguments. Without `-TestFilter` the filter is `SkipCategories=RequiresUserInteraction`.

```bash
pwsh eng/devices/ios.ps1 -Target testOnly -Project Maui -TestFilter 'Category=IconTintColorBehavior'
```

## Capability declarations

Some tests need something that a machine may lack: a camera, a second camera, a MediaPlayer that renders video, an on-device speech service. Such a test probes for it and skips visibly without it. A CI job knows more than the probe: what its runner can never do, and what it installed and must therefore work. It declares both as capabilities, which the tests read through `DeviceTestCapabilities` (`src/CommunityToolkit.Maui.DeviceTests.Shared/DeviceTestCapabilities.cs`, which lists them):

* `-SkipCapabilities A,B` (`DEVICE_TEST_SKIP_CAPABILITIES`): the tests that need A or B are skipped without probing, with a reason that names the declaration.
* `-RequireCapabilities C` (`DEVICE_TEST_REQUIRE_CAPABILITIES`): the tests that need C fail, instead of skipping, when the probe finds it missing.

Only the CI jobs set the variables, so local script runs and the visual runner declare nothing and run everything. The scripts pass the lists the way they pass `TestFilter`: `--arg SkipCapabilities=...` on Android, `--set-env SkipCapabilities=...` on iOS and Mac Catalyst, and on Windows a `devicetestcapabilities.txt` file next to the results file, because a packaged app does not inherit the environment. A name in both lists is an invalid argument (3), and the app's `DeclaredCapabilitiesAreValid` infrastructure test fails on a name that is not a capability. The run header and `summary.md` show the declarations. To see what a CI job skips, replay it locally with its lists:

```bash
pwsh eng/devices/run.ps1 -Platform maccatalyst -Project All -SkipCapabilities Camera,OnlineSpeechRecognition
```

## Results and exit codes

`<Results>/<project>/` contains everything the run produced: the xUnit v2 results (`testResults.xml` on Android, `xunit-test-*.xml` on iOS and Mac Catalyst, `TestResults-*.xml` on Windows), `xharness-result.json`, `xharness-console.log`, logcat or the app log, crash reports, a screenshot after a failure, and `gate.json` with the verdict. `<Results>/summary.md` has a table for the app and the first 50 failures; in GitHub Actions it is also added to the job summary.

The scripts exit with XHarness's exit codes, on every platform:

| Code | Name | Meaning |
| --- | --- | --- |
| 0 | SUCCESS | the app ran at least one test and none failed |
| 1 | TESTS_FAILED | a test failed, or the results contain errors |
| 3 | INVALID_ARGUMENTS | bad parameter, for example an unknown `TestFilter` form |
| 4 | PACKAGE_NOT_FOUND | the app was not built (run `-Target buildOnly` first) |
| 70 | TIMED_OUT | the run did not finish within `-Timeout` |
| 71 | GENERAL_FAILURE | build failure or script error |
| 78 | PACKAGE_INSTALLATION_FAILURE | the app could not be installed |
| 80 | APP_CRASH | the app crashed (on Android also: the UI-thread watchdog ended a hung app; the summary quotes its line, and the stacks are in the logcat and in `/data/anr`) |
| 81 | DEVICE_NOT_FOUND | no usable Android device or emulator |
| 83 | APP_LAUNCH_FAILURE | the app could not be started |
| 88 | SIMULATOR_FAILURE | the iOS simulator could not be created, booted or given the camera, microphone and speech recognition permissions, or simctl did not answer in time (every simctl call has a timeout; such a simulator is replaced once on CI) |
| 94 | TEST_RESULTS_MISSING | no results file, an unreadable one, 0 tests, or every test was skipped |

With several apps the script returns the first non-zero code in project order.

The XHarness exit code is never trusted on its own, because XHarness reports SUCCESS when an iOS app crashes before its test runner starts and for every Mac Catalyst crash: it treats the missing results file as a device communication problem. After every run `devices-shared.ps1` fails it when the results file is missing or unreadable, when it reports 0 tests or only skipped tests, when a test failed or the results contain errors, when XHarness matched a crash report to the app (`appleLaunch.crashReport.matchedReport`), unless the copied `.ips` names another simulator than the run's (simulators share one `DiagnosticReports` folder, so XHarness can match a parallel run's crash by process name; the gate then warns and ignores it, while an unreadable report still fails the run), or when XHarness says the results file does not exist (`appleLaunch.testResultFile.exists`). A failed test is reported as 1 even when XHarness also returned an infrastructure code (for example 88 because the logcat dump failed after the results were pulled). On Windows a crash is recognized from the app's exit code, or from the app being gone right after activation, when it wrote no results.

Infrastructure failures (78, 81, 83, 84, 86, 88, 89, 90, 91, 92) are retried once on CI, unless the results contain a failed test. The only other retries are the ones for the known Android platform crashes below. Every other test failure, recognized crash, hang and missing result is never retried. Some crashes cannot be told apart from infrastructure failures and are retried once: an iOS app that dies before its runner connects without a matching crash report (92), and a packaged Windows app that dies before activation completes (83). The failed attempt's files stay in `attempt-1/` and the summary says `RETRIED`. A Mac Catalyst retry first stops the app that the previous attempt left running, because XHarness kills only its launcher when the launch times out.

#### Known Android platform crashes

`android.ps1` also retries a failed attempt when one of these signatures fully explains it. On CI each signature gets one retry per leg, and a leg gets at most two: a second retry only when the second attempt hits a different signature than the first. The same signature twice, or a signature after an infrastructure failure was retried, is not retried, and neither is an infrastructure failure after one of these retries. `-InfraRetries` 0 turns both retries off, and a higher value adds none. The checks read the failed attempt's logcat, `xharness-console.log`, test results and ANR traces (`device-evidence/anr/`) with ordinal string matching and a 60 s budget; a check that fails or times out never retries and never changes the result.

| Id | Where | What is matched | Why it is the platform's bug |
|---|---|---|---|
| `surfaceflinger-setframerate-api30` | API 30, exit 80 or 82 | `INSTRUMENTATION_ABORTED: System has crashed.`, and a SIGSEGV (signal code 1) of `surfaceflinger` at an address below 0x10000 whose backtrace starts in `android::Layer::setFrameRate(` called from SurfaceFlinger's `setFrameRate` task | Media3's `Surface.setFrameRate` reaches a null dereference that the API 30 image lacks the fix for ([AOSP 162f643](https://android.googlesource.com/platform/frameworks/native/+/162f643)); no toolkit code runs in surfaceflinger |
| `surfaceview-renderworker-api26-27` | API 26-27, exit 80 | `shortMsg=Process crashed.`, and a SIGSEGV of the app on a `hwuiTask<n>` or `RenderThread` thread at an address below 0x1000, right after a SurfaceView teardown (`SurfaceViewImpl: Surface destroyed.` or SurfaceFlinger's `Failed to find layer (SurfaceView - <app>/`) | On Android 8 the only hwui frame work is the SurfaceView position updater, which crashes right after the surface is destroyed |
| `camera-wedge-api32-34` | API 32-34, exit 1 | exactly one failed test with the camera-wedge message (`The camera stack of this process is wedged; later camera tests fail at once.` plus a stuck `CameraDeviceImpl.close` or CameraX lost its cameras), and every other failed test is the fail-fast `An earlier camera test left the camera stack of this process wedged` with the same reason | The emulator's camera services stop answering; the origin test may carry its own body failure; the summary note quotes it (first 300 characters before the wedge text) and counts the fail-fast tests, and `attempt-1/testResults.xml` has every message |
| `camera-wedge-api32-34` | API 32-34, exit 80 | the app's crash `CameraCaptureSessionImpl.finalize() timed out`, and in the ANR trace of the same process one thread with the frames `BufferQueueConsumer::disconnect`, `ProxyConsumerListener::onFrame<Dequeued or Cancelled>` and `BufferQueueProducer::<dequeueBuffer or cancelBuffer>` | The same stuck close, ended by Android before the tests could report it. `dequeueBuffer` or `cancelBuffer` calls its listener while it holds the buffer queue's lock; when the app's `SurfaceView` goes away at that moment, releasing the listener needs the same lock ([AOSP 266f31a](https://android.googlesource.com/platform/frameworks/native/+/266f31ae079915ea8e8f357eb644bf39a7d3ecf2) fixed it in Android 14 QPR1). The camera then never closes, and Android ends the app when a finalizer has waited 10 s for it |
| `systemui-pip-deadlock-api33` | API 33, exit 1 | System UI's log line `[VRI[PipMenuView]#<n>] ... waiting until no queued buffers`, the end of the same System UI process, its ANR trace with a thread in `BLASTBufferQueue::onFrameAvailable(`, and every failed test ended after that log line and at most 60 s after System UI ended. The restarted System UI can deadlock again: each deadlock needs its own three signs and explains only its own period | System UI deadlocks while it resizes the menu of its own picture-in-picture window, and picture-in-picture may not start until Android ends System UI. The resizes come with every activity that enters picture-in-picture with the system bars hidden, with or without the toolkit |

The crash signatures (exit 80 or 82) also need the logcat to hold the runner's start line, no `[FAIL]` line and no failed test in the results: a crash after a genuine failure is not retried, and the summary names the failure. A mix of explained and unexplained failures is never retried either.

Before a `camera-wedge-api32-34` retry, `android.ps1` kills the camera provider and cameraserver and waits up to 60 s for cameraserver to list a camera again. The files of each failed attempt that was retried stay in `attempt-1/` (and `attempt-2/`) with their own `gate.json`.

Every match is reported, retried or not: the summary row says `RETRIED after 80 (APP_CRASH), known platform crash <id>`, with one note per match below it; `gate.json` has an `Attempts` array (folder, exit code, signature, evidence, whether it was retried, and why not) and the same note in `Reasons`; and the job log has a warning annotation when the retry starts. The evidence names the files of a retried attempt as `attempt-<n>/...`. A local run (`-InfraRetries` 0) reports a match as one that would be retried once on CI.

## Code coverage

`-Coverage` measures which lines of the toolkit assemblies (`CommunityToolkit.Maui`, `.Core`, `.MediaElement` and `.Camera`) the device tests run, with [coverlet](https://github.com/coverlet-coverage/coverlet) on Android, the iOS simulator, Mac Catalyst and Windows. In a test run (`testOnly` or `buildAndTest`; a `buildOnly` run collects nothing) the script:

1. builds the toolkit projects the app references, copies their assemblies, with everything the app compiles against, into a temporary folder, instruments them there with coverlet, puts the instrumented copies in place of the toolkit projects' build outputs, and then builds the app with `/p:BuildProjectReferences=false`, so the app is compiled and packaged once, with the instrumented assemblies (in Release on iOS and Mac Catalyst, that includes the ahead-of-time compilation, which therefore runs once). Instrumenting before the build is why a `-Coverage` run builds the app itself, also with `-Target testOnly`: the coverlet process that instrumented the assemblies writes the report, so it must still run when the tests have run, and an app that an earlier run packaged without coverage is built again;
2. runs the app as usual, with `CTM_COVERAGE_DIRECTORY` (an XHarness `--set-env` on iOS and Mac Catalyst, an instrumentation `--arg` on Android). When the tests have run, the headless runner writes the hits of each instrumented assembly there (`CoverageRecorder` in `CommunityToolkit.Maui.DeviceTests.Runners`): on iOS and Mac Catalyst to `<Results>/<project>/coverage/`, on Android to the app's external files folder, which XHarness copies to the same place (`--device-out-folder`);
3. lets coverlet write `<Results>/coverage/<name of the Results folder>.cobertura.xml` (`ios.cobertura.xml` by default; its log is `coverlet.log` there) and puts the original toolkit assemblies back, newer than the app's instrumented copies (it also gives the toolkit projects' intermediate assemblies in `obj` the current time, because building a toolkit project copies them over its build output). The packaged app keeps the instrumented assemblies until it is built again; that build packages the original ones. A run that fails or is stopped (Ctrl+C) puts the original assemblies back as well.

Coverage never changes the exit code, with two exceptions:

* A failed build of the instrumented app fails the run, as any failed build does.
* On Android 11 (API 30) coverage fails the run. The app writes its hits, but Android 11 blocks `adb pull` of the app's external files folder, XHarness's `run-as` fallback needs a debuggable app (the tests run a Release app), and XHarness ends with 84 (`DEVICE_FILE_COPY_FAILURE`), which is retried and fails again. Do not collect Android coverage on API 30.

Otherwise, when collecting fails, for example because the app crashed before it wrote its hits, the script warns and the report is missing. Every test of the three apps that were merged into one, the leak tests included, had the same outcome with and without coverage on all four platforms, and the runs took about as long.

`windows.ps1 -Coverage` collects it for both packagings. The hits files go where `devicetestcoverage.txt` next to the results file says, because a packaged app does not inherit the script's environment; the unpackaged app and the packaged one each make one report. In CI, the Windows (packaged and unpackaged), Android API 36 and 25, newest iOS simulator and Mac Catalyst jobs collect it (the other Android API levels and iOS versions collect none). API 25 takes the other side of the OS version checks: it covered 25 lines and 7 branches that API 36 does not. The `Code Coverage` job of the `Build` workflow publishes one report that merges it with the unit tests' coverage: its job summary in the `Build` run and the `code-coverage-report` artifact (see [CI](#ci)).

`eng/coverage-report.ps1` merges Cobertura files of the unit tests and the device tests into one report (ReportGenerator: HTML, a Markdown summary and a text summary). The Markdown summary, also the `Code Coverage` job summary, starts with the line and branch coverage of all assemblies together, then one folded section per assembly in alphabetical order, labeled with its line and branch coverage. Each line and branch coverage (the totals, each assembly, and each class inside its assembly's section) gets a flag on the scale of [Google's code coverage guidelines](https://testing.googleblog.com/2020/08/code-coverage-best-practices.html): 🔴 below `-Acceptable` (60% by default: needs work now), 🟡 from `-Acceptable` (acceptable, could be better), 🔵 from `-Commendable` (75%: commendable), 🟢 from `-Exemplary` (90%: exemplary, more tests rarely pay off), in the order of the colors of GitHub Copilot's reviews. Lines and branches are flagged separately. It first rewrites every file to repository-relative paths and one class per source file, because the tools and target frameworks name files and classes differently; a line then counts as covered when any test run covered it. It leaves out CsWinRT's generated code (`obj/generated/WinRT.SourceGenerator/`): the Windows builds add thousands of lines of it that no test targets, and the generator lays its files out differently in the packaged and the unpackaged build, so merging them line by line would add lines that exist in neither. Branches are not added up across reports: a line's best branch coverage wins. The unit test coverage must come from the configuration of the device tests (`Release` in CI): a Debug build has more coverable lines (sequence points on braces), so the braces of code that only the Release tests run would count as uncovered. For example:

```bash
dotnet test --project src/CommunityToolkit.Maui.UnitTests -c Release --coverage --coverage-output-format cobertura --coverage-output "$PWD/artifacts/coverage/unit-tests.cobertura.xml"
pwsh eng/devices/ios.ps1 -Project All -Configuration Release -Coverage
pwsh eng/coverage-report.ps1 -Report artifacts/coverage,artifacts/device-tests/ios/coverage
# artifacts/coverage-report/summary.md and artifacts/coverage-report/report/index.html
```

## Trimmed and NativeAOT runs

`/p:CtmDeviceTestsTrimming=full` builds the app fully trimmed, and `/p:CtmDeviceTestsTrimming=nativeaot` compiles it with NativeAOT (Android, iOS and Mac Catalyst). Pass it with `-BuildArgs`, in `Release`:

```bash
pwsh eng/devices/run.ps1 -Platform ios -Configuration Release -BuildArgs '/p:CtmDeviceTestsTrimming=nativeaot'
pwsh eng/devices/run.ps1 -Platform android -Configuration Release -BuildArgs '/p:CtmDeviceTestsTrimming=full'
```

* Only the app changes (`src/CommunityToolkit.Maui.DeviceTests/Directory.Build.props`): it roots xunit, the XHarness runner and the test assemblies, and a Windows build keeps built-in COM on for offline speech-to-text. The app stays where an untrimmed build puts it, so `-Target testOnly` needs no `-BuildArgs`.
* The build fails when the SDK would not trim or compile with NativeAOT, when `DEVICE_TEST_COVERAGE` is `true` or `-Coverage` is passed (coverlet rewrites the toolkit assemblies), and for `nativeaot` on Windows ([dotnet/maui#39053](https://github.com/dotnet/maui/issues/39053)).
* On iOS the CI NativeAOT leg runs with `-XHarnessArgs '--set-env=OBJC_PRINT_EXCEPTION_THROW=YES'`, so the objc runtime logs a backtrace at every Objective-C throw before any unwinding. A crash in the runner's `MarshalObjectiveCException` handler then leaves a stack in the app log.
* Delete the app's `bin` and `obj` folders when you switch modes: the trimmer's incremental check ignores `TrimMode`.
* CI: the `Trimmed Device Tests` check (the `Build` workflow calls `device-tests.yml` with `trimming: full-and-nativeaot`) runs the newest Android API level of the 4 KB `google_apis` image in `device-tests.yml` (`full` and `nativeaot`), the iOS simulator (`nativeaot`) and Windows unpackaged (`full`) on every pull request and push to `main`. From the Actions tab, start the `Device Tests` workflow with that input. After each build, `.github/scripts/check-trimmed-device-test-app.sh` fails the job unless the build used the switch and the trimmer or ILC processed the app.

## Material 3 run

`/p:CtmDeviceTestsMaterial3=true` builds the Android app with `UseMaterial3`, so MAUI registers its Material 3 handlers (EntryHandler2, EditorHandler2, SearchBarHandler2, PickerHandler2, ...) and the runner's activity uses `Maui.Material3.Theme.NoActionBar`. Pass it with `-BuildArgs`:

```bash
pwsh eng/devices/run.ps1 -Platform android -Configuration Release -BuildArgs '/p:CtmDeviceTestsMaterial3=true'
```

* Only the app changes (`src/CommunityToolkit.Maui.DeviceTests/Directory.Build.props`). The build fails for another platform or when a global `UseMaterial3` overrides the app's. `.github/scripts/check-material3-device-test-app.sh` fails when the switch is missing from the app's runtime configuration, and `Material3InfrastructureTests` fails when the running app disagrees with what it was built for. Delete the app's `bin` and `obj` folders when you switch.
* Every Android leg also runs rows with MAUI's Material 3 handlers that the tests register themselves: Entry, Editor and SearchBar in `SelectAllTextBehaviorTests`, and Entry, SearchBar, Picker, DatePicker and TimePicker in `TouchBehaviorInputTests`.
* CI: the `Device Tests (Android newest API, Material 3)` job of the `Device Tests` check runs on the newest 4 KB `google_apis` level; `check-material3-device-test-app.sh` fails the job unless the build used the switch.

## Windows details

* `unpackaged` publishes a self-contained app with `-p:WindowsPackageType=None -p:_CtmDeviceTestUnpackaged=true`; the app project bundles the Windows App SDK in that case (`WindowsAppSDKSelfContained` must not be passed on the command line, it would reach every library) and builds into `bin\unpackaged` and `obj\unpackaged`. In the folders of a packaged build, an unpackaged build keeps the packaged `resources.pri`, which lacks the Windows App SDK resources that the unpackaged app needs, and the app crashes at startup (0xC000027B).
* `packaged` publishes a signed MSIX. The script reuses or creates a self-signed certificate whose subject is the manifest Publisher in `Cert:\CurrentUser\My` and trusts it in `Cert:\LocalMachine\TrustedPeople` (elevation needed once). To remove it (from an elevated shell, because TrustedPeople is machine-wide; the trusted copy has no friendly name, so match the subject): `Get-ChildItem Cert:\CurrentUser\My, Cert:\LocalMachine\TrustedPeople | Where-Object { $_.Subject -eq 'CN=CommunityToolkit.Maui.DeviceTests' -and $_.Issuer -eq $_.Subject } | Remove-Item`.
* The app is launched with `"<Results>\<project>\TestResults-<ApplicationId with dots replaced by underscores>.xml"`; a filtered run adds the category index (`-1` lists the categories in `devicetestcategories.txt`). Capability declarations go in `devicetestcapabilities.txt` in the same folder, one `SkipCapabilities=...` or `RequireCapabilities=...` line each. Packaged apps start through `Run-PackagedAppAndWait.ps1`, which waits for the real app process and reports its exit code.
* The app writes its log next to its results file (`TestResults-<...>.log`, one per category launch), written through at once, so it survives a crash and exists for packaged runs, whose standard output nobody reads. It names each test as it starts (`[STRT]`), every unhandled exception (`[UNHANDLED]`) and every exception as it is thrown (`[THROWN]`, with its callers): a failing WinRT callback, such as a DispatcherQueue handler, ends the app with a stowed exception (0xC000027B) that no unhandled-exception event reports. When a launch crashes or hangs, the verdict quotes the last test that started, the unhandled exceptions and the last exception thrown after that test started. An app that dies during the run leaves an empty results file, which counts as no results (a crash, 80, when its exit code says so).
* After a failure the run folder gets the Application event log (`application-events.txt`); crash dumps go to `dumps/` when the shell is elevated.
* A packaged app may use a camera or the microphone only once a person allowed it: the first time it tries, Windows shows a consent prompt, which nobody answers in a headless run. On a machine with a camera or a microphone, a packaged run therefore skips the tests that open them (the Camera app's camera tests, the offline speech recognition tests) until the app was allowed (Settings > Privacy & security > Camera or Microphone, or once from the visual runner). An unpackaged run follows the "Let desktop apps access your camera/microphone" settings instead.

## Using your own devices

The scripts only touch devices they create or that you name; `run.ps1` follows the same rule, and uses an emulator that is already running or boots an AVD, never an attached device that you did not name with `-DeviceId`. `ios.ps1` grants permissions on, erases or deletes only a simulator it created; a `-Udid` simulator that was shut down is booted for the run and shut down again. It never passes `--reset-simulator` to XHarness, which kills every simulator on the Mac. `android.ps1` stops only an emulator it started. Run one Mac Catalyst test app at a time.

## CI

The device test jobs, in `.github/workflows/device-tests.yml`, run the app on the newest release of every supported major Android and iOS version, on Mac Catalyst and on Windows. The legs:

* Android: the newest release of every major from API 27 (8.1) in `device_tests_android_runtime`, and, where that release ships only as a 16 KB page-size `google_apis_ps16k` image, also the newest 4 KB release of that major; `device_tests_android` adds API 36 and 25 (Android 7.1), and a [Material 3](#material-3-run) leg on the newest 4 KB `google_apis` level. Not API 24. x86_64 emulators on the pinned `ubuntu-NN.NN` runner. Each build of the Android device test app (untrimmed, trimmed, NativeAOT and Material 3) also fails if a 64-bit native library in the APK breaks one of Google's three 16 KB checks (`.github/scripts/check-16kb-page-alignment.py`): LOAD segment alignment, a 16 KB zip offset for uncompressed libraries, and the end of the RELRO segment. So 16 KB page support is checked on every pull request, also while no 16 KB leg runs.
* iOS simulator: the newest runtime of the `xcode-NN` image, and the newest release of every older supported major (`device_tests_ios_runtime`, on `macos-26` and `macos-15`; a leg with `install-runtime: true` downloads its runtime with `xcodes` when the image lacks it).
* Mac Catalyst (the `xcode-NN` image).
* Windows packaged and unpackaged (the pinned `windows-NNNN` runner).
* With `trimming: full-and-nativeaot` (the `Trimmed Device Tests` check), only the trimmed legs run; see [Trimmed and NativeAOT runs](#trimmed-and-nativeaot-runs).

The Ensure CI Always Tests Latest Operating Systems workflow (`.github/workflows/ensure-ci-always-tests-latest-operating-systems.yml`) keeps the Android levels, the workload sets with their Xcode versions and the Ubuntu and Windows runners of the device tests current every night: it opens one pull request, which GitHub Actions approves and auto-merges when CI passes, and one issue for anything a person must do, such as moving to a new `xcode-NN` label. Make its `Run the unit tests of the scripts` job a required check: it runs on every pull request and fails one that changes the workflow files in a way the bot can no longer edit.

Who updates which version:

* **The bot, in its auto-merged pull request:**
  * The workload set and Xcode of each build in `shared.env`, always together: `CommunityToolkitSample_WorkloadSet_Version` and `CommunityToolkitSample_Xcode_Version` move to the newest workload set whose Xcode the current `xcode-NN` image has as a GA release, and `CommunityToolkitLibrary_WorkloadSet_Version` and `CommunityToolkitLibrary_Xcode_Version` move only when the library's Xcode leaves the image. A set that needs an Xcode the image has only as a beta or release candidate waits, with a note in the run summary. In `shared.env`, the bot moves only these four values, and never to another .NET major or minor version.
  * The `google_apis` and `google_apis_ps16k` legs of `device_tests_android_runtime`: a leg rises within its major, and a new major gets a leg. When a major's newest release ships only as a 16 KB image, it gets a `google_apis_ps16k` leg, and the 4 KB leg stays on the newest 4 KB release. When the newest 4 KB image of that major reaches the 16 KB leg's level and no newer 16 KB-only release exists, the 4 KB leg moves to it and the bot removes the 16 KB leg in the same pull request. While a newer 16 KB-only release exists, the 16 KB leg moves up first and the 4 KB leg takes its old level the next night.
  * The `ubuntu-NN.NN` and `windows-NNNN` runners of the jobs that `device_tests` needs (the Android emulator jobs and the Windows device tests): each `runs-on:` label moves to the newest x64 label of its family that the [runner images README](https://github.com/actions/runner-images#available-images) lists once and with no badge (GA). A newer label still in beta or preview waits, with a note in the run summary. Only these jobs move, because the required `Device Tests` check runs them. The unit tests fail a pull request that pins such a label anywhere else in `device-tests.yml`.
* **A person, from the bot's issue:**
  * A move to a new `xcode-NN` label, once the newest workload set needs an Xcode that only that image has. The issue has a ready patch, which also moves the workload sets and keeps a leg for the old iOS major when the old image has a runtime that can run the tests. A repo admin renames the required checks in the `main` ruleset right before the pull request with the patch merges; the issue lists which ones.
  * An `xcode-NN` or `macos-NN` label that GitHub deprecates or drops.
  * An `ubuntu-NN.NN` or `windows-NNNN` label that GitHub deprecates or drops, when the bump pull request doesn't move every job off it, for example: no newer GA label exists yet, `dotnet-build.yml` pins it, the move would rename a required check, a person closed the bump pull request that held the move, or the open bump pull request has a person's commit and doesn't hold the move.
  * Older iOS legs (`device_tests_ios_runtime`): a missing Xcode and, for a leg that uses the image's runtime, a newer or missing runtime, or one that lists no iPhone with one built-in screen.
  * Problems that stop a change or need a choice, such as a failed job of the bot, a bump pull request whose checks failed or that didn't merge, a source the bot can't read, an Android leg that Google dropped, a level that two jobs would share, an image that has no Xcode any workload set needs, or a token that is unusable or expires soon. A wait, such as a runner image that is still rolling out or an Android level without its platforms package, shows only in the run summary and in the bump pull request when there is one.
* **A person, with no reminder. Check these at each .NET MAUI release and each new Android major:**
  * The coverage legs `36` and `25` (`device_tests_android`) and the API 27 `default` leg (`device_tests_android_runtime`).
  * The local AVD hint of `eng/devices/run.ps1` (`Get-RunSystemImagePackage`): it suggests the 16 KB image only for 37.1, the one Android release with no 4 KB image. Add a level when Google ships another 16 KB-only release.
  * Emulator settings: the trimmed and Material 3 legs' `37|37.*` decoder workaround and `ram-size` default (`device_tests_android`), and each leg's `emulator-features` (`device_tests_android_runtime`). A new Android major may need its own. The pull request that adds the major reminds you to check the trimmed and Material 3 legs; a missing setting fails its checks.
  * A new job on the `xcode-NN` label: the label-move patch moves only the five Apple jobs it knows (`pinned_versions.py`).
  * A newer runtime for the iOS legs with `install-runtime: true`.
  * Mac Catalyst's macOS: its jobs run on whatever macOS the `xcode-NN` image has.
  * `java-version` in the workflows. The `windows-latest` jobs of `dotnet-build.yml` move to a new Windows image whenever GitHub moves the label.
  * The Windows SDK (`WindowsSdkPackageVersion` in `Directory.Build.props`) and `MaxVersionTested` in the appxmanifest files.
  * OS minimums: `SupportedOSPlatformVersion` in the csproj files, `minSdkVersion` in the Core `AndroidManifest.xml`, and `MinVersion` in the appxmanifest files. They follow .NET MAUI's (MediaElement needs Android 26). When one rises, remove the device test legs below it.
  * Docs and comments that name versions.
* **A person, by policy (the bot never changes them):** the .NET and .NET MAUI versions: `TOOLKIT_NET_VERSION`, `LATEST_NET_VERSION`, `global.json`, `NetVersion`, `MauiPackageVersion` and the target frameworks. A new .NET major is a draft pull request that a person stages during the previews and merges after GA. How the versions are pinned: [.NET and .NET MAUI Versions](../../.github/copilot-instructions.md#net-and-net-maui-versions).

Every job that runs tests uploads `artifacts/device-tests` and `artifacts/logs`. The `Build` workflow (`dotnet-build.yml`) runs the device test jobs as its `Device Tests` job (a reusable workflow) for pushes to `main` and pull requests, not for tags, and they load the .NET and Xcode versions from `.github/workflows/shared.env`, as the `Build` jobs do. The `Device Tests / Device Tests` job fails when any of the others fails; make it the required status check. To run a subset, start the `Device Tests` workflow from the Actions tab (`workflow_dispatch`) and choose the input `test-filter`, for example `Category=MediaElementAndroid`; a platform with no test of the category fails with 94, and so does the API 25 leg for `MediaElementAndroid`, whose tests skip below API 26.

Every job builds and tests with [`run.ps1`](#one-command-runps1), the command that runs the device tests on your machine: its `Build device test apps` step runs it with `-Target buildOnly` and its `Run device tests` step with `-Target testOnly`, so the job lines in `device-tests.yml` show how to run each platform. The iOS and Android legs that collect no coverage split them over jobs: `Device Tests (iOS app for older iOS versions)` builds the app on the `xcode-NN` image and uploads it as the `ios-simulator-app` artifact, and each `Device Tests (iOS <version> Simulator)` job runs it with `-Target testOnly -Runtime <version>`; `Device Tests (Android app for the other API levels)` builds the app once and uploads it as the `android-app` artifact, and each `Device Tests (Android API <level>)` job runs it on an emulator with `-Target testOnly -DeviceId emulator-5554`. A job that collects coverage skips its build step and runs `-Target buildAndTest` in the test step, because [coverage](#code-coverage) builds the app itself. The jobs restore the NuGet packages (and, on Linux and macOS, the .NET workload packs) from `actions/cache`; the workload packs' key names the SDK that runs and the pinned workload set, and the workload install of every job pins that set, so a new set starts a new cache (Windows has no workload cache). A line names its `-Platform` and passes the `-Configuration` (`DEVICE_TEST_CONFIGURATION`); the test step adds the `-Timeout`. CI builds the app with the pinned `MauiPackageVersion` of `Directory.Build.props`, the .NET MAUI version that the packages declare. Without `-Platform`, `run.ps1` runs every platform that the machine can run and, for a `Category=` filter, leaves out the platforms that have no test of the category; a job runs what it names, and a platform that runs 0 tests fails it with 94.

| Job | `-Platform` | Results folder, below `artifacts/device-tests/` |
| --- | --- | --- |
| Android API 36 and 25 (coverage) | `android`, and `-DeviceId emulator-5554` in the test step, the emulator that the action boots | `android-api36` and `android-api25`, named with `-ResultsFolder` because the coverage upload reads the folder and the report is named after it |
| Android API levels of `device_tests_android_runtime` | `android` with `-Target testOnly -DeviceId emulator-5554`, on the app from the `android-app` artifact | `android-api<level>`, named with `-ResultsFolder` |
| iOS simulator (coverage) | `ios` | `ios` |
| Older iOS simulators (`device_tests_ios_runtime`) | `ios`, and `-Runtime <version>` in the test step | `ios-<version>`, named with `-ResultsFolder` |
| Mac Catalyst (coverage) | `maccatalyst` | `maccatalyst` |
| Windows (coverage) | `windows-packaged` and `windows-unpackaged`, run by Windows PowerShell 5.1 | `windows-packaged` and `windows-unpackaged` |
| Trimmed legs | `android`, `ios` and `windows-unpackaged`, built with `-BuildArgs '/p:CtmDeviceTestsTrimming=<mode>'` | `trimmed-android-api<level>-<mode>`, `ios-nativeaot`, `windows-unpackaged-full` |
| Android Material 3 | `android`, built with `-BuildArgs '/p:CtmDeviceTestsMaterial3=true'` | `android-api<level>-material3` |

The platform script runs in the process of `run.ps1`, so a step gets the script's exit code (such as 94 for an app that produced no results, which fails the step), its `::error` and `::warning` annotations, and the table that it appends to the job summary (`$GITHUB_STEP_SUMMARY`). A Windows step ends with exit code 1 for every failure, because the runner starts a `shell: powershell` step as `powershell -command ". '<script>'"`, which turns a non-zero exit code into 1; the code itself is in the step's annotation and in the last line that `run.ps1` prints (`Exit code: 94 (TEST_RESULTS_MISSING)`). The script reads the `env` of the job (`DEVICE_TEST_COVERAGE`, `DEVICE_TEST_SKIP_CAPABILITIES`, `DEVICE_TEST_REQUIRE_CAPABILITIES` and `TEST_FILTER`), and the log gains the plan that `run.ps1` prints first and its summary last. To replay a job on your machine, set its `env` and run its lines, for example Mac Catalyst:

```bash
export DEVICE_TEST_CONFIGURATION=Release DEVICE_TEST_SKIP_CAPABILITIES=Camera,OnlineSpeechRecognition
pwsh eng/devices/run.ps1 -Platform maccatalyst -Target buildOnly -Configuration "$DEVICE_TEST_CONFIGURATION"
pwsh eng/devices/run.ps1 -Platform maccatalyst -Target testOnly -Configuration "$DEVICE_TEST_CONFIGURATION" -Timeout 00:45:00
```

The jobs build and run the app in `Release` (`DEVICE_TEST_CONFIGURATION`), the configuration that apps ship in; a manual run can choose `Debug` (the `configuration` input) for readable BCL exception messages and line numbers in stack traces. Debug runs every assembly in the Mono interpreter on Android, iOS and Mac Catalyst (MAUI sets `UseInterpreter` for Debug) and trims nothing, which no shipped app does, so it cannot show what only a Release build does:

* Android trims the toolkit and its bindings, and runs compiled code: the methods in the startup profiles of .NET for Android and MAUI ahead of time (profiled AOT), everything else with the JIT. A Java object whose class has a binding that nothing names arrives as a plain `Java.Lang.Object`, because the trimmer removed that binding: cast it to a binding interface with `JavaCast<T>()`, not with a C# cast.
* iOS and Mac Catalyst compile everything ahead of time, with no JIT and no interpreter. Native code can only call a static method marked `[MonoPInvokeCallback]`, and a delegate type that `Marshal.GetDelegateForFunctionPointer` creates needs `[UnmanagedFunctionPointer]`; anything else fails at run time with "Attempting to JIT compile method ... while running in aot-only mode".
* Windows compiles the app ReadyToRun.
* Compiled code is faster than the interpreter, so a test that depends on how long something takes behaves differently, and Mono's conservative stack scanning finds stale references in other places (the leak checks therefore overwrite the main thread's unused stack before they collect).
* UIKit's thread checks are off; the Maui device test app turns them back on (`CheckForIllegalCrossThreadCalls` in its project), because six tests check that the toolkit lets `UIKitThreadAccessException` through.
* BCL exception messages are resource keys on Android, iOS and Mac Catalyst (`System.Resources.UseSystemResourceKeys`), so a test must not compare BCL exception text.

Besides the scripts, the jobs prepare their runners (on iOS, `ios.ps1` itself grants the camera, the microphone and speech recognition on the simulator it creates: it asks simctl, writes what simctl does not grant into the simulator's TCC database, checks every grant there, and when one is missing replaces the simulator and, if the replacement lacks it too, fails with 88): the Android emulator gets a front camera (`-camera-front emulated`) and cold-boots without a snapshot (the action rewrites the AVD's configuration on every start, so a saved snapshot never matched), API 28 also with `-feature -GLDMA,-YUVCache,-YUV420888toNV21` (its x86_64 image is the only one that turns on all three, and the host's YUV converter then aborted the emulator when the camera streamed), the Android 17 legs (37.2, and the trimmed and Material 3 legs on it) with `-feature -HardwareDecoder` (37.0's goldfish H.264 decoder is denied the app's BufferPool memfd by SELinux, so every video failed to decode; the software decoder works, and the Android 17 legs keep it), a `google_apis_ps16k` leg fails unless `adb shell getconf PAGE_SIZE` reports 16384, and the job fails fast without KVM; when the emulator goes away during a run, `android.ps1` says so and does not hand the remaining apps to XHarness, which would wait for it and then try restarts that do not work on a hosted runner; on Mac Catalyst the job grants the camera, the microphone and speech recognition to the test apps in the runner's TCC database (CI only: it needs SIP off; a grant it cannot write only warns, and the job's required capabilities then fail the tests that need it) and installs BlackHole when the runner has no audio input; the Windows job installs Media Foundation first and sets the display to 1920x1080. Every job prints a short runner diagnostics step (CPUs, memory, cameras, audio devices and, on Windows, the speech recognizers and the Windows App Runtime). An app's run is limited to 30 minutes (`-Timeout`), 45 on Mac Catalyst, 50 on Android and 60 on the iOS simulator.

On Android, `android.ps1` restarts adbd as root before each run (the emulator images are userdebug builds). On an API 30 emulator it also turns Bluetooth off (`svc bluetooth disable`, which needs that root: the shell user lacks `BLUETOOTH_ADMIN`; the setting is saved, so the script turns Bluetooth back on at the end when it was on before) and warns when it is still on: Android 11's Bluetooth app can crash while MediaElement tests change media sessions, and its "Bluetooth keeps stopping" dialog holds the window focus for 5 minutes, so no soft keyboard shows. On an emulator on CI it saves the setting `show_ime_with_hard_keyboard=1`, because CI's emulators of API 36 and later report a hardware keyboard, with which Android shows no soft keyboard and the tests that need one are skipped. On every emulator it saves the setting `immersive_mode_confirmations=confirmed`, as a tap on "Got it" does (the setting stays), so Android never shows its message "Viewing full screen": the message's window takes the focus, and once it stayed open for 45 minutes after a restart of System UI. While the API 33 tests run, it checks every 10 s for a deadlocked System UI (`systemui-pip-deadlock-api33` above), saves its stacks and restarts it (logcat tag `CtmDeviceTests`), because Android takes over a minute to end it, or never does. Before the API 33 tests start, it restarts System UI until System UI logs that its theme is already applied (one or two restarts): the first restart of a fresh emulator applies the theme's color overlays again, and during the tests Android would then recreate their activity, which fails the running test and can leave wrong theme colors for later ones. When a run fails for any reason, it saves `<results>/<app>/device-evidence/` before a retry or the emulator's shutdown: Java (`kill -3`, in `anr/`) and native (`debuggerd -b`) stacks of the app, cameraserver and the camera provider, `dumpsys media.camera`, the binder state and logs, dmesg, the process and thread lists, and `/data/anr` and `/data/tombstones`; `collect.log` says what worked. XHarness uninstalls the app as soon as it times out, so it gets 3 minutes more than `-Timeout` and the stacks of a run still going at `-Timeout` are saved first; such a run fails as `TIMED_OUT` (70) whatever XHarness reports afterwards, and `collect.log` says if `kill -3` ended the app. The leg summary names the folder, and a passing run saves nothing.

On iOS, a failed leg also saves `<results>/<app>/device-evidence/` before the simulator is deleted (about 3 minutes at most, best effort, never changes the exit code): `log-media.txt` and `log-errors.txt` (`log show --last 60m` of the media subsystems and of errors and faults, because the xharness log stream dies when logd is killed at launch on iOS 27), `processes.txt` (the simulator's `launchd_sim` and its descendants with start time and age, so a daemon stuck for minutes shows), a 3-second `sample` of each running media daemon, and the app's own crash report (`<app>-*.ips` of this simulator from `~/Library/Logs/DiagnosticReports`, waited for up to 60 s because XHarness stops waiting as soon as any daemon's report exists); `collect.log` says what worked. A passing run saves nothing. Whether the leg passes or fails, a `simctl privacy` grant that does not answer in time saves the processes of the simulator, simctl and CoreSimulatorService to `<results>/privacy-grant-evidence.txt`.

Each job declares its capabilities in its `env` (see [Capability declarations](#capability-declarations)):

| Job | `DEVICE_TEST_SKIP_CAPABILITIES` | `DEVICE_TEST_REQUIRE_CAPABILITIES` |
| --- | --- | --- |
| Every Android job | `OnDeviceSpeech`: the image's on-device recognizer may never respond, and each question would wait 30 s; `OnlineSpeechRecognition`: the online SpeechToTextFromStream rows send audio to the platform's speech service, and CI device tests use no network (rule 12) | `SecondCamera`: the emulator has a back and a front camera, so the two-camera tests fail instead of skipping if it loses one |
| iOS simulator | `OnlineSpeechRecognition`: the online SpeechToTextFromStream rows send audio to the platform's speech service, and CI device tests use no network (rule 12) | `CameraPermission, MicrophonePermission, SpeechRecognitionPermission`: `ios.ps1` grants all three, and the requirement makes a lost grant fail its tests instead of skipping them |
| Mac Catalyst | `Camera`: the runner has none; `OnlineSpeechRecognition`: the online SpeechToTextFromStream rows send audio to the platform's speech service, and CI device tests use no network (rule 12) | `CameraPermission, MicrophonePermission, SpeechRecognitionPermission`: the grant step only warns when it cannot write them, so their tests fail instead of skipping |
| Windows packaged and unpackaged | `VideoRendering`: the runner has no GPU, and whether it renders the H.264 test clip is unknown (48 MediaElement tests); `Camera` | `MediaPlayback`: the job installs Media Foundation (`Server-Media-Foundation`, which the Windows Server runner images do not include) |

A skipped capability is the CI's statement that its runner cannot run those tests; local runs execute them (a Windows 11 ARM64 VM in Parallels, for example, opens the clip but renders no video, so its probe skips the 48 tests visibly). To find out whether a runner can run them now, start the `Device Tests` workflow by hand with `run-everything` checked, which empties the skip lists; when the tests pass, delete the entry from the job. `OnlineSpeechRecognition` stays declared even when a run-everything run passes: CI device tests use no network (rule 12 of [device-tests.instructions.md](../../.github/instructions/device-tests.instructions.md)).

The Windows (packaged and unpackaged), Android API 36 and 25, newest iOS simulator and Mac Catalyst jobs of a `Build` run also collect [code coverage](#code-coverage) (`DEVICE_TEST_COVERAGE` in their `env`) and upload it as `coverage-device-tests-<results folder>`. The `Code Coverage` job of the `Build` workflow (`dotnet-build.yml`) merges these with the unit tests' coverage (`coverage-unit-tests`, from the Windows library build, which runs the unit tests a third time, also in Release, to collect it; only the pinned and latest-.NET MAUI runs can fail the build) into one report with `eng/coverage-report.ps1`: its job summary in the `Build` run, and the HTML report in the `code-coverage-report` artifact. The device test jobs run in a called workflow, whose artifacts belong to the `Build` run, so the job waits for the whole `Device Tests` job. It runs whatever the tests' results are; a tag build has no device tests and merges the unit tests alone. A manual run of the `Device Tests` workflow collects no coverage: nothing merges it there, a run of one app or with a filter covers only part of the tests, and the instrumentation is needless work for it.
