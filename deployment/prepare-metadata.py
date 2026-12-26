"""Stage the public JSON snapshot for R2 and prepare a separate GitHub mirror."""

import argparse
import os
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory
from zipfile import ZipFile


def git(repository: Path, *args: str, environment: dict[str, str] | None = None) -> str:
    return subprocess.check_output(
        ["git", "-C", str(repository), *args],
        text=True,
        encoding="utf-8",
        env=environment,
    ).strip()


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path, help="The checked-out Snap.Metadata repository")
    parser.add_argument("assets", type=Path, help="Local staging directory for the R2 static prefix")
    parser.add_argument("mirror", type=Path, help="New bare repository path outside the public asset directory")
    args = parser.parse_args()

    source = args.source.resolve(strict=True)
    assets = args.assets.resolve()
    mirror = args.mirror.resolve()
    metadata = assets / "metadata"
    if metadata.exists() or mirror.exists():
        parser.error("metadata and mirror outputs must be new directories; stage updates alongside the live release")

    assets.mkdir(parents=True, exist_ok=True)
    mirror.parent.mkdir(parents=True, exist_ok=True)
    revision = git(source, "rev-parse", "HEAD")
    with TemporaryDirectory(dir=assets.parent) as temporary:
        staging = Path(temporary)
        worktree = staging / "snapshot"
        worktree.mkdir()
        archive = staging / "metadata.zip"
        git(source, "archive", "--format=zip", "-o", str(archive), revision, "Genshin", "LICENSE", "README.md")
        with ZipFile(archive) as package:
            package.extractall(worktree)

        env = dict(os.environ, GIT_AUTHOR_DATE=git(source, "show", "-s", "--format=%aI", revision))
        env["GIT_COMMITTER_DATE"] = env["GIT_AUTHOR_DATE"]
        git(worktree, "init", "--initial-branch=main")
        git(worktree, "-c", "core.autocrlf=false", "add", "--", "Genshin", "LICENSE", "README.md")
        git(
            worktree,
            "-c", "user.name=FurinaChronicle",
            "-c", "user.email=metadata@dakang233.com",
            "commit", "-m", f"Publish Snap.Metadata {revision}",
            environment=env,
        )
        git(worktree, "clone", "--bare", "--no-hardlinks", "--", str(worktree), str(mirror))
        git(mirror, "remote", "remove", "origin")
        git(mirror, "repack", "-a", "-d")
        git(mirror, "fsck", "--no-dangling")
        metadata.mkdir()
        for entry in ("Genshin", "LICENSE", "README.md"):
            (worktree / entry).replace(metadata / entry)

    print(f"Snap.Metadata {revision} published as {git(mirror, 'rev-parse', 'HEAD')}")


if __name__ == "__main__":
    main()
