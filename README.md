# おやすみ放送局 / Oyasumi Broadcast

Windows用の全画面時報・利用終了通知アプリ。21時55分に予告し、22時に終了を知らせます。PCやアプリを強制終了する機能はありません。

Windows 10/11 の Windows PowerShell 5.1 を使用します。ZIPを展開し、`Test-2155.cmd` または `Test-2200.cmd` で試写できます。Esc で閉じます。常駐と自動起動の手順は [README.txt](README.txt) を参照してください。

## 更新通知
常駐アプリが起動直後と約30分ごとに公開の GitHub Releases を確認します。新しい版があると Windows の通知領域に知らせます。通知をクリックするか、通知領域のメニューで「更新を確認」を選び、確認画面で「はい」を押すと更新できます。GitHub へのサインインとトークンは不要です。

取得した ZIP のハッシュとバージョンを照合し、以前の版と別の場所に保存します。21:55以降や放送中に取得した更新は次回起動時に反映します。通信できない場合は手元の版で使えます。試写コマンドは展開した版を起動します。安定版へ移行した後は安定版の更新を受け取ります。

## 開発と検証

- `main` は基準ブランチです。旧名称 2155 の履歴はタグ `v0.1` と `v0.2` から参照できます。
- Windows ではリポジトリ直下で `powershell.exe -NoProfile -File .\scripts\build.ps1` を実行します。起動スクリプトの構文と C# のコンパイルを確認し、bin に起動用 ZIP を生成します。従来どおり起動時にソースをコンパイルします。
- GitHub Actions の Windows build は main と dev/ 以下へのプッシュ、main 宛てのプルリクエスト、手動実行に対応します。成果物の保存期間は14日です。
- 更新を配信するときは `VERSION` を上げ、Windows build に合格したコミットに `v<VERSION>` のタグを付けます。対応する GitHub Release にビルドした `Oyasumi-Broadcast-<VERSION>.zip` を添付します。`-preview.N` は GitHub のプレリリースとして登録します。
- 開発ブランチでは、Windows build の手動実行で `publish_preview` を選ぶと、合格したビルドを同じコミットのタグで登録できます。登録後に `verify_public_update` を選ぶと、公開 GitHub Releases からの取得を確認できます。
- 配布前に Windows 実機で常駐、試写、Esc、複数画面、スリープ復帰、自動起動の登録と解除を確認してください。
- Linux では Mono（mono-mcs、libmono-system-windows-forms4.0-cil）を用意し、`bash scripts/test.sh` で通知時刻の境界と重複防止を検証できます。Windows build でも同じテストを実行します。
