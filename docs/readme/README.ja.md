<h1 align="center">Pi Sense</h1>

<p align="center">
  <a href="https://github.com/kaito-kw-lee/pi_sense/releases/latest"><img src="https://img.shields.io/badge/release-v0.1.0-blue" alt="Release v0.1.0"></a>
  <img src="https://img.shields.io/badge/platform-Windows%20x64-0078D6" alt="Windows x64">
  <a href="../../LICENSE"><img src="https://img.shields.io/badge/license-MIT-green" alt="MIT License"></a>
</p>

<p align="center"><a href="../../README.md">English</a> · <a href="README.ko.md">한국어</a> · <a href="README.zh-CN.md">简体中文</a> · <strong>日本語</strong></p>

<p align="center">
  <strong>USB キーボードとマウスで Android ゲームをプレイ。</strong><br>
  Raspberry Pi がキー入力とマウスの動きを Bluetooth ゲームパッドの入力に変換します。
</p>

<p align="center">
  <kbd>Raspberry Pi 4B</kbd>  <kbd>Bluetooth Classic HID</kbd>  <kbd>Android</kbd>  <kbd>Windows · .NET 8</kbd>
</p>

<p align="center">
  <a href="#クイックスタート">クイックスタート</a> ·
  <a href="#初期キー配置">初期キー配置</a> ·
  <a href="#コマンド一覧">コマンド一覧</a> ·
  <a href="#トラブルシューティング">トラブルシューティング</a>
</p>

![キーボードとマウスの入力を Raspberry Pi がゲームパッド信号として Android に送信](../images/hero.png)

**WASD で移動し、マウスで視点を動かします。** ゲームパッド対応の Android ゲームやテストアプリを使ってください。まずは [Pi に Pi Sense をインストール](#クイックスタート)してください。

- **[ボタン割り当て](#6-ボタン割り当ての変更)** で同じ操作にキーを追加したり、マウスのサイドボタンを使ったりできます。
- **[視点操作](#7-スティックと感度の調整)** で縦横の感度とスティックが中央に戻るまでの時間を調整します。
- **[ゲームプリセット](#5-ゲームプリセット)** で割り当てと感度を PC に保存します。ゲームを変えるときはプリセットを選び、**Pi に書き込む** を押します。

## 動作の仕組み

**点線**は設定の書き込み経路、**実線**はプレイ中の入力経路です。

![Windows から Pi に設定を保存し、USB 入力を Bluetooth ゲームパッド信号に変換して Android に送信](../images/en/architecture.svg)

| 手順 | 操作 | 処理 |
| --- | --- | --- |
| 1 | 編集 | Windows アプリでキー配置と感度を設定します。 |
| 2 | 送信 | **Pi に書き込む** で同じ LAN 内の Pi に HTTPS で送信します。 |
| 3 | 適用 | Pi Sense サービスが設定を保存して適用します。 |
| 4 | 変換 | 初期設定では Pi のキーボードで **Space** を押すと **A** 信号になります。 |
| 5 | 転送 | Pi が Bluetooth Classic HID で登録済みのスマートフォンに信号を送ります。 |
| 6 | プレイ | 対応する Android ゲームが **A** 入力を受け取ります。 |

> [!TIP]
> **初期設定で使う場合は手順 1～3 を省略できます。** 書き込み後は PC の電源を切っても、Pi が起動時に設定を読み込みます。

## 必要な機器と接続

![Pi 4B の USB 端子、電源、スマートフォンと設定用 PC の接続](../images/en/hardware-setup.svg)

| 機器 | 準備 |
| --- | --- |
| [Raspberry Pi 4 Model B](https://www.raspberrypi.com/products/raspberry-pi-4-model-b/) | 64 ビット版 Raspberry Pi OS Lite で SSH とインターネット接続を準備します。 |
| キーボードとマウス | 黒い USB 2.0 端子に有線機器か 2.4 GHz レシーバーを接続します。Bluetooth 専用機器は非対応です。 |
| 電源 | USB-C 電源を接続し、起動を待ちます。 |
| Android スマートフォン | Bluetooth を有効にし、ゲームパッドテスターを開きます。 |
| Windows PC（任意） | 設定時のみ Pi と同じ信頼できるネットワークに接続します。 |

> [!WARNING]
> **先に SSH 接続を確認してください。** インストール時に Bluetooth が再起動し、接続が切れる場合があります。実行中は Pi Sense が選択したキーボードとマウスを占有します。

## クイックスタート

### 1. Pi にインストール

PC の端末で `user` と `raspberrypi.local` をユーザー名と Pi のホスト名または IP アドレスに置き換えます。

```sh
ssh user@raspberrypi.local
```

**Pi の SSH 端末**で次を実行します。Git があれば最初の 2 行は不要です。

```sh
sudo apt update
sudo apt install -y git
git clone https://github.com/kaito-kw-lee/pi_sense.git
cd pi_sense
bash scripts/check.sh
sudo bash scripts/install.sh
sudo pi-sense status
```

状態が `active (running)` でログに `SDP registered` があれば準備完了です。登録前は `bonded=False` で正常です。

### 2. 入力を確認

```sh
sudo pi-sense status
```

`connected` が `true` で `channels` が 2 件あることを確認します。

### 3. Windows アプリの接続

初期言語は英語です。最初の画面 **Connection & Status** 上部の **Language** で **日本語** を選ぶと、Pi に接続する前でもすぐに切り替わります。選択は PC に保存されます。画面例は英語版です。

1. [最新リリース](https://github.com/kaito-kw-lee/pi_sense/releases/latest)の **Assets** から末尾が `win-x64.zip` のファイルをダウンロードします。すべて展開して `PiSense` フォルダーの `PiSense.exe` を実行します。.NET は同梱されています。

2. インストール完了時の **PC 登録コード** と証明書のフィンガープリントを確認します。コードは 5 分間、1 回限り有効です。再発行するには **Pi** で次を実行します。

   ```sh
   sudo pi-sense enroll
   ```

3. **接続と状態** に Pi のホスト名または IPv4 と登録コードを入力し、**接続** を押します。端末とフィンガープリントが完全に一致する場合だけ承認してください。

![言語、ホスト名、ワンタイム登録コード](../images/en/connection.png)

次回は同じホスト名を使い、コード欄は空にします。別の PC を登録すると以前の認証は解除されます。スマートフォンの確認番号とは別です。

### 4. 入力デバイスの選択

各 1 台なら **自動選択** のままにします。複数ある場合は **入力デバイス** で指定します。同じ型番の機器は元の USB 端子に挿し直してください。

<details>
<summary>デバイス選択画面を表示</summary>

![キーボードとマウスの選択、USB デバイス一覧](../images/en/devices.png)

</details>

### 5. ゲームプリセット

**ボタン割り当て → ゲームプリセット** で **ゼンレスゾーンゼロ** を選ぶと、割り当て、感度、スティック、トリガー、レポート間隔、復帰時間が変わります。機器の選択は保持されます。

![ゼンレスゾーンゼロを選択した画面](../images/en/mapping.png)

| ゼンレスゾーンゼロの操作 | キーボードとマウス | 出力 |
|---|---|---|
| 移動 / 視点 | WASD / マウス移動 | 左 / 右スティック |
| 通常攻撃 / 回避 | 左クリック / 右クリックまたは左 Shift | X / A |
| 特殊スキル / 終結スキル / 固有能力 | E / Q / R | Y / RT / B |
| 次 / 前のキャラクター | Space / C またはサイドボタン 2 個 | RB / LB |
| ロックオン / インタラクト | ホイールクリック / F | RS / A |

ゲーム内設定で動作が変わります。F と回避はどちらも A を送り、ゲームが状況に応じて処理します。

- **保存** は標準を含む選択中のプリセットを上書きします。**変更を取り消す** で最後の保存内容に戻ります。
- 標準を上書きすると **変更済み** と表示されます。**管理 → 初期設定に戻す** を確定すると保存した変更と編集中の内容が削除されます。
- **新規保存** で編集中の設定を別名で保存します。**管理** で保存済みの複製や自作プリセットの名前変更・削除ができます。
- 保存先は `%LOCALAPPDATA%\PiSense\Presets` です。**Pi に書き込む** で現在の設定だけを適用します。PC に残す場合は別途保存してください。
- **プロファイル → 初期設定を読み込む** で FPS 設定に戻ります。[プロファイルファイル](#8-プロファイルの保存と適用)には機器の選択も含まれます。

### 6. ボタン割り当ての変更

FPS 設定で Space 以外のキーにも A を割り当てる例です。

1. 図の **A** を押すか出力一覧で **A** を選びます。
2. **入力レイアウト** で灰色のキーを選ぶか、**検出** を押して **Pi のキーボード** でキーを押します。
3. **割り当て** を押すと緑に変わります。カーソルを合わせると動作が表示されます。
4. 緑の **Space** を押し、**削除** で解除します。別の動作には **変更** を使います。
5. **Pi に書き込む** を押します。

再割り当てで元の動作が置き換わります。複数のキーに同じボタンを指定できます。

### 7. スティックと感度の調整

![右スティック、円形スキップ、軸感度と時間設定](../images/en/sensitivity.png)

| 設定 | 初期値 | 調整方法 |
| --- | --- | --- |
| マウス移動 | 右スティック | 視点を操作するスティックを選びます。 |
| X / Y 軸感度 | 3.00 / 3.00 | 速すぎる軸の値を下げます。 |
| デッドゾーン | 円形スキップ、20 | 細かい動きが反映されない場合は少しずつ調整します。 |
| 最初の移動から感度を適用 | オン | 補正時に各レポートの最初の 1 カウントにも感度を適用します。 |
| レポート間隔 | 4 ms | 2 ms では送信漏れや動きの途切れを確認します。 |
| 復帰方法 | 即時復帰 | 無入力の最初の周期で出力を消し、最大傾斜を超える移動量は繰り越しません。 |
| 復帰時間 | 時間指定時 8 ms | レポート間隔より長くします。125 Hz で途切れる場合は **時間指定** の 10 ms を試します。 |

**更新時**は Pi サービスとアプリを両方更新します。旧設定の動作は維持されます。**最初の移動から感度を適用** をオンにし、**即時復帰** を選び **Pi に書き込む** を押します。PC のプリセットも別途保存します。

**視点が遅い場合**はキーに `RS_RIGHT` を割り当て、傾きを 128 にします。押し続けた場合とマウスを素早く右に動かした場合を比べ、両方遅ければゲーム内感度を上げます。最大傾斜では Pi の感度を上げても速くなりません。

### 8. プロファイルの保存と適用

![ファイル保存、復元、Pi への書き込み](../images/en/profile.png)

- **名前を付けて保存** で PC に保存し、**ファイルを開く** で別のゲームの設定を読み込みます。
- **Pi に書き込む** で適用します。保存完了とバージョン増加を確認後、PC を切れます。割り当てや感度の変更に再登録は不要です。
- 書き込み中に切断されたら再接続し **Pi から読み込む** で確認します。戻す場合は **前のバージョンを復元** を押します。

## 初期キー配置

![スティック、フェイスボタン、マウスの初期割り当て](../images/en/key-mapping.svg)

| キーボードとマウス | ゲームパッド |
| --- | --- |
| W / A / S / D | 左スティック 上 / 左 / 下 / 右 |
| マウス移動または I / J / K / L | 右スティック |
| 矢印キー | 方向パッド |
| Space / C / R / E | A / B / X / Y |
| 左 / 右クリック | RT / LT |
| サイドボタン `BTN_SIDE` / `BTN_EXTRA` | RB / LB |
| 左 Shift / ホイールクリック | LS / RS |
| Esc / F2 | Start / Select |
| Tab / F1 / M | Extra 1 / Home / Extra 2 |

[初期 FPS プロファイル](../../pi/default.json)の設定です。特殊ボタンの対応状況は機器やゲームによって異なります。

## 既存環境の更新

Windows アプリを更新し、Pi の最新ソースで `sudo bash scripts/install.sh --update` を実行します。Bluetooth が再起動します。Pi Sense は Generic HID のみを使用し、プロファイル、プリセット、PC の認証情報とスマートフォンの登録を保持します。特定のコントローラーが必要なゲームでは動作しない場合があります。

古いデバイス名が残る場合や入力が正しくない場合は、Android で以前の登録を削除します。Pi で `sudo pi-sense forget` を実行し、アドレスを確認して削除を承認します。`sudo pi-sense pair` を実行して **Pi Sense** を選び、HID チャンネル 2/2 と A/B/X/Y を確認します。Extra 1 と Extra 2 の対応は端末やゲームによって異なります。

## コマンド一覧

SSH で Pi に接続して実行します。

| 操作 | コマンド |
| --- | --- |
| 状態と直近のログを確認 | `sudo pi-sense status` |
| PC 登録コード発行 | `sudo pi-sense enroll` |
| スマートフォンの登録・変更 | `sudo pi-sense pair` |
| 60 秒間再接続 | `sudo pi-sense connect` |
| 切断して再試行を停止 | `sudo pi-sense disconnect` |
| 確認して登録解除 | `sudo pi-sense forget` |
| テスト入力を送信、Enter で終了 | `sudo pi-sense demo` |
| Pi でキーボードとマウスを使用 | `sudo systemctl stop pi-sense` |
| 入力転送を再開 | `sudo systemctl start pi-sense` |

## トラブルシューティング

<details>
<summary>Android に Pi Sense が表示されない</summary>

登録済み機器を確認してください。新規の場合は `sudo pi-sense pair` 後 90 秒以内に検索します。交換後は新しい 1 台にだけ入力を送ります。

</details>

<details>
<summary>接続済みでもゲームが反応しない</summary>

1. `sudo pi-sense status` で HID の両チャンネルを確認します。
2. Android のテスターを開き Pi で `sudo pi-sense demo` を実行します。再接続後に A と右スティックの動作を確認し Enter で終了します。デモ中は USB 入力が停止します。
3. デモだけ動く場合は **入力デバイス** とレシーバーのモードを確認します。テスターで実入力も動けばゲームの対応状況と設定を確認します。

</details>

<details>
<summary>Windows アプリが接続できない</summary>

Pi の `hostname -I` で LAN の IPv4 を調べます。同じネットワーク、サービスの稼働、PC から TCP 8743 への通信許可を確認します。ルーターのポート転送は設定しないでください。

</details>

<details>
<summary>更新または元の Bluetooth 設定への復元</summary>

Git で導入した場合は Pi のリポジトリで実行します。`--update` は OS パッケージを省略するため初回には使いません。

```sh
git pull --ff-only
sudo bash scripts/install.sh --update
sudo pi-sense status
```

`sudo pi-sense disable` で自動起動を無効にし Bluetooth 設定を戻します。プロファイルと登録情報は残ります。

</details>

## 開発者向け資料

[インストールと復旧](../SETUP_KO.md) · [実機検証](../VERIFICATION.md)（すべて韓国語）

<details>
<summary>Windows アプリをソースからビルドする</summary>

Git と [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) をインストールし、PowerShell で実行します。取得済みならリポジトリ内で `dotnet` から始めます。

```powershell
git clone https://github.com/kaito-kw-lee/pi_sense.git
cd pi_sense
dotnet publish desktop -c Release -o dist/windows
.\dist\windows\PiSense.exe
```

</details>

<details>
<summary>構成とローカルテスト</summary>

Rust の[コア](../../core/src/lib.rs)はスティック値と HID レポートを生成します。[Pi サービス](../../pi)は USB、Bluetooth、設定と管理 API を担当し、[Windows アプリ](../../desktop)は .NET 8 WPF 製です。

Windows のテストには .NET 8 SDK、MSVC ビルドツール、Rust、Python 3.11 以上、OpenSSL CLI が必要です。

```powershell
dotnet publish desktop -c Release -o dist/windows
dotnet run --project desktop -c Debug -- --render-test .tools/screens
cargo test --manifest-path core/Cargo.toml --offline
cargo build --manifest-path core/Cargo.toml --release --offline
python -B -m unittest discover -s tests -v
python -B tests/windows_client.py
```

Windows 通信テストは一時的にローカル TCP 8743 を使います。Pi では `dbus-run-session -- python3 -B tests/agent_bus.py` で登録エージェントを確認します。

</details>

## 免責事項

Pi Sense は独立したオープンソースプロジェクトです。Sony Interactive Entertainment、Raspberry Pi Ltd、ゲームのパブリッシャー各社とは提携しておらず、各社の公認や支援も受けていません。

使用前に、ゲームやプラットフォームの規約で入力変換が認められているか確認してください。プリセットがあっても、そのゲームでの使用が許可されているとは限りません。規約を守る責任は利用者にあります。

適用法令で認められる範囲で、開発者は Pi Sense の使用に起因するアカウントの制限や停止、データの損失、ハードウェアの損傷について責任を負いません。

## 商標

- Raspberry Pi is a trademark of Raspberry Pi Ltd.
- PlayStation および DualSense は Sony Interactive Entertainment Inc. の商標または登録商標です。
- Bluetooth® の文字商標は Bluetooth SIG, Inc. の登録商標です。
- その他の商標は各権利者に帰属します。

## ライセンス

Pi Sense は [MIT ライセンス](../../LICENSE) のもとで公開されています。
