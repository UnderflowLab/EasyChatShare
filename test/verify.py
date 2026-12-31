"""python test/verify.py report.pdf [test/cases.md]   (requires pypdf)"""
import argparse, collections, html, re, sys, unicodedata
from pathlib import Path
from urllib.parse import parse_qsl, urlencode, urlsplit
try:
    from pypdf import PdfReader
except ImportError:
    sys.exit("Run with Python + pypdf.")

link = re.compile(r"\[([^\]]+)\]\((https?://[^)]+)\)")
junk = re.compile(r"sandbox:/|:chatgpt-content-reference|utm_source=|\ufffd", re.I)

def url(s):
    u = urlsplit(html.unescape(s))
    query = [(k,v) for k,v in parse_qsl(u.query) if not k.lower().startswith("utm_")]
    return u._replace(netloc=u.netloc.lower(), path=u.path or "/", query=urlencode(query)).geturl()

def norm(s):
    s = "".join(unicodedata.normalize("NFKC", s).casefold().split())
    s = re.sub(r"[−–—]", "-", s)
    return re.sub(r"(?<!\d)[./-]|[./-](?!\d)|[^\w$€%★☆./-]|_", "", s)

def contains(fields, body):
    # Cells may change order in stacked cards, but must stay near the same row.
    anchor = max(fields, key=len)
    radius = sum(map(len, fields)) + 45
    for match in re.finditer(re.escape(anchor), body):
        window = body[max(0, match.start()-radius):match.end()+radius]
        if all(window.count(x) >= n for x,n in collections.Counter(fields).items()):
            return True
    return False

def records(lines):
    math = False
    for n, line in enumerate(lines, 1):
        if line.strip() == "$$":
            math = not math  # KaTeX output needs visual checks.
            continue
        if math or line.startswith("```"):
            continue
        # WebView2 writes KaTeX glyphs in a separate text run at the end of the page.
        inline = r"(?<!\S)\$([^\s$](?:[^$\n]*?[^\s$])?)\$(?=\s|[，。]|$)"
        math_fields = [norm(x) for x in re.findall(inline, line) if norm(x)]
        line = re.sub(inline, "", line)
        s = re.sub(r":chatgpt-content-reference\{[^}]*\}|\[[^\]]*\]\(sandbox:[^)]*\)", "", line.strip())
        if not s or s.startswith("#") or re.fullmatch(r"[| \-:]+", s):
            continue
        if s.startswith("|"):
            if n < len(lines) and re.fullmatch(r"[| \-:]+", lines[n]):
                continue
            kind, cells = "表格行", link.sub(r"\1", s).strip("|").split("|")
        else:
            s, count = re.subn(r"^(?:[-*+]|\d+\.)\s+", "", s)
            if link.fullmatch(s.removeprefix("官网：")):
                continue  # The URI, not the wording of a citation, is required.
            kind, cells = ("清单" if count else "正文"), link.sub("\n", s).splitlines()
        if fields := [norm(cell) for cell in cells if norm(cell)]:
            yield n, kind, fields, math_fields

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("pdf", type=Path)
    parser.add_argument("source", nargs="?", type=Path, default=Path(__file__).with_name("cases.md"))
    args = parser.parse_args()
    source = args.source.read_text("utf-8-sig")
    expected = {url(href) for _,href in link.findall(source)}
    pdf, uris, pages, errors = PdfReader(args.pdf), set(), [], []
    for n, page in enumerate(pdf.pages, 1):
        text = page.extract_text() or ""
        if not norm(re.sub(r"^\s*\d+\s*(?:/\s*\d+)?\s*$", "", text)) or junk.search(text):
            errors.append(f"P{n} 空白、乱码或引用残留")
        pages.append(norm(re.sub(r"(?m)^\s*\d+\s*/\s*" + str(len(pdf.pages)) + r"\s*$", "", text)))
        for ref in page.get("/Annots", []):
            action = ref.get_object().get("/A")
            if action and (uri := action.get_object().get("/URI")):
                if junk.search(uri):
                    errors.append(f"P{n} 无效链接或跟踪参数 {uri}")
                uris.add(url(uri))
    body, counts = "".join(pages), collections.Counter()
    for n, kind, fields, inline in records(source.splitlines()):
        counts[kind] += 1
        if inline:
            ok = any(contains(fields, p) and all(f in p for f in inline) for p in pages)
        else:
            ok = contains(fields, body)
        if not ok:
            errors.append(f"L{n} {kind} {' | '.join(fields)[:110]}")
    errors.extend(f"缺少外链 {x}" for x in sorted(expected - uris))
    errors.extend(f"额外外链 {x}" for x in sorted(uris - expected))
    print(f"{len(pages)} 页，{dict(counts)}，外链 {len(uris & expected)}/{len(expected)}，异常 {len(errors)}")
    for error in errors:
        print(error)
    return int(bool(errors) or not pages)

if __name__ == "__main__":
    sys.exit(main())
