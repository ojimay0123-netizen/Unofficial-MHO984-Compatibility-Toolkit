# MHO984 Compatibility Toolkit v0.1.0-beta.10.3

2026-11-30 / 独立・非公式プロジェクト。MHO984 community beta。

- beta.10.2で失敗した配布処理を整備。Windows Python 3.11 / 3.13 / 3.14の回帰試験成功後に版番号と一致する新規タグ、配布ZIP、SHA-256を公開します。
- Windows起動BATの`py -3`対応、起動エラーログ、実際のPython・依存版の記録を追加。
- クリーン展開、Tk起動確認、配布ZIP検証をCIへ追加。
- 末尾不足の条件付きアナログ救出はbeta.10.2の実装を継承。元BINは変更せず、不完全データを明示します。
- 利用者から不具合なしとの報告とリリース依頼を受領。詳細な実機性能測定・全異常系の合格を意味しません。Issue #1–#3の未測定項目は継続管理します。

ZIPと同名の`.zip.sha256`を比較後、新しい書き込み可能なフォルダへ展開し、`setup_venv.bat`、`START_MHO984_Toolkit.bat`の順に実行してください。

詳細: docs/RELEASE_10_3_VALIDATION.md、docs/KNOWN_LIMITATIONS.md。

## Previous releases

# MHO984 Compatibility Toolkit v0.1.0-beta.10.2

## beta.10.2: アナログ末尾不足への対応

- 保存済みBINをメイン画面から開く際、条件を満たす末尾不足を自動救出します。
- アナログfloat32のみ・最終レコードのみ・不足率1%以下・サンプル境界整列・ヘッダー差との整合を確認し、時間軸が一致するCHを共通の有効先頭範囲へ短縮します。
- 補間・ゼロ埋めは行いません。ログ、`INCOMPLETE_ANALOG_WARNING.txt`、JSONに不完全データとして記録します。元BINは変更しません。
- CLIの`--strict-bin`で、宣言サイズと異なる不完全末尾を拒否できます。
- 2026-11-15、利用者から今回の実BINおよびWindows実機でr12.7iの新版動作確認完了が報告されました。取得途中の保存という原因は未確定です。詳細は[実機記録](docs/BETA10_1_VALIDATION.md)を参照してください。

## Previous release: beta.10

# MHO984 Compatibility Toolkit v0.1.0-beta.10

Independent, unofficial project; not affiliated with, endorsed by, or sponsored by RIGOL Technologies.

## Changes from beta.9

- Use mmap for RG03 Memory BIN input to reduce peak memory usage.
- Store online Memory BIN directly in `dataset/memory`, avoiding an extra local deep-memory copy.
- Add RG03 structural preflight with up to three FTP re-check/retrieval attempts when a download is structurally rejected. Record actual transfer retries.
- Exclude `protocol_overlays` from diagnostic ZIPs by default to reduce accidental sharing of decoded payloads.
- Request graceful cancellation with CTRL_BREAK/SIGINT before process termination fallback.
- Fix decoder and Viewer CSV-loader syntax defects present in the previous checked-in sources; keep short-file failures inside RG03 format handling and close mmap after decoding.
- Expand UART parity, CAN extended/RTR/CRC, GPS GGA/checksum/PPS regression tests.
- Add beta.10 P1 selftests and Windows CI for Python 3.11, 3.13 and 3.14.

## Validation

Implementation commit `b65f8282d7dc56aa122866539215762150b06aef` passed all three Windows jobs: compile all Python sources, protocol decoder, overlay, firmware/FTP compatibility and beta.10 P1 selftests.

CI evidence: https://github.com/ojimay0123-netizen/Unofficial-MHO984-Compatibility-Toolkit/actions/runs/38136634888

On 2026-10-18 the maintainer reported beta.10 checking complete and requested publication. Detailed per-test hardware results, firmware and acquisition settings were not supplied with that confirmation.

## Installation

Download the named beta.10 ZIP and matching SHA-256 file. Extract to a fresh writable local folder, run `setup_venv.bat`, then `START_MHO984_Toolkit.bat`. Do not copy an old `.venv` into the new folder.

## Limitations and defaults

MHO984 community-testing beta. Other models remain unvalidated. CAN FD is not implemented. RG03/FTP compatibility is empirical and firmware-dependent. Raw digital timing remains default; Force Trigger and broad LAN discovery are not automatic. Scope-side BIN files are not deleted automatically. Maximum capture size and RAM requirements remain unbounded by published measurements. See `docs/KNOWN_LIMITATIONS.md`.

## Full Changelog

https://github.com/ojimay0123-netizen/Unofficial-MHO984-Compatibility-Toolkit/compare/v0.1.0-beta.9...v0.1.0-beta.10

## Release tag correction

The pre-existing v0.1.0-beta.10.1 tag points to the previous beta.10 commit. v0.1.0-beta.10.2 is the distributable release of the r12.7i fix and supersedes that tag; existing tags are preserved. Windows Python 3.11, 3.13 and 3.14 passed workflow 43719420172.
