"""Windows/display-enabled Linux integration tests; each UI owns a process.

Process isolation mirrors production launchers and releases Windows mmap file
handles before the parent removes the temporary dataset.
"""
import subprocess
import sys
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))


def child(mode, dataset):
    if mode == 'window':
        from dslogic_window import Window
        window = Window(str(Path(dataset).parent))
        window.withdraw()
        window.update()
        assert window.title().startswith('DSLogic U3Pro16')
        assert window.fields['rate'].get() == '10 MHz'
        window.close_window()
    elif mode == 'viewer':
        import viewer_mho984_r13_5_timebase_calibrated as viewer
        app = viewer.App()
        app.withdraw()
        app._load_dataset_folder(Path(dataset))
        app.update()
        assert [item[0] for item in app.digital_list] == ['D0', 'D8', 'D15']
        assert not app.analog_list
        app.destroy()
    elif mode == 'protocol':
        from protocol_analyzer import ProtocolAnalyzer
        analyzer = ProtocolAnalyzer(dataset)
        analyzer.withdraw()
        analyzer.update()
        assert analyzer.ds.digital_names == ['D0', 'D8', 'D15']
        analyzer.destroy()


if __name__ == '__main__':
    if len(sys.argv) == 3:
        child(sys.argv[1], sys.argv[2])
    else:
        from dslogic_io import convert
        with tempfile.TemporaryDirectory() as temp:
            source = Path(temp) / 'logic.csv'
            source.write_text('Time(s),0,8,15\n0,0,0,1\n0.000001,1,0,1\n0.000002,0,1,1\n', encoding='utf-8')
            dataset = convert(source, Path(temp) / 'datasets')
            for mode in ('window', 'viewer', 'protocol'):
                subprocess.run([sys.executable, __file__, mode, str(dataset)], check=True, timeout=90)
        print('DSLogic Tk startup, imported waveform Viewer and protocol UI passed')
