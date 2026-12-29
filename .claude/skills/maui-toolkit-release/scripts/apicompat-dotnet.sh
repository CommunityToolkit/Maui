#!/usr/bin/env bash
# .NET API compatibility of new packages against the last released packages, per target framework (assembly mode).
# Usage: apicompat-dotnet.sh --ids "Pkg.A Pkg.B" --tfms "net10.0 net10.0-android" --baseline-version 1.2.3 \
#            --new-packages-dir <dir with the new .nupkg files> --work <work dir> [--refs-dir <dir>] [--tfm-map base=new]...
# Steps: download baselines from nuget.org, unzip both sets, install the tool, then per package and target framework run
#   compat, strict, and rules (compat plus the two opt-in rules: attributes must match, parameter names).
# --tfms names the NEW package's target frameworks. --tfm-map base=new (repeatable) says the baseline's folder for a
#   new framework has another name, for example net9.0-android35.0=net10.0-android36.0 (write it as base=new).
# --refs-dir: <refs-dir>/[<id>/]base/<tfm> and <refs-dir>/[<id>/]new/<tfm> hold the reference assemblies for each side
#   (plain folders; assembly mode takes plain paths). With no references at all the tool prints no warning and silently
#   misses diagnostics (tested: the rules pass found none of the CP0015 lines it found with references). A partial folder
#   gives CP1002/CP1003. The script prints NOREFS or WARN for both. references/dotnet.md says what goes into a folder.
# Logs: <work>/logs/<id>-<tfm>.<compat|strict|rules>.log, each ending with "exit code: N". Judge every line from the raw logs:
#   strict CP0001/CP0002/CP0008 are additions; CP0014/CP0015 are attribute-only (read the diff: behavior can hide there);
#   CP0006 on an interface apps cannot implement is a false positive.
set -e
ids=; tfms=; base_version=; new_dir=; work=; refs=; tfm_maps=()
usage() { sed -n '2,14p' "$0" >&2; exit 2; }
while [ $# -gt 0 ]; do
  case "$1" in
    --ids) ids=$2; shift ;; --tfms) tfms=$2; shift ;; --baseline-version) base_version=$2; shift ;;
    --new-packages-dir) new_dir=$2; shift ;; --work) work=$2; shift ;; --refs-dir) refs=$2; shift ;;
    --tfm-map) tfm_maps+=("$2"); shift ;;
    *) usage ;;
  esac
  shift
done
[ -n "$ids" ] && [ -n "$tfms" ] && [ -n "$base_version" ] && [ -n "$new_dir" ] && [ -n "$work" ] || usage

base_tfm_for() {
  local new_tfm=$1 pair
  for pair in "${tfm_maps[@]}"; do
    [ "${pair#*=}" = "$new_tfm" ] && { printf '%s' "${pair%%=*}"; return; }
  done
  printf '%s' "$new_tfm"
}

mkdir -p "$work/base" "$work/unzipped/base" "$work/unzipped/new" "$work/logs"
for id in $ids; do
  lower=$(printf '%s' "$id" | tr '[:upper:]' '[:lower:]')
  curl -sSfL -o "$work/base/$id.$base_version.nupkg" "https://api.nuget.org/v3-flatcontainer/$lower/$base_version/$lower.$base_version.nupkg"
  mkdir -p "$work/unzipped/base/$id" "$work/unzipped/new/$id"
  unzip -q -o "$work/base/$id.$base_version.nupkg" -d "$work/unzipped/base/$id"
  # "$id.[0-9]*" keeps CommunityToolkit.Maui from matching CommunityToolkit.Maui.Core.<version>.nupkg
  new_pkg=$(ls "$new_dir"/"$id".[0-9]*.nupkg 2>/dev/null | grep -v '\.symbols\.' | head -1)
  [ -n "$new_pkg" ] || { echo "no new package for $id in $new_dir" >&2; exit 1; }
  unzip -q -o "$new_pkg" -d "$work/unzipped/new/$id"
  diff -u "$work/unzipped/base/$id/$id.nuspec" "$work/unzipped/new/$id/$id.nuspec" > "$work/logs/$id.nuspec.diff" || true
done
[ -x "$work/tool/apicompat" ] || dotnet tool install --tool-path "$work/tool" Microsoft.DotNet.ApiCompat.Tool

covers_base_tfm() {
  local base=$1 tfm
  for tfm in $tfms; do [ "$(base_tfm_for "$tfm")" = "$base" ] && return 0; done
  return 1
}

missing=0; norefs=0
for id in $ids; do
  for dir in "$work/unzipped/base/$id/lib/"*/; do
    [ -d "$dir" ] || continue
    base_tfm=$(basename "$dir")
    covers_base_tfm "$base_tfm" || { echo "MISSING $id: the baseline has $base_tfm, which no --tfms entry covers. A dropped target framework is breaking (use --tfm-map base=new for a rename)."; missing=1; }
  done
  for dir in "$work/unzipped/new/$id/lib/"*/; do
    [ -d "$dir" ] || continue
    new_tfm=$(basename "$dir")
    case " $tfms " in *" $new_tfm "*) ;; *) echo "MISSING $id: the new package has $new_tfm, which --tfms leaves out. Not compared."; missing=1 ;; esac
  done
done
for id in $ids; do
  for tfm in $tfms; do
    base_tfm=$(base_tfm_for "$tfm")
    base_dll="$work/unzipped/base/$id/lib/$base_tfm/$id.dll"; new_dll="$work/unzipped/new/$id/lib/$tfm/$id.dll"
    if [ ! -f "$base_dll" ] || [ ! -f "$new_dll" ]; then
      echo "MISSING $id $tfm: baseline $base_tfm $([ -f "$base_dll" ] && echo present || echo ABSENT), new $tfm $([ -f "$new_dll" ] && echo present || echo ABSENT). Not compared; a dropped or added target framework is itself a finding (use --tfm-map base=new for a rename)."
      missing=1
      continue
    fi
    refargs=()
    if [ -n "$refs" ]; then
      refbase="$refs"; [ -d "$refs/$id" ] && refbase="$refs/$id"
      for side_dir in "$refbase/base/$base_tfm" "$refbase/new/$tfm"; do
        [ -n "$(ls -A "$side_dir" 2>/dev/null)" ] || { echo "NOREFS $id $tfm: $side_dir is missing or empty. The tool will not say so; results for this framework are incomplete."; norefs=1; }
      done
      refargs=(--lref "$refbase/base/$base_tfm" --rref "$refbase/new/$tfm")
    else
      echo "NOREFS $id $tfm: no --refs-dir. The tool will not say so; results are incomplete (attribute and inherited-member diagnostics go missing)."
      norefs=1
    fi
    for mode in compat strict rules; do
      case "$mode" in
        compat) extra=() ;;
        strict) extra=(--strict-mode) ;;
        rules)  extra=(--enable-rule-attributes-must-match --enable-rule-cannot-change-parameter-name) ;;
      esac
      log="$work/logs/$id-$tfm.$mode.log"
      set +e
      "$work/tool/apicompat" -l "$base_dll" -r "$new_dll" "${refargs[@]}" "${extra[@]}" -v High > "$log" 2>&1
      echo "exit code: $?" >> "$log"
      set -e
      unresolved=$(grep -c 'CP100[23]' "$log" || true)
      echo "$id $tfm $mode: $(tail -1 "$log")"
      [ "$unresolved" -gt 0 ] && echo "WARN $id $tfm $mode: $unresolved CP1002/CP1003 lines (unresolved references); results are incomplete until the reference folder is fixed."
    done
  done
done
[ "$missing" = 0 ] || echo "MISSING lines above: some target frameworks were not compared." >&2
[ "$norefs" = 0 ] || echo "NOREFS lines above: build the reference folders and run again before trusting the results." >&2
exit 0
