#!/usr/bin/env python3
"""Builds the ready-made profiles in profiles/ from the layouts of a LoupixDeck configuration.

    python3 scripts/profiles.py <LoupixDeck configuration folder>

It only reads the configuration. Each file is a .loupixprofile package, the same as the export of
LoupixDeck: the chosen workspaces, their icons and buttons of its own. Macros, other workspaces and
the serial number of the deck stay out.
"""
import copy
import json
import re
import sys
import uuid
import zipfile
from datetime import datetime, timezone
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
CONFIG = "config_razer-stream-controller.json"
DEVICE = {
    "SourceDeviceSlug": "razer-stream-controller", "SourceDeviceName": "Razer Stream Controller",
    "SourceTouchButtonCount": 14, "SourceColumns": 4, "SourceRows": 3,
    "SourceRotaryButtonCount": 6, "SourceHasSideStrips": True,
}
APP_VERSION = "1.85.0"

# Buttons: (color, [(command, *parameters)]). "@Name" is a workspace of the same profile.
GUID = r"[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}"

PROFILES = [
    dict(file="ColorDials-DaVinci-Resolve", name="DaVinci Resolve (ColorDials)", source="Resolve VEN",
         description="Color wheels, palettes and the Edit page of DaVinci Resolve. Buttons 1 to 3 open Wheels, Color and Edit.",
         workspaces=[("TEST Wheels", "Wheels"), ("TEST Color", "Color"), ("TEST Edit", "Edit")],
         buttons=[("#ff00b4ff", [("System.GotoWorkspace", "@Wheels"), ("ColorDials.Open.Primary",)]),
                  ("#ffba68c8", [("System.GotoWorkspace", "@Color"), ("System.GotoPage", "1")]),
                  ("#ffffa726", [("System.GotoWorkspace", "@Edit")])]),
    dict(file="ColorDials-Capture-One", name="Capture One (ColorDials)", source="Capture One",
         description="All Capture One adjustments of ColorDials. Button 1 opens Photo, button 2 opens the choice of dials.",
         workspaces=[("Home", "Photo")],
         buttons=[("#fffd8a2d", [("System.GotoPage", "1")]), ("#ffd2d2d2", [("System.GotoPage", "2")])]),
]


def strings(node):
    if isinstance(node, dict):
        for value in node.values():
            yield from strings(value)
    elif isinstance(node, list):
        for value in node:
            yield from strings(value)
    elif isinstance(node, str):
        yield node


def commands(node):
    """Names of all commands, both as {Name, Parameters} and as text such as 'A(1) && B'."""
    if isinstance(node, dict):
        if "Name" in node and "Parameters" in node:
            yield node["Name"]
        for key, value in node.items():
            if isinstance(value, str) and value and "Command" in key:
                yield from (part.split("(")[0].strip() for part in value.split("&&"))
            else:
                yield from commands(value)
    elif isinstance(node, list):
        for value in node:
            yield from commands(value)


def build(spec, config, folder):
    source = next(p for p in config["Profiles"] if p["Name"] == spec["source"])
    profile = {k: copy.deepcopy(v) for k, v in source.items() if k not in ("Workspaces", "SimpleButtons")}
    profile["Name"] = spec["name"]
    profile["Workspaces"] = []
    ids = {}
    for old, new in spec["workspaces"]:
        workspace = copy.deepcopy(next(w for w in source["Workspaces"] if w["Name"] == old))
        workspace["Name"] = new
        ids["@" + new] = workspace["Id"]
        profile["Workspaces"].append(workspace)
    profile["HomeWorkspaceId"] = profile["Workspaces"][0]["Id"]

    profile["SimpleButtons"] = []
    for index, original in enumerate(sorted(source["SimpleButtons"], key=lambda b: b["Id"])):
        color, actions = spec["buttons"][index] if index < len(spec["buttons"]) else ("Black", [])
        command = [{"Name": n, "Parameters": [ids.get(p, p) for p in ps]} for n, *ps in actions] or None
        button = copy.deepcopy(original)
        button["States"] = [dict(copy.deepcopy(original["States"][0]), Command=command, LedColor=color, Layers=[])]
        button.update(DefaultStateId=button["States"][0]["Id"], Command=command, Mode=0)
        profile["SimpleButtons"].append(button)

    # New ids that stay the same between builds, so the file says nothing about the original deck.
    text = json.dumps({"Profile": profile}, indent=2)
    for old in set(re.findall(rf'"Id": "({GUID})"', text)):
        text = text.replace(old, str(uuid.uuid5(uuid.NAMESPACE_URL, spec["file"] + old)))
    payload = json.loads(text)

    names = sorted(set(commands(payload)))
    foreign = [n for n in names if not n.startswith(("ColorDials.", "System."))]
    assets = sorted({s for s in strings(payload) if s.startswith("assets/")})
    private = [s for s in strings(payload) if re.search(r"[A-Za-z]:\\|/home/|Users", s)]
    known = {w["Id"] for w in payload["Profile"]["Workspaces"]}
    lost = set(re.findall(GUID, text)) - set(re.findall(rf'"Id": "({GUID})"', text))
    if foreign or private or lost or "System.Macro" in names or payload["Profile"]["HomeWorkspaceId"] not in known:
        sys.exit(f"{spec['file']}: not safe to share: {foreign} {private} {lost} {names}")

    plugin = json.loads((ROOT / "plugin.json").read_text())
    manifest = {
        "FormatVersion": 1, "ConfigSchemaVersion": config["Version"], "Kind": "Profile", "Name": spec["name"],
        "Description": spec["description"], **DEVICE, "AppVersion": APP_VERSION,
        "ExportedUtc": datetime.now(timezone.utc).isoformat(timespec="seconds"),
        "RequiredPlugins": [{"Id": plugin["id"], "Name": plugin["name"], "Version": plugin["version"], "ProjectUrl": plugin["projectUrl"]}],
        "ReferencedCommands": names, "Assets": assets, "Macros": [], "PayloadFile": "payload.json",
    }
    target = ROOT / "profiles" / (spec["file"] + ".loupixprofile")
    target.parent.mkdir(exist_ok=True)
    with zipfile.ZipFile(target, "w", zipfile.ZIP_DEFLATED) as package:
        package.writestr("manifest.json", json.dumps(manifest, indent=2))
        package.writestr("payload.json", text)
        for asset in assets:
            package.write(folder / asset, asset)
    print(target.name, f"{target.stat().st_size // 1024} KB,", len(names), "commands,", len(assets), "icons")


if __name__ == "__main__":
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    folder = Path(sys.argv[1])
    config = json.loads((folder / CONFIG).read_text(encoding="utf-8-sig"))
    for spec in PROFILES:
        build(spec, config, folder)
