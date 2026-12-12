# SPDX-License-Identifier: MIT
"""Generate a small RG03 demo. Synthetic data only; no instrument or network."""
import math
import struct
from pathlib import Path

POINTS = 1024
DT = 1e-6
ORIGIN = -512e-6


def build_demo():
    chunks = []
    for name in ("CH1", "CH2", "CH3", "LA"):
        wh = bytearray(112)
        struct.pack_into("<IIIII", wh, 0, 112, 1, 1, POINTS, 0)
        struct.pack_into("<fdddII", wh, 20, POINTS * DT, 0.0, DT, ORIGIN, 2, 1)
        wh[88:102] = b"SYNTHETIC-DEMO"
        values = []
        for i in range(POINTS):
            fast = int(i % 100 < 50)
            slow = int(i % 200 < 100)
            if name == "LA":
                values.append((fast << 8) | slow)
            elif name == "CH1":
                values.append(3.3 * fast)
            elif name == "CH2":
                values.append(3.3 * slow)
            else:
                values.append(math.sin(2 * math.pi * i / 200))
        payload = struct.pack("<" + str(POINTS) + ("I" if name == "LA" else "f"), *values)
        dh = bytearray(44)
        dh[:len(name)] = name.encode("ascii")
        struct.pack_into("<IIHHII", dh, 24, 1, 44, 5 if name == "LA" else 1, 4, len(payload), 0)
        chunks.extend((wh, dh, payload))
    body = b"".join(chunks)
    return b"RG03" + struct.pack("<III", 16 + len(body), 0, 4) + body


if __name__ == "__main__":
    destination = Path(__file__).with_name("synthetic_demo.bin")
    if destination.exists():
        raise SystemExit("Demo already exists; remove or rename it before regenerating.")
    destination.write_bytes(build_demo())
    print("Created synthetic_demo.bin (SYNTHETIC, not a hardware capture).")
