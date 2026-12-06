import json
import re
import sys
from pathlib import Path

json_token = re.compile(r'"(?:\\.|[^"\\])*"|//[^\r\n]*|/\*[\s\S]*?\*/')
trailing_comma = re.compile(r'"(?:\\.|[^"\\])*"|,(?=\s*[}\]])')

def read_json(path):
    text = path.read_text(encoding="utf-8-sig")
    text = json_token.sub(lambda m: m[0] if m[0][0] == '"' else "", text)
    text = trailing_comma.sub(lambda m: m[0] if m[0][0] == '"' else "", text)
    return json.loads(text)

if __name__ == "__main__":
    root = Path(sys.argv[1])
    manifest_files = sorted(root.rglob("manifest.json"))
    manifests = {}
    errors = []
    files_checked = 0
    for manifest_file in manifest_files:
        try:
            manifest = read_json(manifest_file)
            unique_id = manifest["UniqueID"].lower()
            if unique_id in manifests:
                errors.append(f"Duplicate UniqueID: {unique_id}")
            manifests[unique_id] = manifest
            entry_dll = manifest.get("EntryDll")
            if entry_dll and not (manifest_file.parent / entry_dll).is_file():
                errors.append(f"Missing EntryDll: {manifest_file} {entry_dll}")
        except (ValueError, KeyError) as error:
            errors.append(f"{manifest_file}: {error}")

    def check_sources(node, path, cp_root):
        global files_checked
        if isinstance(node, dict):
            for key, value in node.items():
                if key == "FromFile" and isinstance(value, str) and "{{" not in value:
                    files_checked += 1
                    relative = value.replace("\\", "/")
                    if not (cp_root / relative).is_file() and not (path.parent / relative).is_file():
                        errors.append(f"Missing case-sensitive file: {path.relative_to(root)}: {value}")
                check_sources(value, path, cp_root)
        elif isinstance(node, list):
            for value in node:
                check_sources(value, path, cp_root)

    json_count = 0
    for path in sorted(root.rglob("*.json")):
        json_count += 1
        try:
            data = read_json(path)
            cp_root = next((parent for parent in path.parents if (parent / "manifest.json").exists()), root)
            check_sources(data, path, cp_root)
        except (ValueError, UnicodeError) as error:
            errors.append(f"{path.relative_to(root)}: {error}")

    for entry in manifests.values():
        deps = entry.get("Dependencies") or []
        owner = entry.get("ContentPackFor")
        if owner is not None:
            deps = [*deps, owner]
        external = sorted({item["UniqueID"] for item in deps
                           if item.get("IsRequired", True) and item["UniqueID"].lower() not in manifests})
        print(f'{entry["UniqueID"]} {entry["Version"]}', "External required:", ", ".join(external) or "-")

    print(f"{len(manifests)} unique manifests, {json_count} JSON files, {files_checked} literal FromFile paths")
    if errors:
        print(*errors, sep="\n", file=sys.stderr)
        sys.exit(1)
