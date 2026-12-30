#!/usr/bin/env python3
# SPDX-License-Identifier: MIT
"""Japanese DSLogic acquisition/import window, launched by the Toolkit."""
import argparse
import json
from pathlib import Path
import queue
import subprocess
import sys
import threading
import tkinter as tk
from tkinter import ttk, filedialog, messagebox

import dslogic_io as io

ROOT = Path(__file__).resolve().parent
SETTINGS = Path.home() / '.mho984_dslogic_settings.json'


class Window(tk.Tk):
    def __init__(self, base):
        super().__init__()
        self.title('DSLogic U3Pro16 — 取得・DSView読み込み（試験版）')
        self.geometry('860x600')
        self.result_queue = queue.Queue()
        self.cancel = threading.Event()
        self.busy = False
        self.closing = False
        self.dataset = None
        try:
            saved = json.loads(SETTINGS.read_text(encoding='utf-8'))
        except (OSError, ValueError):
            saved = {}
        values = dict(base=base, helper=saved.get('helper', str(ROOT / 'native_dslogic/build/dslogic_capture.exe')),
                      resources=saved.get('resources', ''), rate='10 MHz', samples='1000000',
                      threshold='1.5', timeout='30')
        self.fields = {k: tk.StringVar(value=v) for k, v in values.items()}
        box = ttk.Frame(self, padding=14)
        box.pack(fill='both', expand=True)
        ttk.Label(box, text='DSViewの保存波形を読み込み、ToolkitのViewer・プロトコル解析で表示します。').grid(row=0, column=0, columnspan=3, sticky='w', pady=5)
        helper_ready = Path(self.fields['helper'].get()).is_file()
        notice = 'USBヘルパー同梱版です。U3Pro16本体との取得は実機未検証です。' if helper_ready else 'USB直接取得はビルド済み専用ヘルパーが必要です。U3Pro16本体との取得は実機未検証です。'
        ttk.Label(box, text=notice, foreground='#a05000').grid(row=1, column=0, columnspan=3, sticky='w', pady=5)
        labels = [('base', 'データ保存先'), ('helper', 'USB取得ヘルパー'), ('resources', 'DSViewのresフォルダ'),
                  ('rate', 'サンプルレート'), ('samples', 'サンプル数（64の倍数）'),
                  ('threshold', '入力しきい値 [V]'), ('timeout', '取得タイムアウト [秒]')]
        for row, (key, label) in enumerate(labels, 2):
            ttk.Label(box, text=label).grid(row=row, column=0, sticky='w', pady=4)
            ttk.Entry(box, textvariable=self.fields[key]).grid(row=row, column=1, sticky='ew', padx=8)
            if key in ('base', 'helper', 'resources'):
                ttk.Button(box, text='参照…', command=lambda k=key: self.browse(k)).grid(row=row, column=2)
        ttk.Label(box, text='USB初期対応：全16ch・100 MHz以下・最大16 Mサンプル・即時取得。MHO984との自動同期なし。').grid(row=9, column=0, columnspan=3, sticky='w', pady=10)
        actions = ttk.Frame(box)
        actions.grid(row=10, column=0, columnspan=3, sticky='ew')
        self.import_btn = ttk.Button(actions, text='DSView保存データを開く (.dsl / .csv)', command=self.open_file)
        self.import_btn.pack(side='left', padx=3)
        self.capture_btn = ttk.Button(actions, text='USBから直接取得', command=self.acquire)
        self.capture_btn.pack(side='left', padx=3)
        ttk.Button(actions, text='中止', command=self.cancel.set).pack(side='left', padx=3)
        ttk.Button(actions, text='説明を開く', command=self.help).pack(side='left', padx=3)
        self.status = tk.StringVar(value='ファイル読み込み待機。DSViewの保存はロジック・全範囲を推奨します。')
        ttk.Label(box, textvariable=self.status, wraplength=790).grid(row=11, column=0, columnspan=3, sticky='w', pady=15)
        ttk.Button(box, text='最後のデータをViewerで表示', command=self.view).grid(row=12, column=0, columnspan=2, sticky='w')
        ttk.Button(box, text='最後のデータをプロトコル解析', command=self.open_protocol).grid(row=13, column=0, columnspan=2, sticky='w', pady=8)
        box.columnconfigure(1, weight=1)
        self.protocol('WM_DELETE_WINDOW', self.close_window)
        self.poll_id = self.after(100, self.poll)

    def browse(self, key):
        if self.busy:
            return
        value = filedialog.askopenfilename(parent=self, title='ビルド済みUSB取得ヘルパー') if key == 'helper' else filedialog.askdirectory(parent=self)
        if value:
            self.fields[key].set(value)

    def help(self):
        import webbrowser
        webbrowser.open((ROOT / 'docs/DSLOGIC.md').as_uri())

    def start(self, function):
        if self.busy:
            return
        self.cancel.clear()
        self.busy = True
        self.import_btn.configure(state='disabled')
        self.capture_btn.configure(state='disabled')
        self.status.set('処理中です。大容量データでは変換に時間がかかります。')
        def worker():
            try:
                self.result_queue.put((True, function()))
            except Exception as exc:
                self.result_queue.put((False, str(exc)))
        threading.Thread(target=worker, daemon=True).start()

    def open_file(self):
        if self.busy:
            return
        path = filedialog.askopenfilename(parent=self, title='DSViewロジック保存データ', filetypes=[('DSView', '*.dsl *.csv')])
        if path:
            base = self.fields['base'].get()
            self.start(lambda: io.convert(path, base, cancel=self.cancel))

    def acquire(self):
        if self.busy:
            return
        try:
            values = {k: v.get() for k, v in self.fields.items()}
            rate = io.parse_rate(values['rate'])
            samples = int(values['samples'])
            threshold = float(values['threshold'])
            timeout = int(values['timeout'])
            SETTINGS.write_text(json.dumps({k: values[k] for k in ('helper', 'resources')}, ensure_ascii=False, indent=2), encoding='utf-8')
        except Exception as exc:
            messagebox.showerror('設定エラー', str(exc), parent=self)
            return
        self.start(lambda: io.capture(values['helper'], values['resources'], values['base'], rate=rate,
                                      samples=samples, threshold=threshold, timeout=timeout, cancel=self.cancel))

    def poll(self):
        self.poll_id = None
        try:
            ok, result = self.result_queue.get_nowait()
            self.busy = False
            self.import_btn.configure(state='normal')
            self.capture_btn.configure(state='normal')
            if ok:
                self.dataset = Path(result)
                self.status.set(f'保存完了: {result}')
                if not self.closing:
                    self.view()
            else:
                self.status.set(result)
                if not self.closing:
                    messagebox.showerror('DSLogic処理結果', result, parent=self)
        except queue.Empty:
            pass
        if self.closing and not self.busy:
            self.destroy()
        else:
            self.poll_id = self.after(100, self.poll)

    def view(self):
        if self.dataset:
            subprocess.Popen([sys.executable, str(ROOT / 'viewer_mho984_r13_5_timebase_calibrated.py'), str(self.dataset)], cwd=ROOT)

    def open_protocol(self):
        if self.dataset:
            subprocess.Popen([sys.executable, str(ROOT / 'protocol_analyzer.py'), str(self.dataset)], cwd=ROOT)

    def close_window(self):
        self.closing = True
        self.cancel.set()
        if not self.busy:
            if self.poll_id is not None:
                self.after_cancel(self.poll_id)
                self.poll_id = None
            self.destroy()


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--base-dir', default=str(Path.home() / 'MHO984_datasets'))
    Window(parser.parse_args().base_dir).mainloop()
