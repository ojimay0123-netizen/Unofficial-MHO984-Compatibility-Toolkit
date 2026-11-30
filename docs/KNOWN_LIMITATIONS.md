# 既知の制限 / Known limitations

| 範囲 | 制限 |
|---|---|
| 機種 | MHO984 validated beta。非MHO984のオンライン取得は機種ガードで拒否。他機種互換は未保証 |
| Firmware/形式 | RG03配置、LA lower16、anonymous FTPは観測に基づく互換実装。Firmware更新で変わる可能性。beta.9では遅延公開・成長中BINに対応する動的待機を追加 |
| チャンネル | BINに実際に記録されたCH/LAのみ復元。未記録D0–D15は後から作れない |
| 時間軸 | Rawが既定。参考+2.091228967 ppmは1台由来の相対補正で全個体共通・トレーサブル校正ではない。固定遅延等は残る |
| 取得状態 | SINGLEを実行しSTOPへ移行。取得後本体はSTOPに残る。中止・失敗時は本体状態を確認 |
| 保存 | 本体C:/のBINは自動削除しない。途中PCデータセットが残る場合がある |
| 規模 | 最大BINサイズ、RAM要件、処理時間上限は未評価。動的表示間引きは全処理のメモリ上限を保証しない |
| 依存 | requirements.txtは範囲指定。同じbetaでも導入日で依存版が変わり得る。検証済み組合せの確定一覧は未記載 |
| プロトコル | CAN FD未実装。I2Cの記載範囲は7-bit。RS-485はUARTペイロードとAnalog A-Bによる解析であり通信規格全体の検証ではない |
| 復号精度 | サンプルレート、ノイズ、極性、しきい値、速度設定に依存。OKは規格適合認証ではない |
| オーバーレイ | 高密度時は描画数を制限。保存イベント一覧と画面に表示された件数は異なり得る |
| 公開版識別 | main文書更新は既存タグ・配布ZIPに自動反映されない |

詳細は [CALIBRATION.md](CALIBRATION.md)、[PROTOCOL_DECODING.md](PROTOCOL_DECODING.md)、[HARDWARE_VALIDATION.md](HARDWARE_VALIDATION.md) を参照してください。

## English

Online acquisition is guarded for MHO984. RG03/LA/FTP behavior is empirical and firmware-dependent. Only recorded channels can be recovered. Raw timing is the default; the bundled relative correction is unit-specific and non-traceable. Acquisition leaves the scope stopped; files can accumulate and interrupted datasets can remain. Maximum capture size, RAM requirements and runtime limits are unmeasured. Dependencies are range-based. CAN FD is absent; protocol OK is not certification. Dense overlays limit rendered events, not the stored list. Main updates do not automatically change published assets.


## 大容量Memory BIN

beta.9はFTP SIZEが成長中の間、容量と観測速度に応じて待機を延長しますが、無限待機防止のhard upper boundは600秒です。500 Mpts storage depth option搭載の貸出デモMHO984で成功報告がありますが、全メモリ長・全Firmware・全LAN速度の上限を保証するものではありません。


## beta.10.1 partial analog recovery

- 保存済みBINをメイン画面から開く際、条件を満たす末尾不足を自動救出します。
- アナログfloat32のみ・最終レコードのみ・不足率1%以下・サンプル境界整列・ヘッダー差との整合を確認し、時間軸が一致するCHを共通の有効先頭範囲へ短縮します。
- 補間・ゼロ埋めは行いません。ログ、`INCOMPLETE_ANALOG_WARNING.txt`、JSONに不完全データとして記録します。元BINは変更しません。
- CLIの`--strict-bin`で、宣言サイズと異なる不完全末尾を拒否できます。
- 2026-11-15、利用者から今回の実BINおよびWindows実機でr12.7iの新版動作確認完了が報告されました。取得途中の保存という原因は未確定です。詳細は[実機記録](BETA10_1_VALIDATION.md)を参照してください。

Recovery cannot distinguish acquisition-in-progress saving from transfer/save loss or detect arbitrary missing bytes inside a payload. LA and larger/unaligned tail loss remain rejected. This changes decoding, not scope STOP/save sequencing.

## beta.10.3 検証状況

利用者から2026-11-30に不具合なしとリリース依頼の報告がありました。個別試験の追加測定値は未提供です。自動試験と実機報告を区別した状況は [RELEASE_10_3_VALIDATION.md](RELEASE_10_3_VALIDATION.md) を参照してください。
