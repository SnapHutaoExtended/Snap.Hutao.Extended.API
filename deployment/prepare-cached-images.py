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
    "https://api.snaphutaorp.org",
    "https://api.hutaorp.org",
    "https://static.snaphutaorp.org",
    "https://static.hutaorp.org",
    "https://api.snapgenshin.cn",
    "https://static.snapgenshin.cn",
)
PNG_MAGIC = b"\x89PNG\r\n\x1a\n"
ICON_TOKEN = re.compile(rb"\b(?:UI|Skill|Eff)_[A-Za-z0-9_]{1,150}\b")
STATIC_CATEGORY = re.compile(rb'StaticRaw\("([A-Za-z]+)"')
GUIDE_CATEGORY = re.compile(rb'\{ "([A-Za-z]+)", \d+ \}')


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("cache", type=Path, help="Existing ImageCache directory")
    parser.add_argument("metadata", type=Path, help="Snap.Metadata Git working tree")
    parser.add_argument("client", type=Path, help="Snap.Hutao.Remastered application source directory")
    parser.add_argument("assets", type=Path, help="Staging directory for /_assets")
    args = parser.parse_args()

    guide = args.client / "ViewModel" / "Guide" / "StaticResource.cs"
    categories = set(GUIDE_CATEGORY.findall(guide.read_bytes()))
    tokens = set()
    for path in (args.metadata / "Genshin" / "CHS").glob("*.json"):
        tokens.update(ICON_TOKEN.findall(path.read_bytes()))
    for path in args.client.rglob("*.cs"):
        if not {"bin", "obj"}.intersection(path.relative_to(args.client).parts):
            content = path.read_bytes()
            categories.update(STATIC_CATEGORY.findall(content))
            tokens.update(ICON_TOKEN.findall(content))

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

    cache_files = {path.name.upper(): path for path in args.cache.iterdir() if path.is_file()}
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
        if not path.exists():
            with ZipFile(path, "w", compression=ZIP_STORED) as archive:
                for image in sorted(directory.glob("*.png")):
                    archive.write(image, image.name)
        size += path.stat().st_size

    (args.assets / "size.json").write_text(
        json.dumps(dict.fromkeys(("original_full", "original_minimum", "tiny_full", "tiny_minimum"), size)),
        encoding="utf-8",
    )
    print(f"Recovered {sum(copied.values())} PNGs in {len(copied)} categories, archive bytes {size}")
    print(json.dumps(dict(sorted(copied.items()))))


if __name__ == "__main__":
    main()
