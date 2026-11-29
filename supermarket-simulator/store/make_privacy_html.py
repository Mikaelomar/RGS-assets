#!/usr/bin/env python3
"""Turn privacy-policy.md into a self-contained privacy-policy.html you can host anywhere (GitHub Pages, Google Sites…)."""
import html
import re
from pathlib import Path

here = Path(__file__).parent
md = (here / 'privacy-policy.md').read_text(encoding='utf-8').splitlines()


def inline(s):
    s = html.escape(s, quote=False)
    s = re.sub(r'\*\*(.+?)\*\*', r'<strong>\1</strong>', s)
    s = re.sub(r'(?<![*\w])\*(.+?)\*(?!\w)', r'<em>\1</em>', s)
    s = re.sub(r'&lt;(https?://[^&]+)&gt;', r'<a href="\1">\1</a>', s)
    return s


out, in_list, para = [], False, []


def flush():
    global para
    if para:
        out.append('<p>' + inline(' '.join(para)) + '</p>')
        para = []


for line in md:
    if line.startswith('- '):
        flush()
        if not in_list:
            out.append('<ul>')
            in_list = True
        out.append('<li>' + inline(line[2:]) + '</li>')
        continue
    if in_list and not line.startswith('  '):
        out.append('</ul>')
        in_list = False
    if line.startswith('# '):
        flush(); out.append('<h1>' + inline(line[2:]) + '</h1>')
    elif line.startswith('## '):
        flush(); out.append('<h2>' + inline(line[3:]) + '</h2>')
    elif not line.strip():
        flush()
    else:
        para.append(line.strip())
flush()
if in_list:
    out.append('</ul>')

page = f"""<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>Privacy Policy – Supermarket Life Simulator</title>
<style>
 :root {{ --bg:#f6f7f9; --fg:#1d2430; --muted:#5b6575; --card:#fff; --accent:#d32f2f; }}
 @media (prefers-color-scheme: dark) {{ :root {{ --bg:#11151b; --fg:#e8ecf2; --muted:#a3adbb; --card:#1a2029; --accent:#ff6b5e; }} }}
 body {{ margin:0; background:var(--bg); color:var(--fg); font:16px/1.6 -apple-system, Segoe UI, Roboto, Helvetica, Arial, sans-serif; }}
 main {{ max-width:760px; margin:0 auto; padding:24px 16px 48px; }}
 article {{ background:var(--card); border-radius:14px; padding:20px 22px; box-shadow:0 2px 12px rgba(0,0,0,.06); }}
 h1 {{ font-size:1.6rem; line-height:1.25; margin:.2em 0 .6em; }}
 h2 {{ font-size:1.15rem; margin:1.6em 0 .4em; color:var(--accent); }}
 a {{ color:var(--accent); word-break:break-word; }}
 li {{ margin:.25em 0; }}
</style></head>
<body><main><article>
{chr(10).join(out)}
</article></main></body></html>
"""
(here / 'privacy-policy.html').write_text(page, encoding='utf-8')
print('wrote', here / 'privacy-policy.html')
