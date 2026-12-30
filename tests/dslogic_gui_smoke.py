"""Run on Windows or a display-enabled Linux environment."""
import tempfile
from pathlib import Path
import sys
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from dslogic_window import Window
with tempfile.TemporaryDirectory() as temp:
    window = Window(temp)
    window.withdraw()
    window.update()
    assert window.title().startswith('DSLogic U3Pro16')
    assert window.fields['rate'].get() == '10 MHz'
    window.close_window()
print('DSLogic Tk window startup passed')
