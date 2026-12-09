"""Export native summoner grades and local rosters used by the room rotation picker.

Usage: python export_encounters.py GAME_DIRECTORY Res/battlefields
Requires UnityPy. Run after exporting the panoramas.
"""
import argparse
from pathlib import Path
import re
import xml.etree.ElementTree as ET

import UnityPy


def export(game, output):
    labels = {a.attrib["label"].removeprefix("Summon_")
              for a in ET.parse(output / "catalog.xml").getroot()}
    encounters = {}
    for bundle in sorted((game / "AliceInCradle_Data/StreamingAssets/summon").glob("*.dat")):
        for obj in UnityPy.load(str(bundle)).objects:
            if obj.type.name != "TextAsset":
                continue
            asset = obj.read()
            key = asset.m_Name.removesuffix(".summon")
            if key not in labels:
                continue
            grade = re.search(r"(?im)^[ \t]*#GRADE[ ,\t]+(\d+)", asset.m_Script)
            enemies = set(re.findall(r"(?im)^[ \t]*%EN(?:_OD)?[ ,\t]+(\w+)", asset.m_Script))
            if grade is None:
                raise ValueError(f"Missing grade for {key}")
            encounters[key] = (grade[1], sorted(enemies))

    root = ET.Element("encounters")
    for key, (grade, enemies) in sorted(encounters.items()):
        ET.SubElement(root, "summoner", key=key, grade=grade, enemies=" ".join(enemies))
    ET.indent(root)
    ET.ElementTree(root).write(output / "encounters.xml", encoding="utf-8", xml_declaration=True)
    print(f"{len(encounters)} native encounter scripts; labels without scripts: {sorted(labels - encounters.keys())}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    export(args.game, args.output)
