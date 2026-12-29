#!/usr/bin/env python3
"""Create or refresh a copy of this skill under another name (a "vendored" copy). Dry run unless --go.

Create:
  vendor-skill.py (--from-local <skill dir> | --source <owner/repo> --tag vX.Y.Z) --name <new name> \
      --description-file <file> --dest <folder> [--compatibility "<text>"] [--go]
Refresh (keeps name, description, compatibility and upstream-name; updates version and every other file):
  vendor-skill.py (--from-local <skill dir> | --source <owner/repo> --tag vX.Y.Z) --refresh --dest <folder> [--go]

--from-local  a folder that holds the upstream SKILL.md (for example skills/publish-a-release in a clone)
--source/--tag  download the upstream release with gh and read skills/*/SKILL.md from it
--dest        the vendored skill folder; its last path part must equal --name (the Agent Skills rule)
Only the six portable frontmatter fields are written. The body of SKILL.md and the files in references/, scripts/, assets/
and LICENSE are copied unchanged; stale files in those folders are removed. Other files in --dest are left alone.
"""
import argparse
import difflib
import io
import pathlib
import re
import shutil
import subprocess
import sys
import tarfile
import tempfile

MANAGED = ("references", "scripts", "assets")


def split_skill(text):
    match = re.match(r"^---\n(.*?\n)---\n(.*)$", text, flags=re.S)
    if not match:
        sys.exit("SKILL.md has no frontmatter")
    return match.group(1), match.group(2)


def top_level_keys(front):
    """Return {key: raw text including its continuation lines}, in order."""
    result, key, lines = {}, None, []
    for line in front.splitlines(keepends=True):
        top = re.match(r"^([A-Za-z][A-Za-z0-9_-]*):", line)
        if top:
            if key:
                result[key] = "".join(lines)
            key, lines = top.group(1), [line]
        elif key:
            lines.append(line)
    if key:
        result[key] = "".join(lines)
    return result


def scalar(raw):
    return raw.split(":", 1)[1].strip().strip('"')


def metadata_value(raw, name):
    match = re.search(r"^\s+%s:\s*\"?([^\"\n]*)\"?\s*$" % re.escape(name), raw, flags=re.M)
    return match.group(1) if match else None


def fetch_source(args, workdir):
    if args.from_local:
        folder = pathlib.Path(args.from_local)
        if not (folder / "SKILL.md").is_file():
            sys.exit("no SKILL.md in " + str(folder))
        return folder
    if not (args.source and args.tag):
        sys.exit("give --from-local, or --source and --tag")
    download = subprocess.run(["gh", "api", "repos/%s/tarball/%s" % (args.source, args.tag)], capture_output=True)
    if download.returncode != 0:
        sys.exit("could not download %s at %s: %s" % (args.source, args.tag, download.stderr.decode("utf-8", "replace").strip()))
    data = download.stdout
    root = pathlib.Path(workdir) / "upstream"
    with tarfile.open(fileobj=io.BytesIO(data), mode="r:gz") as tar:
        for member in tar.getmembers():
            parts = pathlib.PurePosixPath(member.name).parts
            if len(parts) < 3 or parts[1] != "skills" or ".." in parts or member.islnk() or member.issym():
                continue
            target = root.joinpath(*parts[2:])
            if member.isdir():
                target.mkdir(parents=True, exist_ok=True)
            elif member.isfile():
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_bytes(tar.extractfile(member).read())
    folders = [p.parent for p in root.glob("*/SKILL.md")]
    if len(folders) != 1:
        sys.exit("expected exactly one skill folder under skills/ in %s, found %d" % (args.tag, len(folders)))
    return folders[0]


def build_frontmatter(args, source_keys, existing_keys):
    upstream_name = scalar(source_keys["name"])
    version = metadata_value(source_keys["metadata"], "version")
    source_repo = metadata_value(source_keys["metadata"], "source")
    if args.refresh:
        if not existing_keys:
            sys.exit("--refresh needs an existing SKILL.md in --dest")
        name_raw = existing_keys["name"]
        description_raw = existing_keys["description"]
        compat_raw = existing_keys.get("compatibility", "")
        upstream_name = metadata_value(existing_keys["metadata"], "upstream-name") or upstream_name
    else:
        if not (args.name and args.description_file):
            sys.exit("create needs --name and --description-file")
        name_raw = "name: %s\n" % args.name
        description = pathlib.Path(args.description_file).read_text(encoding="utf-8").strip()
        if "<" in description or ">" in description:
            sys.exit("the description must not contain angle brackets (Claude Code escapes them)")
        if len(description) > 1024:
            sys.exit("the description is %d characters; the limit is 1024" % len(description))
        description_raw = "description: >-\n" + "".join("  %s\n" % line for line in description.splitlines())
        compat_raw = ("compatibility: %s\n" % args.compatibility) if args.compatibility else source_keys.get("compatibility", "")
    license_raw = source_keys.get("license", "license: MIT\n")
    metadata = 'metadata:\n  version: "%s"\n  source: "%s"\n  upstream-name: "%s"\n' % (version, source_repo, upstream_name)
    return "---\n" + name_raw + description_raw + license_raw + compat_raw + metadata + "---\n"


def plan_files(source_dir, skill_text):
    files = {"SKILL.md": skill_text.encode("utf-8")}
    if (source_dir / "LICENSE").is_file():
        files["LICENSE"] = (source_dir / "LICENSE").read_bytes()
    for folder in MANAGED:
        for path in sorted((source_dir / folder).rglob("*")) if (source_dir / folder).is_dir() else []:
            if path.is_file() and "__pycache__" not in path.parts:
                files[str(path.relative_to(source_dir))] = path.read_bytes()
    return files


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--from-local")
    parser.add_argument("--source")
    parser.add_argument("--tag")
    parser.add_argument("--name")
    parser.add_argument("--description-file")
    parser.add_argument("--compatibility")
    parser.add_argument("--dest", required=True)
    parser.add_argument("--refresh", action="store_true")
    parser.add_argument("--allow-folder-mismatch", action="store_true", help="staging only: the folder name may differ from the skill name; rename it before committing")
    parser.add_argument("--go", action="store_true", help="write the files")
    args = parser.parse_args()

    dest = pathlib.Path(args.dest)
    with tempfile.TemporaryDirectory() as workdir:
        source_dir = fetch_source(args, workdir)
        source_front, body = split_skill((source_dir / "SKILL.md").read_text(encoding="utf-8"))
        source_keys = top_level_keys(source_front)
        existing_keys = None
        if (dest / "SKILL.md").is_file():
            existing_front, _ = split_skill((dest / "SKILL.md").read_text(encoding="utf-8"))
            existing_keys = top_level_keys(existing_front)
        frontmatter = build_frontmatter(args, source_keys, existing_keys)
        vendored_name = scalar(top_level_keys(frontmatter.split("---\n")[1])["name"])
        if dest.name != vendored_name and not args.allow_folder_mismatch:
            sys.exit("the folder name '%s' must equal the skill name '%s'" % (dest.name, vendored_name))
        files = plan_files(source_dir, frontmatter + body)

    added, changed, removed = [], [], []
    for rel, data in files.items():
        current = dest / rel
        if not current.is_file():
            added.append(rel)
        elif current.read_bytes() != data:
            changed.append(rel)
    for folder in MANAGED:
        if (dest / folder).is_dir():
            for path in (dest / folder).rglob("*"):
                rel = str(path.relative_to(dest))
                if path.is_file() and rel not in files:
                    removed.append(rel)
    print("vendored skill: %s -> %s" % (vendored_name, dest))
    print("added %d, changed %d, removed %d" % (len(added), len(changed), len(removed)))
    for label, items in (("add", added), ("change", changed), ("remove", removed)):
        for rel in items:
            print("  %s %s" % (label, rel))
    if "SKILL.md" in changed:
        old = (dest / "SKILL.md").read_text(encoding="utf-8").splitlines(keepends=True)
        new = files["SKILL.md"].decode("utf-8").splitlines(keepends=True)
        sys.stdout.writelines(list(difflib.unified_diff(old, new, "SKILL.md (current)", "SKILL.md (new)"))[:200])
    if not args.go:
        print("dry run: nothing written. Add --go to write.")
        return
    for rel in removed:
        (dest / rel).unlink()
    for rel, data in files.items():
        target = dest / rel
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(data)
    for path in sorted((p for p in dest.rglob("*") if p.is_dir()), reverse=True):
        if not any(path.iterdir()):
            path.rmdir()
    print("written.")


main()
