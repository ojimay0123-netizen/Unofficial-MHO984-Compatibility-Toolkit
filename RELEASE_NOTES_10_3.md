# MHO984 Compatibility Toolkit v0.1.0-beta.10.3

2026-11-30 / 独立・非公式プロジェクト。MHO984 community beta。

- beta.10.2で失敗した配布処理を整備。Windows Python 3.11 / 3.13 / 3.14の回帰試験成功後に版番号と一致する新規タグ、配布ZIP、SHA-256を公開します。
- Windows起動BATの`py -3`対応、起動エラーログ、実際のPython・依存版の記録を追加。
- クリーン展開、Tk起動確認、配布ZIP検証をCIへ追加。
- 末尾不足の条件付きアナログ救出はbeta.10.2の実装を継承。元BINは変更せず、不完全データを明示します。
- 利用者から不具合なしとの報告とリリース依頼を受領。詳細な実機性能測定・全異常系の合格を意味しません。Issue #1–#3の未測定項目は継続管理します。

ZIPと同名の`.zip.sha256`を比較後、新しい書き込み可能なフォルダへ展開し、`setup_venv.bat`、`START_MHO984_Toolkit.bat`の順に実行してください。

詳細: docs/RELEASE_10_3_VALIDATION.md、docs/KNOWN_LIMITATIONS.md。
