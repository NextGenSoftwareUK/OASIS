"""Pack a stopped owned JetStream sandbox seed for the shipping runtime."""
import argparse
import base64
import hashlib
import json
from pathlib import Path
import re
from uuid import UUID


NATIVE_FILE = re.compile(r'(?:meta\.inf|meta\.sum|msgs/(?:[1-9][0-9]*\.blk|index\.db))')


def pack(store, descriptor, output):
    document = json.loads(descriptor.read_text(encoding='utf-8'))
    if (set(document) != {'schema', 'endpoint', 'bucket', 'sourceOwner', 'ids'}
            or document['schema'] != 1 or document['endpoint'] != 'tls://127.0.0.1:24222'
            or document['bucket'] != 'cosmic_cql_public'
            or not isinstance(document['ids'], list) or len(document['ids']) != 3):
        raise ValueError('The owned JetStream descriptor has an unexpected schema.')
    ids = [document['sourceOwner'], *document['ids']]
    if len(set(ids)) != 4 or any(str(UUID(value)) != value or not UUID(value).int for value in ids):
        raise ValueError('Expected a distinct owner and three canonical record GUIDs.')

    source = json.dumps(document, separators=(',', ':'), ensure_ascii=True).encode('ascii')
    files = []
    for bucket in ('public', 'foreign'):
        base = Path('jetstream', '$G', 'streams', 'KV_cosmic_cql_' + bucket)
        folder = store / base
        required = {'meta.inf', 'meta.sum', 'msgs/1.blk'}
        seen = set()
        for path in sorted(folder.rglob('*')):
            name = path.relative_to(folder).as_posix()
            if path.is_symlink() or not path.resolve().is_relative_to(store):
                raise ValueError('The owned JetStream seed contains a redirected path.')
            if not path.is_file() or not NATIVE_FILE.fullmatch(name):
                continue
            if path.stat().st_size > 24576:
                raise ValueError('An owned JetStream seed file exceeds the portable bundle bound.')
            body = path.read_bytes()
            seen.add(name)
            files.append({'path': (base / name).as_posix(),
                          'base64': base64.b64encode(body).decode('ascii'),
                          'sha256': hashlib.sha256(body).hexdigest()})
        if not required <= seen:
            raise ValueError('The owned JetStream seed is missing required native store files.')
    bundle = json.dumps({'schema': 1, 'sourceSha256': hashlib.sha256(source).hexdigest(), 'files': files},
                        separators=(',', ':'), ensure_ascii=True).encode('ascii')
    if not 6 <= len(files) <= 32 or len(bundle) > 32768:
        raise ValueError('The owned JetStream bundle exceeds the shipping runtime limits.')

    output.mkdir()
    (output / 'descriptor.json').write_bytes(source)
    (output / 'bootstrap.json').write_bytes(bundle)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('store', type=Path)
    parser.add_argument('descriptor', type=Path)
    parser.add_argument('output', type=Path)
    args = parser.parse_args()
    pack(args.store.resolve(strict=True), args.descriptor, args.output)
