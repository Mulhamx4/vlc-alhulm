"""Plan 5, C8: every English text the app shows has an Arabic line in strings.ar.json, and no Arabic line is
left without a text that uses it.

The app translates two ways (Controls/Loc.cs): Loc.T("…") in code, and a pass over the visual tree after
layout that translates whatever text is on screen. So "shown" text is collected from where it is written:
  - C#: the first string of the calls that put text on screen (Loc.T, Ui.Text, ShowMessageAsync, MenuEntry …);
  - XAML: Text / Content / Header / PlaceholderText / ToolTip / AutomationProperties.Name attributes;
  - Assets/settings.json: page labels and titles, section titles, row labels, captions and options.
A text is covered when Loc would find it: the exact key, the key without trailing dots ("Search…"), or a
pattern key ("{0} items"). Text that needs no translation (numbers, keys, file names, brand names) is skipped.

  python tools/check_strings.py           list what is missing and what is unused; exit 1 when any is
  python tools/check_strings.py --quiet   the totals only
"""
import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
APP = ROOT / "windows" / "src" / "VlcAlHulm"
CORE = ROOT / "windows" / "src" / "VlcAlHulm.Core"  # the logic without WinUI (bar names, the default playlist name …)
STRINGS = APP / "Assets" / "strings.ar.json"
SETTINGS = APP / "Assets" / "settings.json"

# Calls whose first string literal argument (after the owner, for the Ui.* helpers) is shown text.
CALLS = [
    r"Loc\.T\(",
    r"Ui\.Text\([^,()]+,\s*",
    r"Ui\.Field\([^,()]+,\s*\"[^\"]*\",\s*",  # its placeholder
    r"ShowMessageAsync\(",
    r"ConfirmAsync\(",
    r"new DialogFrame\([^,()]+,\s*",
    r"new MenuEntry\(",
    r"FlowButton\(",
    r"SetName\([^,()]+,\s*",
    r"Feedback\([^,()]+,\s*",
]
CALL = re.compile(r"(?:" + "|".join(CALLS) + r")\"((?:[^\"\\]|\\.)*)\"")
# Further shown arguments: ShowMessageAsync / ConfirmAsync's message and action; DialogFrame's primary
# button and cancel text.
SECOND = re.compile(r"(?:ShowMessageAsync|ConfirmAsync)\(\"(?:[^\"\\]|\\.)*\",\s*\"((?:[^\"\\]|\\.)*)\"(?:,\s*\"((?:[^\"\\]|\\.)*)\")?")
DIALOG = re.compile(r"new DialogFrame\([^;]*?cancel:\s*\"((?:[^\"\\]|\\.)*)\"")
DIALOG_PRIMARY = re.compile(r"new DialogFrame\([^,()]+,\s*\"(?:[^\"\\]|\\.)*\",\s*[^,]+,\s*\"((?:[^\"\\]|\\.)*)\"")
# In menu lists: new("Label", …) as a MenuEntry; in the command list, a PlayerCommand's name and section.
MENU_NEW = re.compile(r"new\(\"((?:[^\"\\]|\\.)*)\"\s*,")
COMMAND = re.compile(r"new\(\"[a-z0-9.\-]+\",\s*\"((?:[^\"\\]|\\.)*)\",\s*\"((?:[^\"\\]|\\.)*)\"")
XAML_ATTR = re.compile(r"\b(?:Text|Content|Header|PlaceholderText|ToolTipService\.ToolTip|AutomationProperties\.Name)=\"([^\"{]*)\"")

SKIP = re.compile(
    r"^(?:|\s+|[\d\s.,:%×+\-/<>?…·()\[\]|=*#&@!]+|[A-Z]|F\d+|Ctrl|Alt|Shift|Space|esc|VLC|VLC الحلم|.*[؀-ۿ].*|"
    r"[a-z0-9_.\-]+|[a-z]+/[a-z0-9\-]+|.*\.(?:mp4|mkv|mp3|srt|png|json|m3u8?|log|exe|dll)|https?://.*|[A-Z][a-z]+[A-Z]\w*)$"
)


# Names shown as they are in both languages: each language in its own script, fonts, formats and filters.
NAMES = {
    "Deutsch", "Español", "Français", "Italiano", "Nederlands", "Polski", "Português", "Türkçe", "Русский", "中文",
    "日本語", "한국어", "IBM Plex Sans Arabic", "Noto Sans Arabic", "Readex Pro", "Direct3D 11", "DXVA 2", "HTML",
    "JPG", "PNG", "TIFF", "UTF-8", "UTF-16", "Bob", "Yadif", "Yadif (2x)", "Goom", "projectM",
    "Local0", "Local1", "Local2", "Local3",
}
COLOUR = re.compile(r"^#[0-9A-Fa-f]{6}$")


def unescape(text: str) -> str:
    return text.replace('\\"', '"').replace("\\n", "\n").replace("\\\\", "\\")


def sources():
    # Generated/ holds icon path data, not text.
    files = list(APP.rglob("*.cs")) + list(CORE.rglob("*.cs"))
    return [p for p in files if not {"obj", "bin", "Generated"} & set(p.parts)]


def shown_texts():
    found: dict[str, str] = {}

    def add(text: str, where: str):
        for line in unescape(text).split("\n"):
            line = line.strip()
            if not SKIP.match(line) and line not in NAMES and not COLOUR.match(line) and line not in found:
                found[line] = where

    for path in sorted(sources()):
        source = path.read_text(encoding="utf-8-sig")
        # Interpolated strings ($"…") are built at run time: Loc matches them by pattern keys, not checked here.
        source = re.sub(r"\$@?\"(?:[^\"\\]|\\.)*\"", '""', source)
        rel = path.relative_to(APP.parent).as_posix()
        for m in CALL.finditer(source):
            add(m.group(1), rel)
        for m in SECOND.finditer(source):
            for g in m.groups():
                if g:
                    add(g, rel)
        for pattern in (DIALOG, DIALOG_PRIMARY, MENU_NEW):
            for m in pattern.finditer(source):
                add(m.group(1), rel)
        for m in COMMAND.finditer(source):
            add(m.group(1), rel)
            add(m.group(2), rel)
    for path in sorted(APP.glob("*.xaml")):
        for m in XAML_ATTR.finditer(path.read_text(encoding="utf-8-sig")):
            add(m.group(1), path.name)
    settings = json.loads(SETTINGS.read_text(encoding="utf-8-sig"))
    for group in settings["groups"]:
        add(group.get("title") or "", "settings.json")
    for page in (page for group in settings["groups"] for page in group["categories"]):
        for key in ("label", "title"):
            add(page.get(key) or "", "settings.json")
        for section in page.get("sections", []):
            add(section.get("title") or "", "settings.json")
            for row in section.get("rows", []):
                for key in ("label", "caption"):
                    add(row.get(key) or "", "settings.json")
                for option in row.get("options") or []:
                    add(str(option), "settings.json")
    return found


def is_pattern(key: str) -> bool:
    return re.search(r"\{(\d|n)\}", key) is not None


def covered(text: str, exact: set, patterns: list) -> bool:
    if text in exact:
        return True
    trimmed = text.rstrip("…. ")
    if trimmed != text and trimmed in exact:
        return True
    return any(p.match(text) for p in patterns)


def main() -> int:
    quiet = "--quiet" in sys.argv
    strings = json.loads(STRINGS.read_text(encoding="utf-8-sig"))
    exact = {k for k in strings if not is_pattern(k)}
    patterns = [
        re.compile("^" + re.sub(r"\\\{(\d|n)\\\}", r"(.+)", re.escape(k)) + "$") for k in strings if is_pattern(k)
    ]
    shown = shown_texts()
    missing = sorted((t, w) for t, w in shown.items() if not covered(t, exact, patterns))

    # A translation is used when its text is shown, or (a pattern key, or text built at run time) when each of
    # its literal pieces appears somewhere in the source.
    corpus = "\n".join(p.read_text(encoding="utf-8-sig") for p in sources() + list(APP.glob("*.xaml")) + [SETTINGS])
    corpus = unescape(corpus)
    unused = []
    for key in strings:
        if key in shown:
            continue
        pieces = [piece.strip() for piece in re.split(r"\{(?:\d|n)\}", key)]
        pieces = [piece for piece in pieces if len(piece.strip(" .,:;…\"'«»()")) >= 3]
        if pieces and not all(piece in corpus for piece in pieces):
            unused.append(key)

    print(f"{len(shown)} shown texts, {len(strings)} translations: {len(missing)} missing, {len(unused)} unused")
    if not quiet:
        for text, where in missing:
            print(f"  missing  {text!r}  ({where})")
        for key in unused:
            print(f"  unused   {key!r}")
    return 1 if missing or unused else 0


if __name__ == "__main__":
    sys.exit(main())
