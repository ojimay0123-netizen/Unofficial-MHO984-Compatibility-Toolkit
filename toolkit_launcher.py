"""Start the GUI with persistent startup diagnostics (no network access)."""
import faulthandler
import importlib.metadata
import json
import platform
import runpy
import sys
import traceback
from datetime import datetime
from pathlib import Path


def main():
    root = Path(__file__).resolve().parent
    log_dir = root / "logs"
    log_dir.mkdir(exist_ok=True)
    with (log_dir / "startup.log").open("a", encoding="utf-8", buffering=1) as log:
        sys.stdout = sys.stderr = log
        faulthandler.enable(file=log)
        print("\n===", datetime.now().isoformat(timespec="seconds"), "===")
        try:
            info = {"version": (root / "VERSION.txt").read_text().strip(),
                    "platform": platform.platform(), "python": platform.python_version(),
                    "bits": 64 if sys.maxsize > 2**32 else 32,
                    "packages": {name: importlib.metadata.version(name)
                                 for name in ("numpy", "matplotlib")}}
            (log_dir / "startup_environment.json").write_text(
                json.dumps(info, indent=2, ensure_ascii=False), encoding="utf-8")
            if "--check" in sys.argv[1:]:
                import numpy
                import matplotlib
                import tkinter
                window = tkinter.Tk()
                window.withdraw()
                window.update()
                window.destroy()
                print("PASS: dependencies and Tk window")
            else:
                runpy.run_path(str(root / "mho984_toolkit_main.py"), run_name="__main__")
            return 0
        except Exception:
            traceback.print_exc()
            log.flush()
            if sys.platform == "win32" and "--check" not in sys.argv[1:]:
                import ctypes
                ctypes.windll.user32.MessageBoxW(
                    None, "起動に失敗しました。logs/startup.log を確認してください。", "MHO984 Toolkit", 0x10)
            return 1


if __name__ == "__main__":
    raise SystemExit(main())
