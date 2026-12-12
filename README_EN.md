# MHO984 Toolkit — View and analyze RIGOL MHO984 waveforms on Windows

**Open saved Memory BIN files, acquire over LAN, and inspect analog and digital waveforms together.**

[日本語](README.md) · **[Download Windows ZIP (beta.10.3)](https://github.com/ojimay0123-netizen/Unofficial-MHO984-Compatibility-Toolkit/releases/download/v0.1.0-beta.10.3/Unofficial_MHO984_Compatibility_Toolkit_v0.1.0-beta.10.3.zip)** · [SHA-256](https://github.com/ojimay0123-netizen/Unofficial-MHO984-Compatibility-Toolkit/releases/download/v0.1.0-beta.10.3/Unofficial_MHO984_Compatibility_Toolkit_v0.1.0-beta.10.3.zip.sha256) · [All releases](https://github.com/ojimay0123-netizen/Unofficial-MHO984-Compatibility-Toolkit/releases)

[![MHO984 Toolkit Viewer with analog waveforms, channel controls and measurement cursors](docs/images/viewer-beta7.webp)](docs/images/viewer-beta7.webp)

*Existing Viewer screenshot from beta.7; some controls may differ in the current version.*

## What can I use it for?

- **Open a saved MHO984 Memory waveform BIN on your PC** without connecting to an oscilloscope.
- **Inspect analog CH1–CH4 and digital D0–D15 together**, when those channels are present in the BIN.
- **Acquire over LAN** through one workflow: save on the scope, transfer via FTP, decode, and open Viewer.
- **Analyze captured signals** with zoom, pan, measurement cursors, and UART / I2C / SPI / LIN / Classic CAN decoding.

Free, open-source software under the MIT license. This is a **Windows Python source distribution**; Python is not bundled. The GUI is primarily in Japanese; this guide includes the matching button labels.

> Independent and unofficial; not affiliated with or endorsed by RIGOL. Hardware operation has been reported on MHO984 within the documented test scope. MHO934/MHO954 are unverified and rejected by online acquisition. See [supported models](docs/SUPPORTED_MODELS.md) and [known limitations](docs/KNOWN_LIMITATIONS.md).

## Download and open your first waveform

1. Download the **named Windows ZIP** and checksum above, verify SHA-256, and extract all files. Use the packaged asset rather than GitHub's automatically generated “Source code” archive.
2. Install Python 3 with Tkinter, then run `setup_venv.bat` in the extracted folder. Initial setup needs Internet access to download dependencies.
3. Run `START_MHO984_Toolkit.bat`. Choose **保存済みBINを開く** (“Open saved BIN”) and select your Memory waveform BIN. Offline viewing needs no scope IP or LAN connection.

**No BIN available?** Download the [17 KB synthetic demo and follow the walkthrough](examples/README.md#english). You can try waveform viewing without an instrument. The demo is generated data, not a hardware capture or a performance/accuracy test.

For full setup and LAN acquisition, see [Installation](docs/INSTALLATION.md#english-quick-start). For startup problems, see [Troubleshooting](docs/TROUBLESHOOTING.md).

## Feedback

[Report success, problems, or feature requests in Issues](https://github.com/ojimay0123-netizen/Unofficial-MHO984-Compatibility-Toolkit/issues). Include toolkit version, Windows/Python versions, scope model/Firmware, and steps. Review logs for private information before sharing them.

[Hardware validation](docs/HARDWARE_VALIDATION.md) · [Release validation](docs/RELEASE_10_3_VALIDATION.md) · [Known limitations](docs/KNOWN_LIMITATIONS.md)

---

## Installation and verification

1. Follow [Installation](docs/INSTALLATION.md) (English quick start included): verify the named release ZIP checksum, prepare Python/Tkinter, run setup_venv.bat, then start the toolkit and configure the scope IP.
2. Use [Hardware validation](docs/HARDWARE_VALIDATION.md) for analog, D0–D15, alignment, SINGLE timeout, and beta.9 deep-memory acquisition checks.
3. Consult [Troubleshooting](docs/TROUBLESHOOTING.md) and [Known limitations](docs/KNOWN_LIMITATIONS.md).

SCPI defaults to TCP 5555; FTP control uses TCP 21 plus a data connection. Exact validated Windows/Python/package combinations still need to be recorded. Documentation updates on main do not automatically replace published tags or Release ZIPs.

## Start here

Normal users should launch only **`START_MHO984_Toolkit.bat`**. If NumPy/Matplotlib are unavailable, use `Tools -> Set up Python environment` or run `setup_venv.bat`. Direct component launchers are kept under `advanced_launchers/` for troubleshooting.

## Main window

- **Acquire from oscilloscope**: SINGLE -> STOP -> save Memory BIN to scope C:/ -> anonymous FTP/21 -> decode -> Viewer.
- **Open saved BIN**: select an MHO984 Memory waveform BIN, decode it locally with no scope/LAN access, create an `mho984_offline_*` dataset, then open Viewer.
- **Open existing dataset**: open an already decoded dataset in Viewer.
- **Protocol analysis**: decode UART, RS-232, RS-485, I2C, SPI, LIN, Classic CAN, GPS NMEA/UBX and PPS from captured Analog/Digital signals.
- **Settings -> Connection and storage**: set the MHO984 IPv4 address and PC storage folder.

The offline BIN workflow can only recover channels that were actually present in the saved Memory BIN. If the LA record was not captured, D0-D15 cannot be reconstructed later.

## Supported status

- **MHO984: validated on real hardware**
- MHO934/MHO954: not validated; online acquisition rejects non-MHO984 instruments via `*IDN?`.
- RG03 internals, LA lower16 decoding and anonymous FTP behavior are empirical compatibility implementations, not documented SCPI guarantees.

## Safety / legal

Read `LEGAL_NOTICE.md`, `SECURITY.md`, `PRIVACY.md`, `SOURCE_PROVENANCE.md` and `LICENSE` before redistribution or use. Anonymous FTP is unencrypted and should only be used on an authorized trusted LAN. Offline BIN decoding does not use the network.

The bundled +2.091228967 ppm digital timebase value is an empirical relative-alignment reference from one tested MHO984, not a universal or traceable calibration. Viewer defaults to Raw.

## Release status

The current packaged release is **v0.1.0-beta.10.3**. The following describes the beta.10 hardware-validation scope.

`v0.1.0-beta.10` is an **MHO984 validated / community testing beta**. beta.9 adds firmware-save compatibility and capacity-aware dynamic FTP SIZE waiting for large Memory BIN captures; successful acquisition has been reported on a RIGOL loaner/demo MHO984 with the 500 Mpts storage depth option. Protocol results are convenience analysis only and are not conformance certification. CAN FD is not implemented.


## Update details

### beta.10.3: Packaging and startup diagnostics

- Version-matched release ZIP and SHA-256 are published after Windows CI succeeds.
- Startup exceptions are recorded in `logs/startup.log`; Python and dependency versions are recorded in `logs/startup_environment.json`.
- Launchers support systems where only `py` is available.
- A user reported no problems on 2026-11-30. Individual performance and failure-path tests remain unverified; see [validation](docs/RELEASE_10_3_VALIDATION.md).

### beta.10.2: Incomplete analog-tail handling

- Narrowly validated final-record float32 analog shortfalls of at most 1% can be recovered.
- Channels with matching timebases are shortened to their common valid prefix. No interpolation or zero padding is applied; the source BIN is unchanged.
- Warnings and metadata identify incomplete data. `--strict-bin` rejects a source-length mismatch.
- Windows/real-BIN success with r12.7i was reported on 2026-11-15. The cause of the short tail is unconfirmed; see [hardware notes](docs/BETA10_1_VALIDATION.md).

### beta.10: Acquisition hardening

- Memory-mapped BIN input reduces duplicate whole-file allocations.
- Direct download to `dataset/memory` removes a redundant copy.
- Structural validation and up to three FTP attempts were added.
- Diagnostic ZIPs exclude protocol overlays by default.
- Abort requests graceful shutdown before forced termination.
- Syntax fixes and Windows Python 3.11 / 3.13 / 3.14 CI were added.

Windows CI passed for the tested beta.10 implementation. The maintainer reported beta.10 checking complete on 2026-10-18; detailed hardware conditions were not supplied.

## beta.5: Viewer protocol bands

Decoded protocol events can be overlaid directly on the original Viewer waveforms. Auto-publish after decode is enabled by default. The Viewer's Protocol Band tab controls visibility, opacity, label density, reload and clear. Event classes are color-coded and decode errors are shown in red. Waveform BIN files are never modified by the overlay feature.

## beta.6: Viewer GUI and mouse interaction

- Viewer detail tabs are reordered around the common workflow.
- Hover within about 8 pixels of an A-Z measurement cursor to get a horizontal-resize pointer; left-drag the line to move that cursor directly.
- Right-drag in the waveform area pans the shared time axis and changes the mouse pointer while dragging.
- Existing wheel zoom, Shift+wheel pan, keyboard cursor selection and sample stepping are preserved.


### beta.9: capacity-aware deep-memory FTP wait

- Removes the fixed 60-second stable-SIZE deadline for a file that is still growing.
- Uses RG03 header size only as an observation-budget hint, never as the completion target.
- Tracks observed FTP SIZE growth and extends the soft deadline when needed.
- Keeps a 600-second hard maximum.
- Requires six stable SIZE polls, exact local/remote byte equality, and RG03 decoder validation.
- Hardware acquisition was reported successful on a RIGOL loaner/demo MHO984 with the 500 Mpts storage depth option.

### beta.7: SINGLE timeout handling

When acquisition is started from `START_MHO984_Toolkit.bat`, a SINGLE trigger timeout no longer immediately terminates the run. The local dialog offers one-time Force Trigger, another wait interval, or abort. Headless operation remains fail-safe. The timeout interval is configurable in Settings.

