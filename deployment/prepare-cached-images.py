"""Populate static PNG files using verified cache keys and the existing client metadata."""

import argparse
from collections import Counter
from hashlib import sha1
import json
from pathlib import Path
import re
import shutil
from zipfile import ZIP_STORED, ZipFile


URL_ROOTS = (
    "https://hutao.dakang233.com",
    "https://static-hutao.dakang233.com",
    "https://api.snaphutaorp.org",
    "https://api.hutaorp.org",
    "https://static.snaphutaorp.org",
    "https://static.hutaorp.org",
    "https://api.snapgenshin.cn",
    "https://static.snapgenshin.cn",
    "https://api.snapgenshin.com",
    "https://static.snapgenshin.com",
)
PNG_MAGIC = b"\x89PNG\r\n\x1a\n"
ICON_TOKEN = re.compile(rb"\b(?:UI|Skill|Eff)_[A-Za-z0-9_]{1,150}\b")
STATIC_CATEGORY = re.compile(rb'StaticRaw\("([A-Za-z]+)"')
GUIDE_CATEGORY = re.compile(rb'\{ "([A-Za-z]+)", (\d+) \}')
QUALITY_NAME = re.compile(rb"\bQUALITY_[A-Z_]+\b")


def write_archive(directory: Path, path: Path) -> None:
    temporary = path.with_suffix(".zip.partial")
    try:
        with ZipFile(temporary, "w", compression=ZIP_STORED) as archive:
            for image in sorted(directory.glob("*.png")):
                archive.write(image, image.name)
        temporary.replace(path)
    finally:
        temporary.unlink(missing_ok=True)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("cache", type=Path, help="Existing ImageCache directory")
    parser.add_argument("--additional-cache", type=Path, action="append", default=[], help="Additional ImageCache directory")
    parser.add_argument("metadata", type=Path, help="Snap.Metadata Git working tree")
    parser.add_argument("--additional-metadata", type=Path, action="append", default=[], help="Additional local Snap.Metadata tree or CHS folder")
    parser.add_argument("client", type=Path, help="Snap.Hutao.Remastered application source directory")
    parser.add_argument("assets", type=Path, help="Staging directory for /_assets")
    args = parser.parse_args()

    guide = args.client / "ViewModel" / "Guide" / "StaticResource.cs"
    revisions = GUIDE_CATEGORY.findall(guide.read_bytes())
    categories = {category for category, _ in revisions}
    initial_categories = {category.decode("ascii") for category, revision in revisions if int(revision) > 0}
    # The normal attack icons are composed by WeaponTypeIconConverter.
    tokens = {b"Skill_A_01", b"Skill_A_02", b"Skill_A_03", b"Skill_A_04", b"Skill_A_Catalyst_MD"}
    for metadata in [args.metadata, *args.additional_metadata]:
        locale = metadata / "Genshin" / "CHS"
        if not locale.is_dir():
            locale = metadata
        for path in locale.rglob("*.json"):
            tokens.update(ICON_TOKEN.findall(path.read_bytes()))
    for pattern in ("*.cs", "*.xaml"):
        for path in args.client.rglob(pattern):
            if {"bin", "obj"}.intersection(path.relative_to(args.client).parts):
                continue
            content = path.read_bytes()
            categories.update(STATIC_CATEGORY.findall(content))
            tokens.update(ICON_TOKEN.findall(content))
    quality = args.client / "Model" / "Intrinsic" / "QualityType.cs"
    tokens.update(b"UI_" + name for name in QUALITY_NAME.findall(quality.read_bytes()))

    for token in tuple(tokens):
        if token.startswith(b"UI_AvatarIcon_"):
            character = token.removeprefix(b"UI_AvatarIcon_").removeprefix(b"Side_")
            tokens.update(
                prefix + character
                for prefix in (b"UI_AvatarIcon_Side_", b"UI_Costume_", b"UI_Gacha_AvatarIcon_", b"UI_Gacha_AvatarImg_")
            )
            tokens.update((token + b"_Card", token + b"_Circle"))
        if token.startswith(b"UI_NameCardPic_"):
            tokens.update((token + b"_P", token + b"_Alpha"))
        if token.startswith(b"UI_EquipIcon_"):
            tokens.add(b"UI_Gacha_" + token.removeprefix(b"UI_"))
        if token.startswith(b"UI_MonsterIcon_"):
            tokens.add(b"UI_MonsterSmallIcon_" + token.removeprefix(b"UI_MonsterIcon_"))

    cache_files = {}
    for directory in [args.cache, *args.additional_cache]:
        for path in directory.iterdir():
            if path.is_file():
                cache_files.setdefault(path.name.upper(), path)
    copied = Counter()
    for category in sorted(categories):
        output = args.assets / "raw" / category.decode("ascii")
        prefixes = [f"{root}/static/raw/".encode("ascii") + category + b"/" for root in URL_ROOTS]
        for token in sorted(tokens):
            name = token + b".png"
            for prefix in prefixes:
                cached = cache_files.get(sha1(prefix + name).hexdigest().upper())
                if cached is None:
                    continue
                with cached.open("rb") as source:
                    if source.read(len(PNG_MAGIC)) != PNG_MAGIC:
                        continue
                output.mkdir(parents=True, exist_ok=True)
                destination = output / name.decode("ascii")
                if not destination.exists():
                    shutil.copyfile(cached, destination)
                    copied[category.decode("ascii")] += 1
                break

    image_root = args.assets / "raw"
    if not image_root.exists():
        raise SystemExit("No matching PNG files were found in this cache.")

    archives = args.assets / "zip"
    archives.mkdir(exist_ok=True)
    size = 0
    for directory in sorted(image_root.iterdir()):
        if not directory.is_dir():
            continue
        path = archives / f"{directory.name}.zip"
        if not path.exists() or copied[directory.name]:
            write_archive(directory, path)
        if directory.name in initial_categories:
            size += path.stat().st_size

    size_manifest = args.assets / "size.json"
    temporary = size_manifest.with_suffix(".json.partial")
    temporary.write_text(
        json.dumps(dict.fromkeys(("original_full", "original_minimum", "tiny_full", "tiny_minimum"), size)),
        encoding="utf-8",
    )
    temporary.replace(size_manifest)
    print(f"Recovered {sum(copied.values())} PNGs in {len(copied)} categories, archive bytes {size}")
    print(json.dumps(dict(sorted(copied.items()))))


if __name__ == "__main__":
    main()
