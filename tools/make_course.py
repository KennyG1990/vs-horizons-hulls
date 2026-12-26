"""Turns the course on fluids and flight (course-*.md) into pages of the handbook. The chapters are the only place where the text is edited.
    python tools/make_course.py            writes assets/horizonshulls/config/course.json and lang/course/en.json
    python tools/make_course.py --check    writes nothing, fails when they are not what the chapters say
Fails on a link to nowhere, a tag the handbook does not know, a kind of picture there is no code for, and a word in a picture that has no text.
The chapters are looked for in COURSE_TEXT, then in ../text, then in the docs of Atlas Core beside this repository."""
import json, os, re, sys
from pathlib import Path
REPO = Path(__file__).resolve().parents[1]; MOD = REPO / "HorizonsHulls"; ASSETS = MOD / "assets/horizonshulls"; CODE = MOD / "src/Course"
TEXT = next((p for p in (Path(os.environ.get("COURSE_TEXT", "-")), REPO.parent / "text", REPO.parent / "vs-atlas-core/docs/design/fluids-and-flight", REPO.parent / "vs-atlas-core/run/hull/docs/design/fluids-and-flight") if (p / "README.md").exists()), None)
if TEXT is None: sys.exit("error: no chapters found. Set COURSE_TEXT to their folder.")
wrong = []
CODES = "horizonshulls-course"
code = lambda n: CODES + ("" if n == "0" else "-" + n.replace(".", "-"))
kinds = set(re.findall(r'\["([a-z]+)"\] = ', (CODE / "Picture.cs").read_text("utf-8")))

# ------------------------------------------------------------ the chapters
chapters = []
about = dict(re.findall(r"^\| \[(\d+) [^\]]*\]\([^)]*\) \| \d+ \| (.+?) \|$", (TEXT / "README.md").read_text("utf-8"), re.M))
for f in sorted(TEXT.glob("course-*.md")):
    s = f.read_text("utf-8"); s = re.sub(r"(?m)^\*(Back|Next): .*\*$|^\*\*Pages:\*\* .*$", "", s)
    head, *rest = re.split(r"(?m)^## ", s); n, title = re.match(r"# Chapter (\d+): (.+)", head).groups()
    pages = []
    for p in rest:
        first, body = p.split("\n", 1); num, name = first.split(" ", 1); pages.append((num, name.strip(), body.strip()))
    chapters.append((n, title.strip(), head.split("\n", 1)[1].strip(), pages))
order = ["0"] + [x for n, _, _, ps in chapters for x in [n] + [p[0] for p in ps]]
if len(set(order)) != len(order): wrong.append("two pages have the same number")

# ------------------------------------------------------------ from the chapters to the handbook's own tags
def link(n, words):
    if n not in order: wrong.append(f"link to page {n}, which does not exist"); return words
    return f'<a href="handbook://{code(n)}">{words}</a>'
def line(s, where):
    for t in re.findall(r"</?\s*[A-Za-z][^>\s]*>?", s): wrong.append(f"{where}: {t} is no tag for a chapter, there are only stars and pictures")
    s = s.replace("<", "&lt;").replace(">", "&gt;")
    s = re.sub(r"\*\*(.+?)\*\*", r"<strong>\1</strong>", s); s = re.sub(r"\*(.+?)\*", r"<i>\1</i>", s)
    if "*" in s: wrong.append(f"{where}: a star that is no pair: {s[:80]}")
    if len(s) > 96: s = s.replace("</i> &nbsp; ", "</i><br>")                                        # the same formula in letters, where both do not fit into a line
    if where == "17.3": return re.sub(r"\b(\d+\.\d+)\b", lambda m: link(m[1], m[1]), s)
    s = re.sub(r"\b([Pp]age) (\d+\.\d+)|\b([Cc]hapter) (\d+)", lambda m: link(m[2] or m[4], m[0]), s)
    # The game may break a line between two pieces of text. So a full stop or a bracket goes into the piece it belongs to.
    for _ in range(2): s = re.sub(r"(</(?:a|i|strong)>)([.,;:!?)]+)", r"\2\1", s); s = re.sub(r"\((<(?:a|i|strong)[^>]*>)", r"\1(", s)
    return s
def table(rows, head, where):
    rows = [[c.strip() for c in r] for r in rows]
    # Bold is for a whole cell. Where only a part of it is bold in one row, the column does without.
    some = {i for r in rows for i, c in enumerate(r) if "**" in c and not re.fullmatch(r"\*\*[^*]+\*\*", c)}
    rows = [[("*" if i not in some and re.fullmatch(r"\*\*.+\*\*", c) else "") + c.replace("*", "").replace("&nbsp;", " ") for i, c in enumerate(r)] for r in rows]
    if len({len(r) for r in rows}) != 1: wrong.append(f"{where}: a table with rows of different length")
    return f'<airpicture name="table"{" head=" + chr(34) + "yes" + chr(34) if head else ""}>' + "\n".join("|".join(c.replace("<", "&lt;").replace(">", "&gt;") for c in r) for r in rows) + "</airpicture>"
def tag(t, where):
    set = dict(re.findall(r'([a-z0-9]+)="([^"]*)"', t)); name = set.get("name")
    if name not in kinds: wrong.append(f"{where}: no code for a picture of the kind {name}")
    if name != "table": return t
    comma = lambda c: f"{int(c):,}" if re.fullmatch(r"\d{4,}", c) else c
    cut = "|" if "|" in set["rows"] else ","
    return table([[comma(c) for c in r.split(cut)] for r in ([set["head"]] if "head" in set else []) + set["rows"].split(";")], "head" in set, where)
SMALL = '<font size="14" color="#c9b590"><i>', '</i></font>'
def block(b, where):
    lines = b.split("\n")
    if b.startswith(">"):
        out = ""
        for l in lines:
            l = l.lstrip("> ").strip(); m = re.search(r"`(<airpicture .*></airpicture>)`", l)
            out += tag(m[1], where) + "<br>" if m else SMALL[0] + line(l.strip("*"), where) + SMALL[1] + "<br>"
        return out + "<br>"
    if b.startswith("|"):
        cells = [l.strip().strip("|").split("|") if not l.startswith("| |") else ["", *l.strip().strip("|").split("|")[1:]] for l in lines]
        head = any(c.strip() for c in cells[0]); return table(([cells[0]] if head else []) + cells[2:], head, where) + "<br><br>"
    m = re.match(r"(\*(?!\*)(?!Example)[^*]* = [^*]*\*(?: &nbsp; [^*]*)?)(.*)", b)
    if m and len(lines) == 1: return f'<font size="18" color="#f2dfb5">{line(m[1], where)}</font>{line(m[2], where)}<br><br>'         # a formula of its own
    return "<br>".join("• " + line(l[2:], where) if l.startswith("- ") else line(l.strip(), where) for l in lines) + "<br><br>"
def body(s, where): return "".join(block(b.strip("\n"), where) for b in re.split(r"\n\s*\n", s) if b.strip())
HEAD = '<font size="24"><strong>', "</strong></font><br><br>"
words = json.loads((REPO / "tools/course_words.json").read_text("utf-8")); names = {"0": words["pages"]["title"]}
for n, t, _, ps in chapters: names[n] = f"Chapter {n}: {t}"; names.update({num: f"{num} {name}" for num, name, _ in ps})
def foot(n):
    i = order.index(n); w = words["pages"]; out = []
    if i > 0: out.append(link(order[i - 1], w["back"]))
    if n != "0": out.append(link("0", w["contents"]))
    if i + 1 < len(order): out.append(link(order[i + 1], w["next"] + " " + names[order[i + 1]]))
    return " · ".join(out)
text = {"0": HEAD[0] + names["0"] + HEAD[1] + words["pages"]["intro"] + "<br><br>" + "".join(f"{link(n, names[n])}<br>{SMALL[0]}{about.get(n) or wrong.append(f'chapter {n} is missing in README.md')}{SMALL[1]}<br>" for n, *_ in chapters)}
for n, t, intro, ps in chapters:
    text[n] = HEAD[0] + names[n] + HEAD[1] + body(intro, n) + "".join(link(num, names[num]) + "<br>" for num, *_ in ps) if ps else ""
    for num, _, s in ps: text[num] = HEAD[0] + names[num] + HEAD[1] + body(s, num)
for n in order: text[n] = re.sub(r"(<br>)+$", "", text[n]) + "<br><br>" + foot(n)

# ------------------------------------------------------------ is all of it something the handbook understands
KNOWN = {"a", "strong", "i", "font", "airpicture"}
for n, s in text.items():
    if "{" in s or "}" in s: wrong.append(f"{n}: a curly bracket, which the game takes for a number to fill in")
    if "`" in s: wrong.append(f"{n}: a backtick")
    stack = []
    for t in re.findall(r"<([^>]*)>", s):
        if t == "br": continue
        if t.startswith("/"):
            if not stack or stack.pop() != t[1:]: wrong.append(f"{n}: </{t[1:]}> closes something else")
        else:
            stack.append(t.split()[0])
            if stack[-1] not in KNOWN: wrong.append(f"{n}: the handbook does not know <{stack[-1]}>")
    if stack: wrong.append(f"{n}: <{stack[-1]}> is never closed")
def words_in(code):
    # Every word that L(...) may be asked for: all strings in its first argument, so that a choice between two counts for both.
    for m in re.finditer(r"\bL\(", code):
        depth, i = 1, m.end()
        while i < len(code) and depth and not (depth == 1 and code[i] == ","): depth += {"(": 1, ")": -1}.get(code[i], 0); i += 1
        yield from re.findall(r'"([a-z0-9-]+)"', code[m.end():i])
source = "".join(f.read_text("utf-8") for f in CODE.glob("*.cs")); used = set(words_in(source)); named = used | set(re.findall(r'"([a-z0-9-]+)"', source))
for k in sorted(used - set(words["pictures"])): wrong.append(f"a picture says {k}, which has no text in tools/course_words.json")
for k in sorted(set(words["pictures"]) - named): print(f"note: no picture says {k} any more")
if wrong: sys.exit("\n".join("error: " + w for w in dict.fromkeys(wrong)))

# ------------------------------------------------------------ write
lang = {"game:handbook-category-" + CODES: words["pages"]["tab"]}
for n in order: k = "course" + code(n)[len(CODES):]; lang[k + "-title"] = names[n]; lang[k + "-text"] = text[n]
lang.update({"coursepic-" + k: v for k, v in words["pictures"].items()})
files = {ASSETS / "config/course.json": json.dumps({"pages": order}, separators=(",", ": ")) + "\n", ASSETS / "lang/course/en.json": json.dumps(lang, ensure_ascii=False, indent=1) + "\n"}
old = [str(p.relative_to(REPO)) for p, s in files.items() if not p.exists() or p.read_text("utf-8") != s]
if "--check" in sys.argv:
    if old: sys.exit("error: not what the chapters say, run tools/make_course.py: " + ", ".join(old))
else:
    for p, s in files.items(): p.parent.mkdir(parents=True, exist_ok=True); p.write_text(s, "utf-8", newline="\n")
pics = [t for s in text.values() for t in re.findall(r'<airpicture name="([a-z]+)"', s)]
print(f"{len(order)} pages, {sum(len(re.sub('<[^>]*>', ' ', s).split()) for s in text.values())} words, {sum(len(p.encode()) for p in files.values()) // 1024} KB, " + ", ".join(f"{pics.count(k)} {k}" for k in sorted(set(pics))) + (", in step" if "--check" in sys.argv else ""))
