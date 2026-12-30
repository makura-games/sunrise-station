#!/usr/bin/env python3

"""Заменяет официальный движок приватным форком той же версии."""

import shutil
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

ENGINE_DIR = Path("RobustToolbox")
VERSION_FILE = Path("MSBuild") / "Robust.Engine.Version.props"


def get_version(engine: Path) -> str:
    version = ET.parse(engine / VERSION_FILE).getroot().findtext("PropertyGroup/Version")
    if not version or not version.strip():
        raise ValueError(f"Engine version is missing in {engine}")
    return version.strip()


def use_private_engine(private_engine: Path) -> str:
    # Клиенты скачивают официальный движок по номеру версии, поэтому сервер обязан быть на той же версии.
    expected = get_version(ENGINE_DIR)
    actual = get_version(private_engine)
    if actual != expected:
        raise ValueError(
            f"Private engine version {actual} does not match the pinned version {expected}. "
            "Update RobustToolbox or select another private_engine_ref."
        )

    shutil.rmtree(ENGINE_DIR)
    shutil.move(private_engine, ENGINE_DIR)
    return actual


def main() -> None:
    if len(sys.argv) != 2:
        raise SystemExit("Usage: use_private_engine.py <private engine directory>")

    try:
        version = use_private_engine(Path(sys.argv[1]))
    except (OSError, ValueError, ET.ParseError) as error:
        print(f"::error::{error}", file=sys.stderr)
        raise SystemExit(1)

    print(f"Using private engine {version}")


if __name__ == "__main__":
    main()
