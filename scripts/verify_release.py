"""Verify ZIP integrity, reproducibility and clean extracted startup."""
import hashlib
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import zipfile

root = Path(__file__).resolve().parents[1]
version = (root / 'VERSION.txt').read_text().strip()
name = f'Unofficial_MHO984_Compatibility_Toolkit_v{version}'
archive = root / 'dist' / (name + '.zip')
subprocess.run([sys.executable, str(root / 'scripts/package_release.py')], check=True)
original = archive.read_bytes()
subprocess.run([sys.executable, str(root / 'scripts/package_release.py')], check=True)
assert original == archive.read_bytes(), 'Non-reproducible archive'
expected = archive.with_suffix('.zip.sha256').read_text().split()[0]
assert hashlib.sha256(original).hexdigest() == expected
with tempfile.TemporaryDirectory() as tmp:
    dest = Path(tmp)
    with zipfile.ZipFile(archive) as z:
        assert z.testzip() is None
        for entry in z.namelist():
            assert not Path(entry).is_absolute() and '..' not in Path(entry).parts
            assert entry.startswith(name + '/')
        z.extractall(dest)
    clean = dest / name
    for required in ['LICENSE', 'README.md', 'README_EN.md', 'docs/INSTALLATION.md',
                     'docs/HARDWARE_VALIDATION.md', 'docs/KNOWN_LIMITATIONS.md',
                     'docs/RELEASE_10_3_VALIDATION.md', 'toolkit_launcher.py',
                     'START_MHO984_Toolkit.bat', 'setup_venv.bat']:
        assert (clean / required).is_file(), required
    assert (clean / 'VERSION.txt').read_text().strip() == version
    assert not (clean / '.venv').exists()
    env = os.environ.copy()
    env.pop('PYTHONPATH', None)
    result = subprocess.run([sys.executable, '-I', str(clean / 'toolkit_launcher.py'), '--check'],
                            cwd=dest, env=env)
    if result.returncode:
        print((clean / 'logs/startup.log').read_text(encoding='utf-8'))
        raise SystemExit(result.returncode)
    assert 'PASS:' in (clean / 'logs/startup.log').read_text(encoding='utf-8')
print('PASS: reproducible ZIP, SHA-256, documents, clean extracted dependencies and Tk startup')
