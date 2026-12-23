"""Finds the description of each DNA key in the typed C# DNA classes (the comment directly above its property).

Used by check_dna_key_sync.py to fill the Description column of the generated key index and to count how many keys
are documented. Only comment text is read; no setting values.
"""
import glob, os, re

CLASS_RE = re.compile(r'^\s*(?:public|internal)\s+(?:sealed\s+|static\s+|partial\s+|abstract\s+)*(?:class|record)\s+(\w+)(?:\s*:\s*(\w+))?')
PROP_RE = re.compile(r'^\s*public\s+(?:virtual\s+|override\s+|required\s+)?([\w<>\[\],\.\? ]+?)\s+(\w+)\s*(?:\{\s*(?:get|set)\b|$)')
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
    classes, bases = {}, {}
    for path in glob.glob(os.path.join(dna_dir, '**', '*.cs'), recursive=True):
        lines = open(path, encoding='utf-8-sig').read().split('\n')
        stack = []  # (class name, brace depth at which its body opens)
        depth = 0
        for i, line in enumerate(lines):
            m = CLASS_RE.match(line)
            if m:
                stack.append([m.group(1), None])
                if m.group(2):
                    bases[m.group(1)] = m.group(2)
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
    for name in list(classes) + [c for c in bases if c not in classes]:
        base, seen = bases.get(name), set()
        while base and base not in seen:  # a class's own property wins over the inherited one
            seen.add(base)
            for key, val in classes.get(base, {}).items():
                classes.setdefault(name, {}).setdefault(key, val)
            base = bases.get(base)
    return classes


def _element_type(type_name):
    """(element type, is_dictionary) for X, X?, List<X> and Dictionary<K, X>; the element type is the last generic argument."""
    t = re.sub(r'\?$', '', type_name.strip())
    m = re.match(r'^(?:\w+\.)*(Dictionary|IDictionary|SortedDictionary|List|IList|IEnumerable|ICollection|HashSet)<(.+)>$', t)
    if not m:
        return t, False
    args = [a.strip() for a in re.split(r',(?![^<]*>)', m.group(2))]
    return re.sub(r'\?$', '', args[-1]), 'Dictionary' in m.group(1)


def descriptions(dna_dir, key_paths, root='OASISDNA'):
    """{dotted key path: description or ''} for every path; '' when the key has no comment or cannot be resolved.

    A key under a Dictionary<string, X> property is an entry name chosen by the operator: it takes the dictionary's
    description and the keys below it resolve against X.
    """
    classes = parse_classes(dna_dir)
    out = {}
    for path in key_paths:
        cls, desc, free = root, '', False
        for seg in path.split('.'):
            if free:
                free = False  # an entry name: keeps the dictionary's description and its element class
                continue
            prop = classes.get(cls, {}).get(seg.casefold()) if cls else None
            if not prop:
                desc, cls = '', None
                break
            desc = prop[1]
            elem, is_dict = _element_type(prop[0])
            cls, free = (elem if elem in classes else None), is_dict and elem in classes
        out[path] = desc
    return out
