"""
Reads every "Settings - <category>" frame of the Figma export and writes the
settings model the app renders: windows/src/VlcAlHulm/Assets/settings.json.

Each category is a list of sections; each section has rows. A row's control type
is recognised from how the Figma file draws it:

  Toggle instance                 -> toggle      (value: true/false)
  'Dropdown' frame                -> dropdown    (value: shown option)
  'Values' frame with labels      -> segmented   (options, value: highlighted one)
  'Values' frame of colour chips  -> swatches    (options: hex colours)
  'wrapper' > 'range'             -> slider      (value 0..1 from the thumb, tick labels)
  field + 'Browse' button         -> browse
  button alone on the right       -> button      (caption)
  field with a colour chip        -> color       (value: hex)
  plain field                     -> text        (value: text, may be empty)

Rows after "Advanced Options" are marked advanced (hidden until expanded).
Run:  python tools/gen_settings.py
"""
import json, glob, os, re, sys

import audit_settings  # tools/audit_settings.py: which rows the app applies

sys.stdout.reconfigure(encoding="utf-8")
HERE = os.path.dirname(os.path.abspath(__file__))
NODES = os.path.join(HERE, "..", "design", "figma", "nodes")
OUT = os.path.join(HERE, "..", "windows", "src", "VlcAlHulm", "Assets", "settings.json")

# Sidebar order and grouping, as in the Figma settings sidebar.
GROUPS = [
    ("App", ["global", "interface", "privacy", "controls"]),
    ("Media", ["playback", "video", "audio", "subtitles", "library"]),
    ("System", ["network", "performance", "recording", "extensions"]),
]
LABELS = {"global": "General"}
# Icon names from IconData (generated) or Controls/ExtraIcons.cs (drawn from the sidebar vectors).
ICONS = {
    "global": "preferences", "interface": "cursor", "privacy": "shield", "controls": "hotkeys",
    "playback": "triangle", "video": "video", "audio": "waveform", "subtitles": "captions",
    "library": "folder", "network": "streaming", "performance": "preferences", "recording": "record",
    "extensions": "extension",
}

# The Figma file draws each dropdown closed, so it only shows the chosen value.
# These are the choices behind them (VLC's own choices where VLC has the setting).
LANGS = ["System language", "English", "العربية", "Deutsch", "Español", "Français", "Italiano",
         "日本語", "한국어", "Nederlands", "Polski", "Português", "Русский", "Türkçe", "中文"]
AUTO_ON_OFF = ["Automatic", "On", "Off"]
SIZES = ["Small", "Medium", "Large"]
# Values the mock-up shows mid-drag; the player starts from the neutral ones.
DEFAULTS = {
    "video/hue": 0.5,
    "video/brightness": 0.5,
    "video/contrast": 0.5,
    "video/saturation": 0.5,
    "video/gamma": 0.5,
    # Plan 1, note 6: empty means the video's file name (the "1" came from the Figma example).
    "video/file-name-prefix": "",
    # Plan 1, note 12: the slider runs 0.5 s to 5 s; one second to start.
    "subtitles/show-feedback-for": 1 / 9,
    # Plan 1, Y2: as on YouTube, the controls hide in the window too, after 3 s (the slider runs 0 to 10 s).
    "interface/auto-hide-the-controls": "Always",
    "interface/hide-after": 0.3,
    # Plan 1, Y5: Autoplay (the bar switch) is this row the other way round, on by default as on YouTube
    # and as the player always did; the Figma example had it on.
    "playback/stop-after-each-item": False,
}

# Rows the app adds to a Figma section, first in it: (category, section title) -> rows.
EXTRA_ROWS = {
    # Plan 1, Y4 (Q6): YouTube's keys by default, VLC's on request.
    # Plan 1, note 4: the player starts without the sidebar; the app remembers the last choice here.
    ("interface", "Window"): [
        {"label": "Show the sidebar in the player", "info": False, "type": "toggle", "value": False},
        # Plan 1, note 17 (Q4): files and folders are picked in the app's own browser, or Windows' dialog.
        {"label": "Choose files with", "info": False, "type": "dropdown", "value": "App browser"},
        # Plan 1, note 19: the floating mini window settles in a screen corner, or stays where it is left.
        {"label": "Mini window position", "info": False, "type": "dropdown", "value": "Corners"},
    ],
    # Plan 4, U6: the Arabic font after Inter (Controls/AppFonts.cs).
    ("interface", "Skin"): [
        {"label": "Arabic font", "info": False, "type": "dropdown", "value": "IBM Plex Sans Arabic"},
    ],
    # Plan 1, note 12: which corner the pill over the video uses.
    ("subtitles", "On-Screen Messages"): [
        {"label": "Feedback position", "info": False, "type": "dropdown", "value": "Top right"},
    ],
    ("controls", "Keyboard Shortcuts"): [
        {"label": "Shortcut style", "info": False, "type": "dropdown", "value": "YouTube"},
    ],
}

# Rows the app adds at the end of a Figma section.
EXTRA_ROWS_LAST = {
    # Plan 1, note 6: the snapshot also goes to the clipboard.
    ("video", "Snapshots"): [
        {"label": "Also copy to clipboard", "info": False, "type": "toggle", "value": False},
    ],
    # Plan 5, C6: the folder of app.log.
    ("global", "Diagnostics"): [
        {"label": "Open logs folder", "info": False, "type": "button", "caption": "Open"},
    ],
}

OPTIONS = {
    "controls/shortcut-style": ["YouTube", "VLC"],
    "interface/choose-files-with": ["App browser", "System dialog"],
    "interface/mini-window-position": ["Corners", "Free"],
    "subtitles/feedback-position": ["Top right", "Top left", "Bottom right", "Bottom left"],
    "interface/arabic-font": ["IBM Plex Sans Arabic", "Noto Sans Arabic", "Readex Pro"],
    "global/interface-language": ["English", "العربية"],
    "global/log-details": ["Errors only", "Errors and warnings", "Everything (debug)"],
    "global/log-format": ["Plain text", "HTML"],
    "global/system-log-facility": ["User", "Daemon", "Local0", "Local1", "Local2", "Local3"],
    "interface/resize-window-to-fit-video": ["Never", "When a video opens", "Always"],
    "interface/open-fullscreen-on": ["Current screen", "Primary screen", "Secondary screen"],
    "interface/auto-hide-the-controls": ["In fullscreen only", "Always", "Never"],
    "interface/show-a-popup-when-the-track-changew": ["When minimized", "Always", "Never"],
    "interface/bring-vlc-to-the-front-when-playback-starts": ["Video", "Video and audio", "Never"],
    "controls/single-click-on-the-video": ["Play / Pause", "Nothing"],
    "controls/double-click-on-the-video": ["Toggle fullscreen", "Nothing"],
    "controls/scroll-wheel": ["Volume", "Seek", "Nothing"],
    "controls/horizontal-scroll": ["Seek", "Volume", "Nothing"],
    "playback/continue-where-you-left-off": ["Always", "Ask", "Never"],
    "playback/preferred-video-quality": ["Best available", "1080p", "720p", "480p", "360p"],
    "playback/preferred-menu-language": LANGS,
    "playback/repeat": ["Off", "Current item", "All"],
    "playback/when-playback-finishes": ["Stop", "Close the player", "Quit"],
    "playback/default-optical-drive": ["-"],
    "playback/repair-damaged-avi-files": ["Ask", "Always", "Never"],
    "playback/time-shift-buffer-size": SIZES,
    "video/deinterlacing": AUTO_ON_OFF,
    "video/method": ["Automatic", "Blend", "Bob", "Discard", "Linear", "Mean", "X", "Yadif", "Yadif (2x)"],
    "video/aspect-ratio": ["Automatic", "1:1", "4:3", "5:4", "16:9", "16:10", "2.21:1", "2.35:1", "2.39:1"],
    "video/crop": ["None", "16:10", "16:9", "4:3", "1.85:1", "2.21:1", "2.35:1", "2.39:1", "5:3", "5:4", "1:1"],
    "video/zoom": ["Fit", "1:4", "1:2", "Original size", "2:1"],
    "video/position-in-the-window": ["Center", "Top", "Bottom", "Left", "Right"],
    "video/format": ["PNG", "JPG", "TIFF"],
    "video/size": ["Same as video", "Window size"],
    "video/time-shift-buffer-size": SIZES,
    "audio/output-device": ["System default"],
    "audio/speaker-setup": ["Automatic", "Mono", "Stereo", "2.1", "4.0", "5.1", "7.1"],
    "audio/replay-gain": ["Off", "Track", "Album"],
    "audio/equalizer-preset": ["None"],  # filled from libvlc's presets at run time
    "audio/spatial-audio-mode": ["Headphone virtualization", "Speakers"],
    "audio/preferred-audio-language": LANGS,
    "audio/visualizer": ["Disabled", "Spectrometer", "Scope", "Spectrum", "VU meter", "Goom", "projectM"],
    "audio/detect-dolby-surround": AUTO_ON_OFF,
    "audio/resampling-quality": ["Fast", "Balanced", "Best"],
    "audio/media-role": ["Video", "Music", "Communication", "Game", "Notification", "Animation",
                         "Production", "Accessibility", "Test"],
    "audio/visualization-size": ["Match window", "Small", "Medium", "Large"],
    "subtitles/preferred-language": LANGS,
    "subtitles/text-encoding": ["Automatic", "UTF-8", "UTF-16", "Windows-1256 (Arabic)", "ISO-8859-6 (Arabic)",
                                "Windows-1252 (Western)", "ISO-8859-1 (Western)"],
    "subtitles/file-name-matching": ["Title with extra characters", "Exact title", "Any file in the folder"],
    "subtitles/font-size": ["Automatic", "Smaller", "Small", "Normal", "Large", "Larger"],
    "subtitles/outline-thickness": ["None", "Thin", "Normal", "Thick"],
    "subtitles/shadow-distance": ["None", "Small", "Medium", "Large"],
    "subtitles/background": ["None", "Box", "Line"],
    "subtitles/vertical-position": ["Bottom", "Middle", "Top"],
    "subtitles/text-direction": ["Automatic", "Left to right", "Right to left"],
    "subtitles/visualization-size": ["Match window", "Small", "Medium", "Large"],
    "library/when-opening-a-folder": ["Include subfolders", "This folder only"],
    "library/fetch-titles-and-artwork": ["From the file only", "From the file and the network", "Never"],
    "network/buffering": ["Low", "Normal", "High"],
    "network/cipher-preference": ["Balanced", "Most secure", "Most compatible"],
    "performance/hardware-accelerated-decoding": ["Automatic", "Direct3D 11", "DXVA 2", "Off"],
    "performance/video-post-processing": ["Off", "Low", "Medium", "High"],
    "performance/skip-the-h-264-loop-filter": ["Never", "Non-reference frames", "Bidirectional frames",
                                                "Non-key frames", "Always"],
    "performance/encoder": ["Automatic"],
    "performance/decoder": ["Automatic"],
    "performance/clock-synchronisation": ["Default", "Off", "On"],
    "recording/cast-quality": ["Automatic", "Low", "Medium", "High"],
    "recording/encoding-preset": ["Ultrafast", "Superfast", "Veryfast", "Faster", "Fast", "Medium",
                                  "Slow", "Slower", "Veryslow"],
    "recording/tuning": ["None", "Film", "Animation", "Grain", "Still image", "Fast decode", "Zero latency"],
}


def visible(n):
    return n.get("visible", True) and n.get("opacity", 1) > 0


def kids(n):
    return [c for c in n.get("children", []) if visible(c)]


def texts(n):
    out = []
    def w(m):
        if m.get("type") == "TEXT" and visible(m):
            out.append(m["characters"].strip())
        for c in kids(m):
            w(c)
    w(n)
    return out


def walk(n):
    yield n
    for c in kids(n):
        yield from walk(c)


def first(n, pred):
    return next((m for m in walk(n) if pred(m)), None)


def hex_of(fill):
    c = fill["color"]
    return "#{:02X}{:02X}{:02X}".format(*(round(c[k] * 255) for k in "rgb"))


def solid(n):
    f = [x for x in n.get("fills", []) if x.get("type") == "SOLID" and x.get("visible", True)]
    return f[0] if f else None


def slug(s):
    return re.sub(r"[^a-z0-9]+", "-", s.lower()).strip("-")


def control(row, label_node):
    """Return the control dict for a row node."""
    toggle = first(row, lambda m: m.get("type") == "INSTANCE" and m.get("name") == "Toggle")
    if toggle:
        return {"type": "toggle", "value": "ON" in texts(toggle)}

    rng = first(row, lambda m: m.get("name") == "range")
    if rng:
        thumb = first(rng, lambda m: m.get("name") == "thumb")
        pos = round(max(0.0, min(1.0, (thumb["x"] + thumb["w"] / 2 - 2) / max(1, rng["w"] - 4))), 3) if thumb else 0.5
        wrapper = first(row, lambda m: m.get("name") == "wrapper")
        ticks = [t for t in texts(wrapper) if t]
        return {"type": "slider", "value": pos, "ticks": ticks}

    values = first(row, lambda m: m.get("name") == "Values")
    if values:
        opts = kids(values)
        labels = [texts(o) for o in opts]
        if all(labels):
            sel = next((i for i, o in enumerate(opts) if solid(o) and solid(o).get("opacity", 1) > 0), 0)
            return {"type": "segmented", "options": [l[0] for l in labels], "value": labels[sel][0]}
        chips = []
        for o in opts:
            r = first(o, lambda m: m.get("type") == "RECTANGLE")
            if r and solid(r):
                chips.append(hex_of(solid(r)))
        return {"type": "swatches", "options": chips, "value": chips[0] if chips else None}

    dropdown = first(row, lambda m: m.get("name") in ("Dropdown", "option") or m.get("name", "").startswith("EQ"))
    right = [m for m in kids(row_body(row)) if m is not label_node and m.get("x", 0) >= 400]
    if dropdown:
        t = [x for x in texts(dropdown) if x]
        return {"type": "dropdown", "value": t[0] if t else ""}

    if right:
        r = right[0]
        t = [x for x in texts(r) if x]
        if "Browse" in t:
            return {"type": "browse", "value": ""}
        caption = first(r, lambda m: m.get("type") == "TEXT")
        if t and (r.get("x", 0) >= 600 or (caption and caption.get("x", 0) >= 20)):
            return {"type": "button", "caption": t[0]}
        chip = first(r, lambda m: m.get("type") == "RECTANGLE" and m.get("w", 0) <= 24)
        if chip and t and t[0].startswith("#"):
            return {"type": "color", "value": t[0]}
        if len(t) > 1 or (t and r.get("w", 0) >= 300 and has_chevron(r)):
            return {"type": "dropdown", "value": t[0]}
        return {"type": "text", "value": t[0] if t else ""}
    return None


def has_chevron(n):
    return any(m.get("type") == "INSTANCE" and m.get("name") == "Icon" for m in walk(n))


def row_body(row):
    """Rows wrap their content in one inner frame ('Frame 69' etc.); unwrap it."""
    k = kids(row)
    while len(k) == 1 and k[0].get("type") in ("FRAME", "INSTANCE") and abs(k[0].get("w", 0) - 784) < 2:
        row = k[0]
        k = kids(row)
    return row


def label_of(row):
    body = row_body(row)
    for c in kids(body):
        if c.get("x", 0) < 400:
            t = texts(c)
            if t:
                info = any(m.get("type") == "INSTANCE" and m.get("name") == "Icon" and m.get("w", 0) <= 20 for m in walk(c))
                return c, t[0], info
    return None, None, False


def content_pane(frame):
    return first(frame, lambda m: abs(m.get("w", 0) - 832) < 2 and m.get("h", 0) > 700)


def title_of(frame):
    bar = first(frame, lambda m: abs(m.get("h", 0) - 50) < 2 and abs(m.get("w", 0) - 1048) < 2)
    t = texts(bar) if bar else []
    return next((x for x in t if x and x != "Search"), "")


def parse(frame):
    pane = content_pane(frame)
    root = kids(pane)[0] if pane else None
    sections, advanced = [], False
    current = None

    def add_section(name):
        nonlocal current
        current = {"title": name, "advanced": advanced, "rows": []}
        sections.append(current)

    def visit(n):
        nonlocal advanced, current
        for c in kids(n):
            t = texts(c)
            h = c.get("h", 0)
            if t == ["Advanced Options"]:
                advanced = True
                current = None
                continue
            if "Remember last volume" in t and h < 120:
                current["rows"].append({"label": t[0], "info": True, "type": "startvolume",
                                        "options": ["Remember last volume", "Always starts at:"],
                                        "value": "Remember last volume", "field": t[-1]})
                continue
            if t and all(re.search(r"Hz|dB|Preamp|Close Equalizer", x) for x in t):
                if not any(r["type"] == "equalizer" for r in current["rows"]):
                    current["rows"].append({"label": "Equalizer bands", "info": False, "type": "equalizer"})
                continue
            if c.get("type") != "TEXT" and h > 70:
                visit(c)  # a section container
                continue
            is_control = first(c, lambda m: m.get("name") in ("Toggle", "Dropdown", "Values", "range")) \
                or first(c, lambda m: m.get("x", 0) >= 400 and m.get("type") in ("FRAME", "INSTANCE") and m.get("w", 0) >= 60)
            if len(t) == 1 and h <= 40 and not is_control:
                add_section(t[0])
                continue
            label_node, label, info = label_of(c)
            if not label:
                continue
            ctl = control(c, label_node)
            if ctl is None:
                continue
            if current is None or (advanced and not current["advanced"]):
                add_section("")
            current["rows"].append({"label": label, "info": info, **ctl})

    if root:
        visit(root)
    return [s for s in sections if s["rows"] or s["title"]]


def main():
    frames = {}
    for path in glob.glob(os.path.join(NODES, "*.json")):
        d = json.load(open(path, encoding="utf-8"))
        name = d.get("name", "")
        if not name.startswith("Settings - "):
            continue
        key = name[len("Settings - "):].strip()
        size = sum(1 for _ in walk(d))
        if key not in frames or size > frames[key][0]:
            frames[key] = (size, d)

    out = {"groups": []}
    for group, keys in GROUPS:
        cats = []
        for key in keys:
            if key not in frames:
                print("missing frame:", key)
                continue
            d = frames[key][1]
            cats.append({
                "id": key,
                "label": LABELS.get(key, key.capitalize()),
                "icon": ICONS[key],
                "title": title_of(d),
                "sections": parse(d),
            })
        out["groups"].append({"title": group, "categories": cats})

    for g in out["groups"]:
        for c in g["categories"]:
            seen = set()
            for sec in c["sections"]:
                sec["rows"] = [r for r in sec["rows"] if not (r["label"] in seen or seen.add(r["label"]))]
            c["sections"] = [sec for sec in c["sections"] if sec["rows"]]

    for g in out["groups"]:
        for c in g["categories"]:
            for sec in c["sections"]:
                extra = EXTRA_ROWS.get((c["id"], sec["title"]))
                if extra:
                    sec["rows"] = [dict(r) for r in extra] + sec["rows"]
                last = EXTRA_ROWS_LAST.get((c["id"], sec["title"]))
                if last:
                    sec["rows"] = sec["rows"] + [dict(r) for r in last]
    missing = (set(EXTRA_ROWS) | set(EXTRA_ROWS_LAST)) - {(c["id"], sec["title"]) for g in out["groups"] for c in g["categories"] for sec in c["sections"]}
    assert not missing, f"no section for extra rows: {missing}"

    # Stable ids for persistence: category/label
    for g in out["groups"]:
        for c in g["categories"]:
            for s in c["sections"]:
                for r in s["rows"]:
                    r["id"] = f"{c['id']}/{slug(r['label'])}"
                    if r["id"] in DEFAULTS:
                        r["value"] = DEFAULTS[r["id"]]
                    if r["type"] == "dropdown":
                        opts = OPTIONS.get(r["id"])
                        if opts is None:
                            print("no options for dropdown:", r["id"])
                            opts = [r["value"]]
                        if r["value"] not in opts:
                            opts = [r["value"]] + opts
                        r["options"] = opts

    # Keep each row's "wired" stamp (the settings screen shades the rows that are not).
    audit_settings.stamp(out)
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with open(OUT, "w", encoding="utf-8") as f:
        json.dump(out, f, ensure_ascii=False, indent=1)
    n = sum(len(s["rows"]) for g in out["groups"] for c in g["categories"] for s in c["sections"])
    print(f"wrote {OUT}: {n} settings")


if __name__ == "__main__":
    main()
