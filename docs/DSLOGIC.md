# DSLogic U3Pro16対応・試験版

既存のMHO984 Toolkit beta.10.3へ追加する機能です。MHO984のUSB制御ではありません。

## 起動とDSView保存データの読み込み

1. 通常どおり `START_MHO984_Toolkit.bat` を起動します。
2. **DSLogic U3Pro16：USB取得・DSView保存データ読み込み（試験版）** を押します。
3. **DSView保存データを開く** から `.dsl` または `.csv` を選びます。
4. 保存先に独立した `dslogic_...` データセットを作成し、Viewerを開きます。
5. 同じ画面の **最後のデータをプロトコル解析** で既存の解析機能を利用できます。

実機なしで試す場合は、同梱の `examples/dslogic_SYNTHETIC_1MHz.dsl` を選択できます。
これは10 MHzサンプリング相当の合成波形で、実測値ではありません。
ソースのみの場合は `python examples/generate_dslogic_demo.py` で生成してください。

`.dsl` はDSViewのロジック形式header version 2/3に対応します。通常の全範囲保存を使ってください。
`L-<物理CH番号>/<ブロック番号>` を読み、CH0～CH15をD0～D15へ対応させます。
CH8だけを保存した場合もD8として扱い、D0へ詰め直しません。
アナログ・オシロモード、古いversion 1、未知の形式、破損・欠落・不整合は拒否します。
切り取り保存でヘッダーと保存長が一致しない場合は全範囲保存をやり直してください。
チャンネル名の変更はDSLでは問題ありません。

CSVはDSViewの `Time(s), 0, 1, ...` 形式の0/1列に対応します。
秒単位のTime / Time(s) / Time[s] / time_sを受け付けます。
チャンネル列は0～15 / CH0～CH15 / D0～D15としてください。任意名は解釈しません。
変化点だけのCSVでは取得終了時刻が含まれない場合があります。
CSV表示範囲は実際に記録された先頭行～最終行です。行数からサンプルレート・総サンプル数は推測しません。
トリガ相対時刻を保持するにはDSLを推奨します。

DSLの `trigger pos` がサンプル範囲内の場合はそこを0秒とし、それ以外は取得先頭を0秒とします。
`trigger time` は壁時計の情報であり、サンプル位置と取り違えません。
元ファイルは変更しません。DSL/CSVの原本はご自身で保管してください。
変換は分割処理し、完成前に中止・失敗したデータセットは公開しません。
イベント上限は2,000万件です。大容量・高速信号では取得時間を下げてください。

## USB直接取得

**専用ネイティブヘルパーが必要です。試験用配布ZIPにはWindows x64版を同梱します。標準sigrok-cli対応を前提にしていません。**
メーカーのlibsigrok4DSLを別プロセスへリンクし、Toolkitから起動します。
DSViewの通常配布EXEへ外部APIがあるとは仮定していません。

1. 公式DSViewを導入し、DSView単体でU3Pro16の取得を確認します。
2. DSViewを終了します。同時に同じUSB機器を開くことはできません。
3. 試験用配布ZIPは `native_dslogic/build/dslogic_capture.exe` と依存DLLを同梱しています。ソースだけを取得した場合は以下の手順または検証用CIでビルドしてください。
4. ToolkitのDSLogic画面でヘルパーEXEとDSViewの `res` フォルダを指定します。メーカーの読込処理に合わせ、resは英数字のパス（例 `C:/DSView/res`）に置いてください。
   `DSLogicU3Pro16.bin` があるフォルダです。
   ファームウェアは同梱せず、既存の公式DSView環境のものを使用します。
5. 初回は10 MHz・1,000,000サンプル・適切なしきい値で **USBから直接取得** を押します。

初期実装は全16ch、100 MHz以下、64の倍数、64～16,000,000サンプル、Buffer Mode、即時取得です。
高度なトリガ、外部クロック、RLE、1 GHzモードには未対応です。
指定レート・点数のreadbackと受信サイズを確認し、エラー、切断、オーバーフロー、タイムアウトは失敗として扱います。
生のcross64データも `memory/usb_cross64.bin` に残します。
Windowsでのビルド・USB実機の結果は、後述の検証記録を確認してください。
USBドライバーの自動入れ替えは行いません。

## ヘルパーのビルド

WindowsではMSYS2のUCRT64環境を使います。MSYS2シェルで以下を実行してください。
ToolkitフォルダとDSViewソースフォルダは別にします。

```bash
pacman -S --needed git mingw-w64-ucrt-x86_64-gcc mingw-w64-ucrt-x86_64-cmake mingw-w64-ucrt-x86_64-ninja mingw-w64-ucrt-x86_64-pkgconf mingw-w64-ucrt-x86_64-glib2 mingw-w64-ucrt-x86_64-libusb mingw-w64-ucrt-x86_64-zlib
git clone https://github.com/DreamSourceLab/DSView.git DSView-source
git -C DSView-source checkout 2e9e2c8e726df4ef5687d39b83d4f797cc44b574
cmake -S native_dslogic -B native_dslogic/build -G Ninja -DDSVIEW_SOURCE="$(pwd)/DSView-source" -DCMAKE_BUILD_TYPE=Release
cmake --build native_dslogic/build
```

UCRT64シェル外で実行する場合は、`ldd native_dslogic/build/dslogic_capture.exe` に出る
UCRT64の依存DLLをEXEと同じフォルダに配置します。WindowsシステムDLLはコピー不要です。
Linuxはglib-2.0/libusb-1.0/zlibの開発用パッケージとCMakeを使う同様の構成です。
ヘルパーのCコードとリンク後の実行物はGPL-3.0-or-laterとして扱います。
Python側の独立した読み込み・表示連携はMITです。
ヘルパーを再配布するときは、対応するヘルパー・メーカーライブラリのソースとライセンス、
依存ライブラリの通知・対応ソース提供条件も満たしてください。

## 検証状態

- 合成データによるDSL v2/v3、CH0/8/15の物理位置、LSB順、トリガ時刻、固定値、複数ブロック：自動試験。
- CSV秒単位・列対応、USB cross64変換、既存Viewer・解析への接続：自動試験。
- 破損、時刻逆転、NaN、チャンネル重複、イベント上限、中止後の後片付け：自動試験。
- 偽ヘルパーによるプロセス起動～変換：自動試験。実際のUSB試験ではありません。
- Windows x64ネイティブビルド・依存DLLだけでの起動・Python 3.13でのDSLogic画面起動：CI成功。
  https://github.com/ojimay0123-netizen/Unofficial-MHO984-Compatibility-Toolkit/actions/runs/52779834839
- 既存Windows Python 3.11 / 3.13 / 3.14の回帰試験・クリーン展開起動：CI成功。
  https://github.com/ojimay0123-netizen/Unofficial-MHO984-Compatibility-Toolkit/actions/runs/52779381068
- **U3Pro16実機取得、Windows USBドライバーとの互換性、実際のDSView保存ファイル：未検証。**
- MHO984アナログ波形との自動重ね合わせ・共通トリガ同期：未実装。
- MHO984用の既存ppm補正はDSLogicデータへ適用しません。

実機確認ではまずSDG1062X Plusの1 MHz矩形波をCH0へ入れ、
DSViewとToolkitで別々に取得し、周波数・周期・D0の状態を比較してください。
続いてCH8、CH15でも試し、ビット割り当てを確認します。
取得の中止、USB切断、再取得も記録してください。
結果にはDSView版、Windows版、取得レート、点数、しきい値とログを添えてください。

## 参照したメーカーの実装

- https://github.com/DreamSourceLab/DSView
- `libsigrok4DSL/libsigrok.h` / `lib_main.c`：機器選択と取得API
- `libsigrok4DSL/hardware/DSL/dslogic.c`：取得設定・パケット
- `DSView/pv/storesession.cpp` / `libsigrok4DSL/session_driver.c`：DSLヘッダー・物理CH単位の保存
- `DSView/pv/data/logicsnapshot.cpp`：cross64形式
- `libsigrok4DSL/output/csv.c`：CSV出力

ソース確認基準：2e9e2c8e726df4ef5687d39b83d4f797cc44b574。
