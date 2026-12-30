"""Run on Windows or a display-enabled Linux environment."""
import tempfile
from pathlib import Path
import sys
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from dslogic_window import Window
from dslogic_io import convert
import viewer_mho984_r13_5_timebase_calibrated as viewer
from protocol_analyzer import ProtocolAnalyzer
with tempfile.TemporaryDirectory() as temp:
    window = Window(temp)
    window.withdraw()
    window.update()
    assert window.title().startswith('DSLogic U3Pro16')
    assert window.fields['rate'].get() == '10 MHz'
    window.close_window()
    source = Path(temp) / 'logic.csv'
    source.write_text('Time(s),0,8,15\n0,0,0,1\n0.000001,1,0,1\n0.000002,0,1,1\n', encoding='utf-8')
    dataset = convert(source, Path(temp) / 'datasets')
    app = viewer.App()
    app.withdraw()
    app._load_dataset_folder(dataset)
    app.update()
    assert [item[0] for item in app.digital_list] == ['D0', 'D8', 'D15']
    assert not app.analog_list
    app.destroy()
    analyzer = ProtocolAnalyzer(dataset)
    analyzer.withdraw()
    analyzer.update()
    assert analyzer.ds.digital_names == ['D0', 'D8', 'D15']
    analyzer.destroy()
print('DSLogic Tk startup, imported waveform Viewer and protocol UI passed')
