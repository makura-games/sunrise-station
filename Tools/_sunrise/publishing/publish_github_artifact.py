#!/usr/bin/env python3

import requests
import os
import xml.etree.ElementTree as ET
from validate_publish import validate_cdn_url

GITHUB_TOKEN = os.environ["GITHUB_TOKEN"]
PUBLISH_TOKEN = os.environ["PUBLISH_TOKEN"]
ARTIFACT_ID = os.environ["ARTIFACT_ID"]
GITHUB_REPOSITORY = os.environ["GITHUB_REPOSITORY"]
VERSION = os.environ['GITHUB_SHA']

# Параметры инфраструктуры передаются через переменные окружения.
ROBUST_CDN_URL = validate_cdn_url(os.environ["ROBUST_CDN_URL"])
FORK_ID = os.environ["PUBLISH_FORK_ID"].strip()
if not FORK_ID:
    raise ValueError("PUBLISH_FORK_ID is required")

def main():
    print("Fetching artifact URL from API...")
    artifact_url = get_artifact_url()
    print(f"Publishing artifact {ARTIFACT_ID} to Robust.Cdn")

    data = {
        "version": VERSION,
        "engineVersion": get_engine_version(),
        "archive": artifact_url
    }
    headers = {
        "Authorization": f"Bearer {PUBLISH_TOKEN}",
        "Content-Type": "application/json"
    }
    resp = requests.post(f"{ROBUST_CDN_URL}fork/{FORK_ID}/publish", json=data, headers=headers)
    resp.raise_for_status()
    print("Publish succeeded!")

def get_artifact_url() -> str:
    headers = {
        "Authorization": f"Bearer {GITHUB_TOKEN}",
        "X-GitHub-Api-Version": "2022-11-28"
    }
    resp = requests.get(f"https://api.github.com/repos/{GITHUB_REPOSITORY}/actions/artifacts/{ARTIFACT_ID}/zip", allow_redirects=False, headers=headers)
    resp.raise_for_status()

    return resp.headers["Location"]

def get_engine_version() -> str:
    # Sunrise edit: git describe не работает для форка движка и неполного клона, версия берётся из файла сборки.
    root = ET.parse(os.path.join("RobustToolbox", "MSBuild", "Robust.Engine.Version.props")).getroot()
    version = root.findtext("PropertyGroup/Version")
    assert version, "Engine version is missing"
    return version.strip()


if __name__ == '__main__':
    main()
