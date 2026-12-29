"""One-off helper: wraps user messages in controllers with T(...) (Localization/Texts.cs).

Lines that set TempData["Info"/"Error"], ViewBag.Error or call AddModelError (and the lines that
continue such a statement) get every string with a space wrapped: "Text" -> T("Text") and
$"Saved {n} items" -> T("Saved {0} items", n).
"""
import re
import sys

TRIGGER = re.compile(r'TempData\["(Info|Error)"\]\s*=|ViewBag\.Error\s*=|AddModelError\(')


def find_strings(line):
    """Yields (start, end, is_interpolated, body) for each C# string literal on the line."""
    i = 0
    while i < len(line):
        if line.startswith('//', i):
            return
        interp = line.startswith('$"', i)
        if interp or line[i] == '"':
            start = i
            j = i + (2 if interp else 1)
            depth = 0
            while j < len(line):
                c = line[j]
                if c == '\\':
                    j += 2
                    continue
                if interp and c == '{':
                    if line.startswith('{{', j):
                        j += 2
                        continue
                    depth += 1
                elif interp and c == '}' and depth > 0:
                    depth -= 1
                elif c == '"' and depth == 0:
                    break
                elif c == '"' and depth > 0:
                    # nested string inside a hole: skip it
                    k = j + 1
                    while k < len(line) and line[k] != '"':
                        k += 2 if line[k] == '\\' else 1
                    j = k
                j += 1
            yield start, j + 1, interp, line[start + (2 if interp else 1): j]
            i = j + 1
        else:
            i += 1


def convert(body, interp):
    if not interp:
        return f'T("{body}")'
    args = []
    out = []
    i = 0
    while i < len(body):
        c = body[i]
        if c == '{' and body.startswith('{{', i):
            out.append('{{'); i += 2; continue
        if c == '}' and body.startswith('}}', i):
            out.append('}}'); i += 2; continue
        if c == '{':
            depth = 1
            j = i + 1
            while j < len(body) and depth:
                if body[j] == '{': depth += 1
                elif body[j] == '}': depth -= 1
                elif body[j] == '"':
                    j += 1
                    while body[j] != '"': j += 1
                j += 1
            hole = body[i + 1: j - 1]
            expr, fmt = hole, ''
            m = re.match(r'^(.*?)(:[^:?"()]+)$', hole)
            if m and '?' not in hole:
                expr, fmt = m.group(1), m.group(2)
            out.append('{' + str(len(args)) + fmt + '}')
            args.append(expr.strip())
            i = j
            continue
        out.append(c)
        i += 1
    return 'T("' + ''.join(out) + '", ' + ', '.join(args) + ')'


def process(path):
    lines = open(path, encoding='utf-8').read().split('\n')
    active = False
    for n, line in enumerate(lines):
        if TRIGGER.search(line):
            active = True
        if not active:
            continue
        pieces = []
        last = 0
        for s, e, interp, body in find_strings(line):
            prev = line[max(0, s - 3):s]
            if ' ' not in body or prev.endswith('T(') or 'TempData[' in line[max(0, s - 9):s]:
                continue
            pieces.append(line[last:s])
            pieces.append(convert(body, interp))
            last = e
        if pieces:
            pieces.append(line[last:])
            lines[n] = ''.join(pieces)
        if line.rstrip().endswith(';') or line.rstrip().endswith('}'):
            active = False
    open(path, 'w', encoding='utf-8').write('\n'.join(lines))


for p in sys.argv[1:]:
    process(p)
