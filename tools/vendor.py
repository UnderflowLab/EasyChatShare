"""Run with Python 3.10+ to restore pinned web assets and licenses."""
import base64
import hashlib
import io
from pathlib import Path
import re
import tarfile
from urllib.request import Request, urlopen

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / 'app/web/vendor'
CACHE = ROOT / 'work/vendor'


def fetch(name, url, integrity):
    archive = CACHE / name
    if archive.is_file():
        data = archive.read_bytes()
    else:
        with urlopen(Request(url, headers={'User-Agent': 'EasyChatShare-vendor/1.0'}), timeout=45) as response:
            data = response.read()
    if base64.b64encode(hashlib.sha512(data).digest()).decode() != integrity:
        raise ValueError(f'{archive}: SHA-512 mismatch')
    if not archive.exists():
        archive.write_bytes(data)
    return data


def font_license(fonts):
    # The npm package's MIT license covers KaTeX code. The fonts carry OFL notices.
    ofl = fetch('OFL-1.1.txt', 'https://openfontlicense.org/documents/OFL.txt',
                'LQ37uk1qbKnCc3nsG+D8+G+AExXs5ttZkhQPPVJLzsZc2TrNYcvcBk04OqhqmDD75nCcXuAMXzPIyAnguixoKA==')
    names = sorted({Path(font).stem.split('-')[0] for font in fonts})
    credits = ('Copyright (c) 2009-2010, Design Science, Inc. (<www.mathjax.org>)\n'
               'Copyright (c) 2014-2018 Khan Academy (<www.khanacademy.org>),\n'
               'with Reserved Font Name {}.')
    notices = '\n\n'.join(credits.format(name) for name in names)
    body = ofl[ofl.index(b'This Font Software is licensed'):]
    (OUT / 'katex-fonts-LICENSE.txt').write_bytes(notices.encode() + b'\n\n' + body)


def install(package, version, integrity, files):
    name = f'{package.split("/")[-1]}-{version}.tgz'
    data = fetch(name, f'https://registry.npmjs.org/{package}/-/{name}', integrity)
    with tarfile.open(fileobj=io.BytesIO(data), mode='r:gz') as tar:
        if package == '@highlightjs/cdn-assets':
            # Export the ESM core as a browser global, then add just the selected grammars.
            core = tar.extractfile('package/es/core.min.js').read()
            body, count = re.subn(rb'export\{(\w+) as default\};\Z', rb'window.hljs=\1;', core)
            if count != 1:
                raise ValueError('Unexpected highlight.js module')
            chunks = [b"(()=>{'use strict';" + body + b"})();"]
            chunks.extend(tar.extractfile(f'package/languages/{lang}.min.js').read() for lang in files)
            (OUT / 'highlight.min.js').write_bytes(b'\n'.join(chunks))
            package, files = 'highlight', []
        for path in ['LICENSE', *files]:
            blob = tar.extractfile('package/' + path).read()
            dest = f'{package}-{path}.txt' if path.startswith('LICENSE') else Path(path).name
            if path.endswith('.umd.js'):
                dest = 'marked.min.js'
            if path.endswith('.js') and package != 'dompurify':
                blob = re.sub(rb'\n//# sourceMappingURL=[^\n]+\n?$', b'\n', blob)
            if path.endswith('.css'):
                # WebView2 supports WOFF2. Omit the duplicate TTF and WOFF fallbacks.
                blob = re.sub(rb',url\([^)]+\.(?:woff|ttf)\) format\("[^"]+"\)', b'', blob)
                fonts = re.findall(r'url\((fonts/[\w-]+\.woff2)\)', blob.decode())
                font_license(fonts)
                for rel in fonts:
                    (OUT / rel).write_bytes(tar.extractfile('package/dist/' + rel).read())
            (OUT / dest).write_bytes(blob)
    print(name)


if __name__ == '__main__':
    CACHE.mkdir(parents=True, exist_ok=True)
    (OUT / 'fonts').mkdir(parents=True, exist_ok=True)
    install('marked', '18.4.5', 'iabnNqolmUQPpe52I8bWvcPRrqf7Ytl5pxF1Yq3X0A1/+qiCQG0Oj4Pj63WwLuryY0E/Uc6hr852m0VfmKfjlA==',
            ['lib/marked.umd.js'])
    install('dompurify', '3.5.2', 'RvrJuC66vrhoj+qX7KJCM8b4831WYkav0NakRZhnAT283CIBYTfl87wAkqO6r9OPKJDoaNcMexNQRIDW94azOg==',
            ['LICENSE-MPL', 'dist/purify.min.js'])
    install('katex', '0.19.6', 'qGzJuAhb7s45cptNaUWwvDN2gPbsYpCcC5TfJDQGtPPCu4JJAAu15ajiBQUGbSODpgu1ZjDDPJoUEVtAONPdCw==',
            ['dist/katex.min.js', 'dist/katex.min.css'])
    install('@highlightjs/cdn-assets', '11.13.0', 'MLjGCvvXhQmBPuCFA0UWl7FGwL8mAsHASG6XJ2PdEq2ZGy/bVwEZRejnUIWzvfbtxUFR0ULNYU0jaw6pHjYJPg==',
            'python javascript typescript json xml bash c cpp csharp java sql'.split())

