"""
Which settings actually do something.

A setting is "wired" when app code outside the settings screen reads it: its id appears, in
quotes, in a .cs file other than the files that only draw and store settings, and not only in a
comment, a write or a player panel's editor row (see sources(); no code builds an id from parts).
Each row of Assets/settings.json carries that answer as "wired"; the settings screen shades the
rows that are not wired as incomplete.

  python tools/audit_settings.py           list the unwired settings per category
  python tools/audit_settings.py --write   stamp "wired" on every row of settings.json
  python tools/audit_settings.py --check   exit 1 when a stamp differs from the code (CI)
"""
import json, re, sys
from pathlib import Path

sys.stdout.reconfigure(encoding="utf-8")
APP = Path(__file__).resolve().parent.parent / "windows" / "src" / "VlcAlHulm"
SETTINGS = APP / "Assets" / "settings.json"
# These draw, store and persist every setting alike: a mention there does not apply one.
SETTINGS_UI = {"SettingsView.cs", "SettingControls.cs", "SettingsStore.cs"}


def sources():
    """
    The app's code that can read a setting. Left out, because they name a setting without applying
    it: whole-line comments, the player panels' editor rows (Kit.Row: they show and change a value,
    like the settings screen) and writes (Set("id", …)).
    """
    for path in APP.rglob("*.cs"):
        parts = set(path.relative_to(APP).parts)
        if parts & {"bin", "obj"} or path.name in SETTINGS_UI:
            continue
        lines = path.read_text(encoding="utf-8").splitlines()
        kept = (line for line in lines if not line.lstrip().startswith("//") and "Kit.Row(" not in line)
        yield re.sub(r'\bSet\("[^"]*"', "", "\n".join(kept))


def rows(model):
    for group in model["groups"]:
        for category in group["categories"]:
            for section in category["sections"]:
                for row in section["rows"]:
                    yield category["id"], row


def wired_ids(model):
    code = "\n".join(sources())
    return {row["id"] for _, row in rows(model) if f'"{row["id"]}"' in code}


def stamp(model):
    """Sets "wired" on every row; gen_settings.py calls this too, so regenerating keeps the stamps."""
    wired = wired_ids(model)
    for _, row in rows(model):
        row["wired"] = row["id"] in wired


def main():
    model = json.loads(SETTINGS.read_text(encoding="utf-8"))
    wired = wired_ids(model)
    all_rows = list(rows(model))

    if "--check" in sys.argv:
        wrong = [row["id"] for _, row in all_rows if row.get("wired") is not (row["id"] in wired)]
        if wrong:
            print(f"{len(wrong)} settings have a 'wired' stamp that does not match the code: {', '.join(wrong)}")
            print("Run: python tools/audit_settings.py --write")
            sys.exit(1)
        print(f"ok: {len(wired)} of {len(all_rows)} settings wired, stamps match the code")
        return

    if "--write" in sys.argv:
        stamp(model)
        with open(SETTINGS, "w", encoding="utf-8") as f:
            json.dump(model, f, ensure_ascii=False, indent=1)
        print(f"stamped {SETTINGS.name}: {len(wired)} of {len(all_rows)} settings wired")
        return

    print(f"{len(wired)} of {len(all_rows)} settings wired")
    by_category = {}
    for category, row in all_rows:
        if row["id"] not in wired:
            by_category.setdefault(category, []).append(row["id"])
    for category, ids in by_category.items():
        print(f"\n{category}: {len(ids)} not wired")
        for i in ids:
            print("  " + i)


if __name__ == "__main__":
    main()
