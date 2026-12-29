"""One-off helper: wraps plain English text in Angular templates with the t pipe.

    python tools/i18n/wrap-angular.py file.html [...]

Plain text between tags becomes {{ 'Text' | t }}; title, placeholder, aria-label and cardTitle
attributes become bound ([title]="'Text' | t"). Text that mixes in {{ }} or @if blocks is left
for hand editing and listed at the end.
"""
import re
import sys

ATTRS = ('title', 'placeholder', 'aria-label', 'cardTitle', 'alt')
LEFT = []


def esc(s):
    return s.replace("\\", "\\\\").replace("'", "\\'")


TOKEN = re.compile(r'(\{\{.*?\}\}|@(?:if|for|switch|case|defer|else if)\b[^{]*\{|\}\s*@else(?: if\s*\([^)]*\))?\s*\{|@else\s*\{|@empty\s*\{|@default\s*\{|\}|&nbsp;)', re.S)


def wrap_piece(text, mixed):
    core = text.strip()
    if not core or not re.search(r'[A-Za-z]', core):
        return text
    lead = text[: len(text) - len(text.lstrip())]
    trail = text[len(text.rstrip()):]
    if mixed:
        LEFT.append('  mixed: ' + core[:80])
    core = core.replace('&amp;', '&')
    return f"{lead}{{{{ '{esc(core)}' | t }}}}{trail}"


def wrap_text(m):
    before, text, after = m.group(1), m.group(2), m.group(3)
    parts = TOKEN.split(text)
    has_interp = any(p.startswith('{{') for p in parts)
    out = []
    for i, p in enumerate(parts):
        if i % 2 == 1:
            out.append(p)
        else:
            near = (i > 0 and parts[i - 1].startswith('{{')) or (i + 1 < len(parts) and parts[i + 1].startswith('{{'))
            out.append(wrap_piece(p, has_interp and near))
    return before + ''.join(out) + after


def wrap_attr(m):
    name, val = m.group(1), m.group(2)
    if '{{' in val or not re.search(r'[A-Za-z]', val) or val.startswith(('http', 'assets/', '#')):
        return m.group(0)
    if name == 'alt' and val in ('', 'Next IT'):
        return m.group(0)
    return f'[{name}]="\'{esc(val)}\' | t"'


def process(path):
    src = open(path, encoding='utf-8').read()
    out = re.sub(r'(?<![\[\w.-])(' + '|'.join(ATTRS) + r')="([^"]*)"', wrap_attr, src)
    out = re.sub(r'(>)([^<>]+?)(<)', wrap_text, out)
    if out != src:
        open(path, 'w', encoding='utf-8').write(out)


for p in sys.argv[1:]:
    LEFT.append('== ' + p)
    process(p)
print('\n'.join(LEFT))
