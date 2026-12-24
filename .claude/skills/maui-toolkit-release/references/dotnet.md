# .NET, NuGet and MAUI practices

Load this when the repo has packable csproj or nuspec files.

## API compatibility

- Use Microsoft.DotNet.ApiCompat.Tool in assembly mode per target framework: `bash <skill dir>/scripts/apicompat-dotnet.sh --help`. It runs three passes per framework: compat, strict, and rules (compat plus `--enable-rule-attributes-must-match --enable-rule-cannot-change-parameter-name`, which are the only way to see CP0014 and CP0015).
- Assembly mode: `--lref` and `--rref` take plain paths (a folder or a comma-separated file list). The `<key>|<dir>` form belongs to package mode only: `--(baseline-)package-assembly-references '<full framework moniker>|<dir>'`, for example `.NETCoreApp,Version=v11.0+android,Version=v37.0|<dir>`, never `net11.0-android37.0|<dir>`.
- Package mode may not evaluate the baseline: check that it reports something before trusting it.
- Reference folders (`--refs-dir <refs>/base/<tfm>` and `<refs>/new/<tfm>`, or `<refs>/<package id>/...` per package). Each side needs every assembly the package references. With no references at all, the tool prints no warning and silently misses diagnostics: in a test, the rules pass found none of the CP0015 lines it found with references. With some missing, it prints CP1002/CP1003 (unresolved references). The script prints NOREFS for a missing or empty folder and WARN for CP1002/CP1003. A folder holds:
  - the package's own sibling assemblies from that side (for example Core for the Maui package);
  - the .NET reference pack (`<dotnet root>/packs/Microsoft.NETCore.App.Ref/<version>/ref/<tfm>/*.dll`);
  - the MAUI libraries (Core, Controls.Core, Controls.Xaml, Essentials, Graphics) and the Microsoft.Extensions.* dependencies from `~/.nuget/packages/<id>/<version>/lib/<tfm>`;
  - per platform: the Android, iOS, Mac Catalyst or Windows reference pack, plus the Xamarin.AndroidX and Windows App SDK libraries the package uses, at the versions each side was built with.
  Link or copy them in; the first folder to provide a file name wins.
- The script compares both packages' `lib/` folders with `--tfms`. A target framework that exists on only one side, or that `--tfms` leaves out, prints a MISSING line: it was not compared, and a dropped or added framework is itself a finding. For a renamed one pass `--tfm-map <baseline tfm>=<new tfm>`.
- Baselines come from nuget.org. The new packages come from the CI artifact at the target (not a local pack), so the result matches what CI built.
- Strict mode reports additions as breaks in reverse: CP0001, CP0002 and CP0008 are additions. CP0014 and CP0015 are attribute-only, but behavior can hide in attribute arguments (a changed binding mode shows only as CP0015). CP0006 on an interface apps cannot implement is a false positive.
- Repos with `EnablePackageValidation` and a baseline version already run this in the build.
- Judge every line from the raw logs. A cheaper summary has been wrong before.

## Dependencies

- Diff the nuspecs between the last release and the CI packages. A raised floor (for example Microsoft.Maui.Controls) can break template apps with NU1605 because the template pins the older version.
- Write a Setup bullet with the exact `PackageReference` line to use.
- Smoke-test a new-template app with the CI-built packages before publishing.

## Toolchain floors

A raised Roslyn reference in analyzers or source generators can break older SDKs and IDEs. That is breaking (Setup).

## OS minimums

- A raised minimum is breaking (Setup).
- A new API that needs a newer OS should carry `[SupportedOSPlatform("<platform><version>")]`, under the platform `#if` on shared declarations. Flag it if it is missing.

## Deprecations

- A new `[Obsolete]` is a warning, so it is not breaking (an error-level one is). The message names the replacement.
- Many libraries remove `[Obsolete]` APIs only in the major release that moves to a new .NET version. Follow the repo's rule and flag removals outside it.

## Culture

If the range touches formatting, parsing or casing, run the unit tests under tr-TR (Turkish `i`, comma decimal) and verify any culture claim in the notes: `dotnet test -- --culture tr-TR` (xUnit v3), or `LANG=tr_TR.UTF-8 LC_ALL=tr_TR.UTF-8 dotnet test` on macOS or Linux.

## Trimming and NativeAOT

If the packages claim trim or AOT safety, confirm the CI's trim or AOT checks passed at the target. A newly claimed support is a highlight.

## NuGet publishing

Tag builds build, sign and push, often behind an approval-gated environment. After approval, check `https://api.nuget.org/v3-flatcontainer/<id lowercase>/index.json` for the version, then the dependencies and README.

## XML docs

Where missing docs are build errors, check that the XML docs carry the facts the written docs state ([docs.md](docs.md)).

## Samples in notes

Compile each sample in a scratch project against the target.
