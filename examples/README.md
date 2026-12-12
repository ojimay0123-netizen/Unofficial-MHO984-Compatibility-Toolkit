# 実機なしで試す / Try without an oscilloscope

**このデータは合成デモです。実測波形ではありません。** 機器の精度、同期性能、取得性能の評価には使用しないでください。

## 日本語

1. [READMEの配布ZIP](../README.md)を導入して `START_MHO984_Toolkit.bat` を起動します。
2. [synthetic_demo.binをダウンロード](https://github.com/ojimay0123-netizen/Unofficial-MHO984-Compatibility-Toolkit/raw/refs/heads/main/examples/synthetic_demo.bin)してPCへ保存します（17,024 bytes）。
3. メイン画面の「保存済みBINを開く」でこのファイルを選びます。本体への接続やIP設定は不要です。
4. CH1〜CH3とD0〜D15の表示を確認し、ホイールでズーム、右ドラッグでパンします。D0とD8以外のデジタル線はLow固定です。
5. A/Bカーソルを使い、同じ方向の隣接エッジ間を選んで時間差を確認します。CH1/D8は設計値100 µs周期、CH2/D0は200 µs周期です。

操作は[Viewerマウス操作](../docs/VIEWER_MOUSE_CONTROLS.md)も参照してください。表示倍率によって全記録が見えない場合はRキーでリセットし、ホイールで調整します。

### サンプルの内容

| 項目 | 合成データの設計値 |
|---|---|
| 点数 | 各レコード1,024点 |
| サンプル間隔 | 1 µs |
| 時刻範囲 | −512 µs〜+511 µs |
| CH1 / D8 | 10 kHz、Duty 50%の矩形波 |
| CH2 / D0 | 5 kHz、Duty 50%の矩形波 |
| CH3 | 5 kHz、振幅1 Vの正弦波 |
| D1〜D7、D9〜D15 | Low固定 |

CH1/CH2の電圧は0 Vと3.3 V。CH1とD8、CH2とD0は同じ数式から生成しており、実機の時間差・ドリフトを再現していません。Digital時間軸はRawで試してください。既存の参考補正値はこのデモのための値ではありません。

生成コードは [generate_synthetic_demo.py](generate_synthetic_demo.py) です。Python標準ライブラリだけを使い、ネットワーク・機器アクセスは行いません。再生成時は既存のサンプルを退避してから実行してください。生成物とコードは本リポジトリのMITライセンスで提供します。

## English

**SYNTHETIC DEMO — not a hardware capture.** No performance, calibration, or hardware synchronization claims can be drawn from it.

1. Install the [Windows ZIP](../README_EN.md) and start `START_MHO984_Toolkit.bat`.
2. [Download synthetic_demo.bin](https://github.com/ojimay0123-netizen/Unofficial-MHO984-Compatibility-Toolkit/raw/refs/heads/main/examples/synthetic_demo.bin) (17,024 bytes).
3. Select **保存済みBINを開く** (“Open saved BIN”) and choose the file. No instrument, IP address, or LAN connection is required.
4. Inspect CH1–CH3 and D0–D15. Use the wheel to zoom and right-drag to pan. Press R to reset the view if needed.
5. Place A/B cursors on consecutive same-direction edges. CH1/D8 are designed with a 100 µs period; CH2/D0 with a 200 µs period.

Each record contains 1,024 samples at 1 µs intervals, from −512 µs to +511 µs. CH1 is a 10 kHz square wave; CH2 is a 5 kHz square wave (both 0–3.3 V, 50% duty). CH3 is a 5 kHz sine with 1 V amplitude. D8 mirrors CH1, D0 mirrors CH2; all other digital bits remain Low. Select Raw digital timing. Analog/digital alignment is generated mathematically and is not a measurement.

[Generator source](generate_synthetic_demo.py) uses only the Python standard library and never connects to hardware or the network. Code and sample are provided under the repository's MIT license.
