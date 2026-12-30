"""DSView logic import and isolated U3Pro16 capture. SPDX-License-Identifier: MIT."""
from __future__ import annotations

import configparser
import csv
from contextlib import ExitStack
import json
import math
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import threading
import time
import zipfile

import numpy as np

EVENT_DTYPE = np.dtype([('time_s', '<f8'), ('bus_value', '<u2')])
CHUNK = 65536  # samples; memory bounded independently of capture duration
MAX_EVENTS = 20_000_000


class Cancelled(RuntimeError):
    pass


def check_cancel(cancel):
    if cancel is not None and cancel.is_set():
        raise Cancelled('処理を中止しました。完成データセットは作成していません。')


def parse_rate(text):
    m = re.fullmatch(r'\s*(\d+(?:\.\d+)?)\s*([kKmMgG]?)\s*(?:Hz)?\s*', str(text))
    if not m:
        raise ValueError(f'サンプルレートが不正です: {text}')
    value = float(m[1]) * {'': 1, 'k': 1e3, 'm': 1e6, 'g': 1e9}[m[2].lower()]
    if not math.isfinite(value) or value <= 0 or value > 1e9 or not value.is_integer():
        raise ValueError('サンプルレートは1～1,000,000,000 Hzの整数で指定してください。')
    return int(value)


class EventWriter:
    def __init__(self, path, max_events=MAX_EVENTS):
        self.file = Path(path).open('xb')
        self.last_value = None
        self.last_time = None
        self.count = 0
        self.max_events = max_events

    def append(self, times, values):
        times = np.asarray(times, dtype=np.float64)
        values = np.asarray(values, dtype=np.uint16)
        if len(times) != len(values) or not len(times):
            raise ValueError('空または長さが一致しないデータです。')
        if not np.all(np.isfinite(times)) or np.any(np.diff(times) <= 0):
            raise ValueError('時刻は有限値・厳密な昇順である必要があります。')
        if self.last_time is not None and times[0] <= self.last_time:
            raise ValueError('時刻が前のブロックと重複または逆転しています。')
        keep = np.empty(len(values), dtype=bool)
        keep[0] = self.last_value is None or values[0] != self.last_value
        keep[1:] = values[1:] != values[:-1]
        indexes = np.flatnonzero(keep)
        # Retain the final observed point, including captures with constant data.
        if not len(indexes) or indexes[-1] != len(values) - 1:
            indexes = np.append(indexes, len(values) - 1)
        if self.count + len(indexes) > self.max_events:
            raise ValueError('イベント数の上限を超えました。取得時間またはサンプルレートを下げてください。')
        records = np.empty(len(indexes), dtype=EVENT_DTYPE)
        records['time_s'] = times[indexes]
        records['bus_value'] = values[indexes]
        records.tofile(self.file)
        self.count += len(records)
        self.last_time = float(times[-1])
        self.last_value = int(values[-1])

    def close(self):
        self.file.close()


def _read_exact(stream, size):
    parts = []
    remaining = size
    while remaining:
        part = stream.read(remaining)
        if not part:
            raise ValueError('波形データが途中で切れています。')
        parts.append(part)
        remaining -= len(part)
    return b''.join(parts)


def import_dsl(source, writer, cancel=None):
    """DSView header v2/v3: L-<physical channel>/<block>, LSB first."""
    with zipfile.ZipFile(source) as archive:
        names = archive.namelist()
        if len(names) != len(set(names)):
            raise ValueError('ZIP内に同名項目が重複しています。')
        if 'header' not in names or archive.getinfo('header').file_size > 1024 * 1024:
            raise ValueError('DSViewのheaderがありません、または大きすぎます。')
        cfg = configparser.ConfigParser(interpolation=None, strict=True)
        cfg.read_string(archive.read('header').decode('utf-8-sig'))
        version = cfg.getint('version', 'version')
        if version not in (2, 3):
            raise ValueError(f'DSView形式version={version}は未対応です。v2/v3のロジック保存に対応します。')
        h = cfg['header']
        if int(h.get('device mode', '-1')) != 0:
            raise ValueError('ロジックアナライザの保存データだけを読み込めます。')
        rate = parse_rate(h['samplerate'])
        samples = int(h['total samples'])
        blocks = int(h['total blocks'])
        if samples < 1 or samples > 16_000_000_000 or not 1 <= blocks <= 100000:
            raise ValueError('サンプル数またはブロック数が不正です。')
        channels = sorted(int(k[5:]) for k in h if re.fullmatch(r'probe\d+', k))
        if not channels or channels[-1] > 15 or len(channels) != int(h['total probes']):
            raise ValueError('CH0～CH15のロジックデータのみ対応しています。')
        expected = {f'L-{ch}/{b}' for ch in channels for b in range(blocks)}
        actual = {n for n in names if re.fullmatch(r'L-\d+/\d+', n)}
        if expected != actual:
            raise ValueError('チャンネル・ブロック一覧がヘッダーと一致しません。')
        total_bytes = 0
        for b in range(blocks):
            sizes = {archive.getinfo(f'L-{ch}/{b}').file_size for ch in channels}
            if len(sizes) != 1 or next(iter(sizes)) <= 0:
                raise ValueError('チャンネル間のブロック長が一致しません。')
            total_bytes += next(iter(sizes))
        if total_bytes != (samples + 7) // 8:
            raise ValueError('宣言サンプル数とデータ長が一致しません。切り取り保存は全範囲で保存し直してください。')
        # DSView trigger time is wall-clock metadata, not a sample position.
        trigger = int(h.get('trigger pos', '-1'))
        if not 0 <= trigger < samples:
            trigger = None
        offset = 0
        for b in range(blocks):
            with ExitStack() as stack:
                streams = [stack.enter_context(archive.open(f'L-{ch}/{b}')) for ch in channels]
                remaining = archive.getinfo(f'L-{channels[0]}/{b}').file_size
                while remaining:
                    check_cancel(cancel)
                    size = min(CHUNK // 8, remaining)
                    n = min(size * 8, samples - offset)
                    values = np.zeros(n, dtype=np.uint16)
                    for ch, stream in zip(channels, streams):
                        bits = np.unpackbits(np.frombuffer(_read_exact(stream, size), dtype=np.uint8), bitorder='little')[:n]
                        values |= bits.astype(np.uint16) << ch
                    writer.append((np.arange(n, dtype=np.float64) + offset - (trigger or 0)) / rate, values)
                    offset += n
                    remaining -= size
        return dict(source_format=f'DSView_DSL_v{version}', samplerate_hz=rate,
                    sample_count=samples, channels=channels, trigger_sample=trigger,
                    original_header=dict(h), time_origin='trigger' if trigger is not None else 'capture_start')


def import_csv(source, writer, cancel=None):
    """DSView CSV time in seconds; physical numeric/CHn/Dn column names."""
    with Path(source).open(encoding='utf-8-sig', newline='') as file:
        # DSView writes semicolon comment lines before the comma-separated header.
        lines = (line for line in file if line.strip() and not line.lstrip().startswith((';', '#')))
        reader = csv.reader(lines)
        header = next(reader, [])
        if len(header) != len(set(header)):
            raise ValueError('CSV列名が重複しています。')
        if not header or not re.fullmatch(r'(?:time|time\s*\[s\]|time\s*\(s\)|time_s)', header[0].strip(), re.I):
            raise ValueError('CSVの先頭列は秒単位のTime[s] / Time(s) / Time / time_sである必要があります。')
        mapping = {}
        for column, name in enumerate(header[1:], 1):
            m = re.fullmatch(r'(?:CH|D)?\s*(\d+)', name.strip(), re.I)
            if not m or int(m[1]) > 15 or int(m[1]) in mapping:
                raise ValueError('CSVの信号名をCH0～CH15（または0～15 / D0～D15）にしてください。')
            mapping[int(m[1])] = column
        if not mapping:
            raise ValueError('CSVにロジックチャンネルがありません。')
        times, values = [], []
        rows = 0
        start = end = None
        for line, row in enumerate(reader, 2):
            check_cancel(cancel)
            if len(row) != len(header):
                raise ValueError(f'CSV {line}行目の列数が一致しません。')
            t = float(row[0])
            value = 0
            for ch, col in mapping.items():
                bit = row[col].strip()
                if bit not in ('0', '1'):
                    raise ValueError(f'CSV {line}行目: 論理値は0または1が必要です。')
                value |= int(bit) << ch
            if start is None:
                start = t
            end = t
            times.append(t)
            values.append(value)
            rows += 1
            if len(times) >= CHUNK:
                writer.append(times, values)
                times, values = [], []
        if times:
            writer.append(times, values)
        if not rows:
            raise ValueError('CSVにデータがありません。')
        return dict(source_format='DSView_CSV', channels=sorted(mapping), row_count=rows,
                    samplerate_hz=None, sample_count=None, trigger_sample=None,
                    time_origin='CSV_time_as_recorded', valid_time_start_s=start, valid_time_end_s=end,
                    note='CSVは変化点出力の場合があるため、行数からサンプルレートを推測しません。')


def import_cross(source, metadata, writer, cancel=None):
    channels = metadata['channels']
    if channels != sorted(set(channels)) or not channels or min(channels) < 0 or max(channels) > 15:
        raise ValueError('USBデータのチャンネル一覧が不正です。')
    rate = parse_rate(metadata['samplerate_hz'])
    samples = int(metadata['sample_count'])
    group_bytes = len(channels) * 8
    size = Path(source).stat().st_size
    if samples <= 0 or size % group_bytes or size // group_bytes * 64 < samples:
        raise ValueError('USBデータの長さが不正または不足しています。')
    if size // group_bytes * 64 >= samples + 64:
        raise ValueError('USBデータに想定外の余分なサンプルがあります。')
    offset = 0
    with Path(source).open('rb') as stream:
        while offset < samples:
            check_cancel(cancel)
            groups = min(CHUNK // 64, (samples - offset + 63) // 64)
            raw = np.frombuffer(_read_exact(stream, groups * group_bytes), dtype=np.uint8).reshape(groups, len(channels), 8)
            n = min(groups * 64, samples - offset)
            values = np.zeros(n, dtype=np.uint16)
            for index, ch in enumerate(channels):
                bits = np.unpackbits(raw[:, index, :].copy().reshape(-1), bitorder='little')[:n]
                values |= bits.astype(np.uint16) << ch
            writer.append((np.arange(n, dtype=np.float64) + offset) / rate, values)
            offset += n
    return dict(metadata, source_format='U3Pro16_USB_cross64', time_origin='capture_start', trigger_sample=None)


def convert(source, base_dir, *, cancel=None, cross_metadata=None):
    source, base = Path(source), Path(base_dir)
    base.mkdir(parents=True, exist_ok=True)
    stage = Path(tempfile.mkdtemp(prefix='.dslogic_import_', dir=base))
    writer = None
    try:
        (stage / 'digital').mkdir()
        writer = EventWriter(stage / 'digital/digital_events.bin')
        if cross_metadata is not None:
            meta = import_cross(source, cross_metadata, writer, cancel)
        elif source.suffix.lower() == '.dsl':
            meta = import_dsl(source, writer, cancel)
        elif source.suffix.lower() == '.csv':
            meta = import_csv(source, writer, cancel)
        else:
            raise ValueError('DSViewの.dslまたは.csvを選択してください。')
        writer.close()
        check_cancel(cancel)
        start = meta.get('valid_time_start_s')
        end = meta.get('valid_time_end_s')
        if start is None:
            start = -(meta.get('trigger_sample') or 0) / meta['samplerate_hz']
            end = start + (meta['sample_count'] - 1) / meta['samplerate_hz']
        acquisition = dict(schema_version=1, instrument='DSLogic U3Pro16 / DSView import',
                           source_file=source.name, dslogic=meta,
                           synchronization={'status': 'independent', 'note': 'MHO984との自動同期なし'},
                           channels={'analog': {}, 'digital': {'source': meta['source_format'],
                           'data': 'digital/digital_events.bin', 'available_channels': [f'D{c}' for c in meta['channels']]}})
        for filename, obj in {
            'acquisition.json': acquisition,
            'digital_configuration.json': {'digital_channels': {f'D{i}': i in meta['channels'] for i in range(16)}},
            'digital_coverage.json': {'valid_time_start_s': start, 'valid_time_end_s': end,
                                      'valid_duration_s': end - start},
            'digital/digital_parse_report.json': {'source_format': meta['source_format'], 'event_count': writer.count},
        }.items():
            (stage / filename).write_text(json.dumps(obj, ensure_ascii=False, indent=2, allow_nan=False), encoding='utf-8')
        # Retain the raw native capture so future decoders can reprocess it.
        if cross_metadata is not None:
            (stage / 'memory').mkdir()
            shutil.copyfile(source, stage / 'memory/usb_cross64.bin')
        check_cancel(cancel)
        final = base / ('dslogic_' + time.strftime('%Y%m%d_%H%M%S') + '_' + stage.name[-8:])
        stage.rename(final)
        return final
    except BaseException:
        if writer:
            writer.close()
        shutil.rmtree(stage, ignore_errors=True)
        raise


def capture(helper, resource_dir, base_dir, *, rate=10000000, samples=1000000,
            threshold=1.5, timeout=30, cancel=None):
    rate = parse_rate(rate)
    if rate > 100000000 or not 64 <= samples <= 16_000_000 or samples % 64:
        raise ValueError('初期USB対応は100 MHz以下・64の倍数で64～16,000,000サンプルです。')
    if not math.isfinite(threshold) or not 0 <= threshold <= 5 or not 1 <= timeout <= 3600:
        raise ValueError('しきい値は0～5 V、待機時間は1～3600秒です。')
    helper = Path(helper).resolve()
    if not helper.is_file():
        raise ValueError('USB取得ヘルパーがありません。docs/DSLOGIC.mdのビルド手順が必要です。')
    resource_dir = Path(resource_dir).resolve()
    if not str(resource_dir).isascii():
        raise ValueError('メーカー側の読み込み処理に合わせ、DSViewのresは英数字のパスを指定してください（例 C:/DSView/res）。')
    for name in ('DSLogicU3Pro16.bin',):
        if not (resource_dir / name).is_file():
            raise ValueError(f'DSViewのリソースフォルダに{name}がありません。')
    with tempfile.TemporaryDirectory(prefix='dslogic_usb_') as temp:
        temp = Path(temp)
        raw = temp / 'capture.raw'
        stop = temp / 'stop'
        command = [str(helper), str(resource_dir), str(raw), str(rate), str(samples),
                   str(threshold), str(timeout), str(stop)]
        with (temp / 'helper.log').open('wb') as log:
            proc = subprocess.Popen(command, stdout=log, stderr=subprocess.STDOUT)
            deadline = time.monotonic() + timeout + 15
            stopping_at = None
            try:
                while proc.poll() is None:
                    if (cancel is not None and cancel.is_set()) or time.monotonic() > deadline:
                        stop.touch(exist_ok=True)
                        if stopping_at is None:
                            stopping_at = time.monotonic()
                        elif time.monotonic() - stopping_at > 5:
                            proc.kill()
                    time.sleep(.05)
            finally:
                if proc.poll() is None:
                    stop.touch(exist_ok=True)
                    try:
                        proc.wait(timeout=5)
                    except subprocess.TimeoutExpired:
                        proc.kill()
                        proc.wait()
        check_cancel(cancel)
        if proc.returncode != 0 or stopping_at is not None:
            detail = (temp / 'helper.log').read_text(encoding='utf-8', errors='replace')[-4000:]
            logs = Path(base_dir) / 'logs'
            logs.mkdir(parents=True, exist_ok=True)
            with tempfile.NamedTemporaryFile(prefix='dslogic_usb_', suffix='.log', dir=logs, delete=False) as saved:
                saved.write((temp / 'helper.log').read_bytes())
                log_path = saved.name
            raise RuntimeError(f'USB取得に失敗しました (exit={proc.returncode})。\nログ: {log_path}\n{detail}')
        metadata = json.loads(raw.with_suffix('.json').read_text(encoding='utf-8'))
        if metadata.get('complete') is not True or metadata.get('device') != 'DSLogic U3Pro16':
            raise ValueError('USB取得完了または対象機種を確認できません。')
        if metadata.get('sample_count') != samples or metadata.get('samplerate_hz') != rate:
            raise ValueError('取得条件のreadbackが指定値と一致しません。')
        return convert(raw, base_dir, cancel=cancel, cross_metadata=metadata)
