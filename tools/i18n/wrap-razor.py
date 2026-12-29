"""One-off helper: wraps plain English text in Razor views with @T("...") (Localization/Texts.cs).

    python tools/i18n/wrap-razor.py View.cshtml [...]

Text between tags becomes @T("Text"); title, placeholder, aria-label and alt attributes become
title="@T("Text")". Text mixed with @expressions is left for hand editing and listed at the end.
"""
import html
import re
import sys

ATTRS = ('title', 'placeholder', 'aria-label', 'alt')
LEFT = []


def cs(s):
    return s.replace('\\', '\\\\').replace('"', '\\"')


def wrap_text(m):
    before, text, after = m.group(1), m.group(2), m.group(3)
    core = text.strip()
    if not core or not re.search(r'[A-Za-z]{2}', core):
        return m.group(0)
    u = html.unescape(core).replace('\xa0', ' ')
    if re.search(r'[@{}"]|=>|==|&&|\|\||;\s*$', u):
        if re.search(r'[A-Za-z]{3} [A-Za-z]{2}', re.sub(r'@\S+', '', core)):
            LEFT.append('  mixed: ' + ' '.join(core.split())[:100])
        return m.group(0)
    lead = text[: len(text) - len(text.lstrip())]
    trail = text[len(text.rstrip()):]
    core = ' '.join(html.unescape(core).split())
    return f'{before}{lead}@T("{cs(core)}"){trail}{after}'


def wrap_attr(m):
    name, val = m.group(1), m.group(2)
    if '@' in val or not re.search(r'[A-Za-z]{2}', val) or val.startswith(('http', '/', '~', '#')):
        return m.group(0)
    if name == 'alt' and val in ('', 'Next IT'):
        return m.group(0)
    return f'{name}="@T("{cs(html.unescape(val))}")"'


def process(path):
    src = open(path, encoding='utf-8').read()
    out = re.sub(r'(?<![\w.-])(' + '|'.join(ATTRS) + r')="([^"]*)"', wrap_attr, src)
    out = re.sub(r'(>)([^<>]+?)(<)', wrap_text, out)
    if out != src:
        open(path, 'w', encoding='utf-8').write(out)


for p in sys.argv[1:]:
    LEFT.append('== ' + p)
    process(p)
print('\n'.join(LEFT))
