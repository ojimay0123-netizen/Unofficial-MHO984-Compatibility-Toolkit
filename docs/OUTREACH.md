# 紹介用の文章と次の改善

## 日本語の紹介文案

### RIGOL MHO984の保存済みBINをWindowsで表示・解析する無料ツール

MHO984のMemory waveform BINをPCで開き、ズーム・パン・カーソル測定ができる、独立・非公式のオープンソースツールを公開しています。

BINに含まれるアナログCH1〜CH4とデジタルD0〜D15を同じ画面に表示でき、LAN経由の取得、UART／I2C／SPIなどの解析にも対応します。実機なしで試せる小さな合成サンプルも用意しました。

Windows向けPythonソース配布で、初回にPythonと依存ライブラリの導入が必要です。MHO984で実機確認していますが、MHO934／MHO954は未検証・オンライン取得対象外です。RIGOL公式製品ではありません。

使ってみた方の動作報告や改善案を歓迎します。

- [機能・画面例・導入手順](../README.md)
- [ダウンロード](https://github.com/ojimay0123-netizen/Unofficial-MHO984-Compatibility-Toolkit/releases)
- [合成デモ](../examples/README.md)
- [報告先](https://github.com/ojimay0123-netizen/Unofficial-MHO984-Compatibility-Toolkit/issues)

## English introduction draft

### Open RIGOL MHO984 Memory BIN waveforms on Windows

I am sharing an independent, unofficial open-source Windows toolkit for the MHO984. It opens saved Memory waveform BIN files for offline viewing, with zoom, pan and measurement cursors. Analog CH1–CH4 and digital D0–D15 can be viewed together when present in the file. LAN acquisition and UART / I2C / SPI decoding are also available.

A small synthetic demo is provided, so you can try viewing without an instrument. This is a Python source distribution and needs Python and dependency setup. Hardware operation has been reported on MHO984 within the documented test scope; MHO934/MHO954 are unverified and rejected by online acquisition. This is not an official RIGOL product.

Feedback and hardware reports are welcome.

- [English guide and screenshot](../README_EN.md)
- [Downloads](https://github.com/ojimay0123-netizen/Unofficial-MHO984-Compatibility-Toolkit/releases)
- [Synthetic demo](../examples/README.md#english)

## 紹介先と運用

電子工作・計測器コミュニティや個人ブログ向けの紹介文案です。外部への投稿はまだ行っていません。各コミュニティの投稿規則を確認し、作者であること、対応機種、導入条件を明記してください。

READMEへ掲載する操作動画は、Windows実環境で30〜60秒の画面録画を準備します。「合成サンプル」と分かるファイル名を見せ、BINを開く、ズーム、A/Bカーソル操作を順に記録します。LAN取得の実機映像と混同しないようにし、個人名・IP・保存先パスを映さない画面で録画します。現在、録画済みの動画はありません。

Python同梱版は今後の配布改善候補です。Tkinter、NumPy、Matplotlibとライセンス表示を含め、Python未導入の別Windows環境で起動・BIN表示・ログ保存を検証してから公開します。現時点でPython同梱版が存在するという意味ではありません。

## 検索用Topics

設定候補：`rigol`、`mho984`、`mho900`、`oscilloscope`、`waveform`、`logic-analyzer`、`scpi`、`python`、`windows`、`data-acquisition`、`protocol-decoder`。

MHO900というTopicsは製品系列の発見を助けるためのもので、系列全機種への対応を表しません。

## 効果の確認

変更日を記録し、GitHubのInsights → Trafficで表示できる閲覧数・ユニーク訪問者・クローン数・参照元と、ReleasesのZIPごとのダウンロード数を定期的に比較します。

訪問が少なければ紹介経路を改善し、訪問されても取得されなければ用途説明・画面例・導入手順を見直します。ZIPダウンロード数は利用人数ではなく、再ダウンロードや作者の確認も含み得ます。Source code ZIP・git cloneによる取得も別に存在します。現時点の数値から因果関係を断定しません。
