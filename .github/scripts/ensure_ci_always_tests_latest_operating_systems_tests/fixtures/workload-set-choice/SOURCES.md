# Fixture sources (workload-set-choice)

Downloaded 2026-12-18 from NuGet (https://api.nuget.org) and recorded in the research folder `design/evidence-nuget-net10/` of the Xcode RC job.

| Fixture | Source | What was kept |
|---|---|---|
| `net10-sets.tsv` | `sets-summary.txt` (the iOS and Mac Catalyst manifest of every set of bands 10.0.100 and 10.0.400, from `data/microsoft.net.workloads.workloadset.json` in each `microsoft.net.workloads.<band>` nupkg), `manifests-xcode.txt` (`xcode.recommendedVersion` from `data/WorkloadDependencies.json` of each manifest nupkg) and `published-dates.txt` (publish time from the NuGet registration5-gz-semver2 index) | One row per set, 41 in all: set version (the package version converted as `workload_set_version` does), band, publish time in UTC, listed flag, the iOS and Mac Catalyst Xcode. Sorted by publish time. |

sha256 of the three source files: `sets-summary.txt` `cb4bd8e7bb7d17a66366544af4849aa312655bc4f82a42b7b910fb25a045aa67`, `manifests-xcode.txt` `c15855f3674b67e175db1f0270ff7aacbe727fc563b4fc3b639992bfc1146cf0`, `published-dates.txt` `d6f4833e121ee712b8dc97ea2f7b76ea8742d3d058f9759be68f35de85bdd424`.

Used by the replay in `test_workload_set_choice.py`. Bands 10.0.200 and 10.0.300 are not in the table: no manifest data was downloaded for them.
