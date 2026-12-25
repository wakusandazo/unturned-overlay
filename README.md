# Unturned Overlay

Unturned の画面に、タイマーとマップを重ねて表示する Windows 用ソフトです。

## 使い方
[最新版の UnturnedOverlay.exe](https://github.com/wakusandazo/unturned-overlay/releases/latest) をダウンロードして開きます。
設定とピンは `ドキュメント\UnturnedOverlay` に保存されます。新しい版が出るとソフトが知らせます。

## 仕組み
- `Overlay.cs` … オーバーレイ本体。ゲームのメモリや通信には触れません
- `GameLink.cs` … ゲーム連携モジュール (任意。BattlEye なしのときだけ動作)
- exe は GitHub Actions がこのリポジトリのソースから作り、リリースに SHA-256 と一緒に載せます
