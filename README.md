# おやすみ放送局 / Oyasumi Broadcast

Windows用の全画面時報・利用終了通知アプリ。21時55分に予告し、22時に終了を知らせます。PCやアプリを強制終了する機能はありません。

Windows 10/11 の Windows PowerShell 5.1 を使用します。ZIPを展開し、`Test-2155.cmd` または `Test-2200.cmd` で試写できます。Esc で閉じます。常駐と自動起動の手順は [README.txt](README.txt) を参照してください。

## 開発と検証

- `main` は基準ブランチです。旧名称 2155 の履歴はタグ `v0.1` と `v0.2` から参照できます。
- Windows ではリポジトリ直下で `powershell.exe -NoProfile -File .\scripts\build.ps1` を実行します。起動スクリプトの構文と C# のコンパイルを確認し、bin に起動用 ZIP を生成します。従来どおり起動時にソースをコンパイルします。
- GitHub Actions の Windows build は main と dev/ 以下へのプッシュ、main 宛てのプルリクエスト、手動実行に対応します。成果物の保存期間は14日です。一般公開や自動更新は行いません。
- 配布前に Windows 実機で常駐、試写、Esc、複数画面、スリープ復帰、自動起動の登録と解除を確認してください。
- Linux では Mono（mono-mcs、libmono-system-windows-forms4.0-cil）を用意し、`bash scripts/test.sh` で通知時刻の境界と重複防止を検証できます。Windows build でも同じテストを実行します。
