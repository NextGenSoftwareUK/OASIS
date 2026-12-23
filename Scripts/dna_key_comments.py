"""Finds the description of each DNA key in the typed C# DNA classes (the comment directly above its property).

Used by check_dna_key_sync.py to fill the Description column of the generated key index and to count how many keys
are documented. Only comment text is read; no setting values.
"""
import glob, os, re

CLASS_RE = re.compile(r'^\s*(?:public|internal)\s+(?:sealed\s+|static\s+|partial\s+|abstract\s+)*(?:class|record)\s+(\w+)')
PROP_RE = re.compile(r'^\s*public\s+(?:virtual\s+|override\s+|required\s+)?([\w<>\[\],\.\? ]+?)\s+(\w+)\s*\{\s*get;')
SUMMARY_RE = re.compile(r'<summary>(.*?)</summary>', re.S)


def _clean(lines):
    text = ' '.join(l.strip().lstrip('/').strip() for l in lines)
    m = SUMMARY_RE.search(text)
    if m:
        text = m.group(1)
    text = re.sub(r'<[^>]+>', '', text)
    return re.sub(r'\s+', ' ', text).strip()


def parse_classes(dna_dir):
    """{class name: {property name (casefolded): (type, description)}} from every .cs file in dna_dir."""
    classes = {}
    for path in glob.glob(os.path.join(dna_dir, '*.cs')):
        lines = open(path, encoding='utf-8-sig').read().split('\n')
        stack = []  # (class name, brace depth at which its body opens)
        depth = 0
        for i, line in enumerate(lines):
            m = CLASS_RE.match(line)
            if m:
                stack.append([m.group(1), None])
            p = PROP_RE.match(line)
            if p and stack and stack[-1][1] is not None and depth == stack[-1][1]:
                j, above = i - 1, []
                while j >= 0 and lines[j].strip().startswith('['):
                    j -= 1
                while j >= 0 and lines[j].strip().startswith('//'):
                    above.insert(0, lines[j])
                    j -= 1
                classes.setdefault(stack[-1][0], {})[p.group(2).casefold()] = (p.group(1).strip(), _clean(above))
            for ch in line.split('//')[0]:
                if ch == '{':
                    depth += 1
                    if stack and stack[-1][1] is None:
                        stack[-1][1] = depth
                elif ch == '}':
                    if stack and stack[-1][1] == depth:
                        stack.pop()
                    depth -= 1
    return classes


def _next_class(type_name, classes):
    t = re.sub(r'\?$', '', type_name)
    return t if t in classes else None


def descriptions(dna_dir, key_paths, root='OASISDNA'):
    """{dotted key path: description or ''} for every path; '' when the key has no comment or cannot be resolved."""
    classes = parse_classes(dna_dir)
    out = {}
    for path in key_paths:
        cls, desc = root, ''
        for seg in path.split('.'):
            prop = classes.get(cls, {}).get(seg.casefold()) if cls else None
            if not prop:
                desc, cls = '', None
                break
            desc, cls = prop[1], _next_class(prop[0], classes)
        out[path] = desc
    return out
