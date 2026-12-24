"""Lists the assets an Addressables build put into more than one bundle.

usage: python Tools/AddressablesAudit/check_layout.py [buildlayout_*.json]
       Without a path: the newest layout in Library/com.unity.addressables/BuildReports.
Exit 0 = no duplicated asset, 1 = duplicates listed, 2 = no layout found.

An asset is duplicated when a bundle includes it implicitly (no Addressables entry of its own) and so does another
bundle. Give it one owner: move the entries that share it into one group, or add it to a Shared* group.
"""
import collections
import glob
import json
import os
import sys

REPORTS = "Library/com.unity.addressables/BuildReports/buildlayout_*.json"
TOP = 40


def main():
    path = sys.argv[1] if len(sys.argv) > 1 else max(glob.glob(REPORTS), key=os.path.getmtime, default=None)
    if path is None:
        print("No build layout found. Enable Generate Build Layout and build the content.")
        return 2
    with open(path, encoding="utf-8") as stream:
        layout = json.load(stream)
    refs = {ref["rid"]: ref for ref in layout["references"]["RefIds"]}
    file_bundle, bundle_group, total = {}, {}, 0
    for rid, ref in refs.items():
        if ref["type"]["class"] != "BuildLayout/Bundle":
            continue
        group = ref["data"].get("Group", {}).get("rid")
        bundle_group[rid] = refs[group]["data"]["Name"] if group in refs else ref["data"]["Name"]
        total += ref["data"]["FileSize"]
        for file in ref["data"]["Files"]:
            file_bundle[file["rid"]] = rid

    copies = collections.defaultdict(list)
    for ref in refs.values():
        if ref["type"]["class"] == "BuildLayout/DataFromOtherAsset":
            copies[ref["data"]["AssetGuid"]].append(ref["data"])

    duplicates = []
    for guid, rows in copies.items():
        if len(rows) < 2:
            continue
        sizes = [row["SerializedSize"] + row["StreamedSize"] for row in rows]
        groups = sorted({bundle_group[file_bundle[row["File"]["rid"]]] for row in rows})
        duplicates.append((sum(sizes) - max(sizes), rows[0]["AssetPath"], groups))

    print(f"{os.path.basename(path)}: {len(bundle_group)} bundles, {total / 1e6:,.0f} MB")
    redundant = sum(size for size, _, _ in duplicates)
    print(f"duplicated assets: {len(duplicates)}, redundant uncompressed: {redundant / 1e6:,.1f} MB")
    per_set = collections.Counter()
    for size, _, groups in duplicates:
        per_set[" + ".join(groups)] += size
    for name, size in per_set.most_common():
        print(f"  {size / 1e6:8.1f} MB  {name}")
    for size, asset, groups in sorted(duplicates, reverse=True)[:TOP]:
        print(f"  {size / 1e6:8.2f} MB  {asset}  [{' + '.join(groups)}]")
    return 1 if duplicates else 0


if __name__ == "__main__":
    sys.exit(main())
