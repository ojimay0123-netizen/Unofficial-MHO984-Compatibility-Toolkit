"""Generate a SYNTHETIC DSView v3 logic file. Not an instrument capture. MIT."""
from pathlib import Path
import zipfile
import numpy as np


def generate(path):
    n = 1024
    samples = np.arange(n)
    # D0=1 MHz at 10 MHz sampling; D8 delayed by 2 samples; D15 fixed high.
    values = ((samples % 10) < 5).astype(np.uint16)
    values |= ((((samples - 2) % 10) < 5).astype(np.uint16) << 8)
    values |= np.uint16(1 << 15)
    header = ('[version]\nversion = 3\n[header]\ndevice mode = 0\n'
              'samplerate = 10 MHz\ntotal samples = 1024\ntotal probes = 3\n'
              'total blocks = 2\ntrigger pos = 512\n'
              'probe0 = SYNTHETIC_D0\nprobe8 = SYNTHETIC_D8\nprobe15 = SYNTHETIC_D15\n')
    with zipfile.ZipFile(path, 'w', zipfile.ZIP_DEFLATED) as archive:
        archive.writestr('header', header)
        for channel in (0, 8, 15):
            for block, data in enumerate(np.array_split(values, 2)):
                archive.writestr(f'L-{channel}/{block}', np.packbits(((data >> channel) & 1).astype(np.uint8), bitorder='little').tobytes())


if __name__ == '__main__':
    path = Path(__file__).with_name('dslogic_SYNTHETIC_1MHz.dsl')
    generate(path)
    print(f'SYNTHETIC demo generated: {path}')
