# 撮影と計測の手順

README の映像と GPU 時間を、同じ条件で作り直すための手順です。

## 必要なもの

| 項目 | 内容 |
| --- | --- |
| Unity | 6000.7.1f1、Windows Build Support |
| GPU | DirectX 12 のインラインレイトレーシングに対応したもの |
| ffmpeg | WebP と MP4 の作成に使用。`libwebp_anim` と `libx264` を含むビルド |
| Python 3 | GIF の作成に使用。Pillow 10.1 以降と NumPy |

撮影中は、このプロジェクトをエディターで開かないでください。同じプロジェクトを 2 つの Unity で開くことはできません。

## 撮影

```powershell
./Tools/capture.ps1
```

`-Name` で 1 つだけ撮影できます。Unity は、このプロジェクトと同じ版を Unity Hub のインストール先から自動で探します。見つからない場合は、`-Unity` で場所を指定します。撮影済みの絵から変換だけをやり直す場合は、`-SkipRecording` を付けます。

| 名前 | シーン | 秒数 | カメラ |
| --- | --- | --- | --- |
| `grass` | `Grassland` | 22 | シーンの設定どおり |
| `endless_grass` | `EndlessGrass` | 20.5 | シーンの設定どおり |
| `snow` | `SnowFloor` | 14 | シーンの設定どおり |
| `glass_kick` | `UnityChanGlassKick` | 10.5 | シーンの設定どおり |
| `glass` | `UnityChanGlass` | 30 | シーンの設定どおり |
| `storm` | `UnityChanStorm` | 14 | シーンの設定どおり |
| `sand_wind` | `UnityChanSandWind` | 11.5 | 位置 (0.65, 1.05, -3.7)、角度 (5, 0)、画角 30 |
| `sand_pile` | `UnityChanSand` | 11 | シーンの設定どおり |
| `sand_steps` | `UnityChanSand` | 9 | シーンの設定どおり。`Step` を 0、1、2 に変えて 3 回撮影 |
| `sand_colors` | `UnityChanSand` | 11 | 位置 (0, 0.7, -1.5)、角度 (22, 0)、画角 30 |
| `rebuild` | `UnityChanRebuild` | 8.6 | シーンの設定どおり |
| `freeze` | `UnityChanFreeze` | 7.5 | シーンの設定どおり |

連番の絵は `Recordings/` に残ります。このフォルダは Git の管理対象外です。

### 映像の形式

| 形式 | 用途 | 内容 |
| --- | --- | --- |
| WebP | README に表示 | 幅 880、30 fps、フルカラー |
| MP4 | [作品ページ](https://kei013144.github.io/unity_effects/)で再生 | 幅 1920、60 fps、H.264 |
| JPG | 作品ページで再生前に表示 | 幅 1280 |
| GIF | 比較、動きの確認 | 15 fps、最大 256 色 |

動画用の絵は、縦横 2 倍の大きさで描画してから縮小します。細い線や雨粒のぎざぎざを抑えるためです。

### エディター画面の録画

README の先頭に置く `glass_kick.webp` は、エディターで再生している画面をそのまま録画して作ります。`capture.ps1 -Name glass_kick` に含まれています。単独で実行する場合は次のとおりです。

```powershell
./Tools/capture_editor.ps1
```

```powershell
python Tools/make_kick_loop.py Recordings/editor.mkv Media/glass_kick
```

- 約 1 分間、Unity が最前面に出ます。画面がそのまま写るので、ほかの窓を重ねないでください。
- 1920 × 1080、表示倍率 150% の画面を前提にしています。違う環境では、`make_kick_loop.py` の切り抜き範囲を変えてください。
- Game ビューは 3840 × 1529 で描き、Low Resolution Aspect Ratios をオフ、倍率を全体が収まる値に自動でそろえます。
- 実時間で録画するので、ほかの映像と違って PC の速度に左右されます。止まったコマが一番少ない回を自動で選びます。

途中の動きを軽い GIF で確認する場合は、撮影済みの絵から作成できます。

```powershell
python Tools/make_gif.py Recordings/storm storm_check.gif --every 4 --size 640x272 --hold 18
```

### 再現性

- 1 フレームの長さを固定します。動画用は 1/60 秒、`sand_steps` と `sand_colors` は 1/30 秒です。
- 稲妻の形と氷の割れ方は、番号（シード）で決まります。
- ガラスの割れ方と破片の初速は、板ごとに決まった乱数の種から求めます。
- 雨粒の乱数は、粒の番号と経過時間から求めます。

嵐のシーンを 2 回撮影して 7 枚を比べた結果、1 画素あたりの平均の差は 0.35 / 255 以下でした。完全な一致ではなく、雨粒の細部などにわずかな差が残ります。

## 草原のカメラ

`GrassCameraPath` の `Path` に、カメラが通る 12 個の点を設定しています。高さは、その場所の地面からの高さです。映像には 0.2 秒から 20.2 秒までを使います。

| 秒 | カメラの動き |
| --- | --- |
| 0 〜 5.5 | 草の上を進み、背中へ近づく |
| 5.5 〜 13.2 | キャラクターの周りを回り、日の当たる顔を写す |
| 13.2 〜 16.2 | 背中側へ戻り、横を抜ける |
| 16.2 〜 22 | 丘を越えながら太陽へ向かって上る |

## 鏡とガラスのカメラ

`GlassDirector` の `Path` に、カメラが通る 15 個の点を設定しています。角度は正面が 0 で、360 を超えて増えるほど周回を重ねます。

| 秒 | 出来事 | 再生速度 |
| --- | --- | --- |
| 0 | 鏡に囲まれた姿を写す | 1 |
| 7.0 | 背後の 3 枚が割れる | 7.1 秒から 7.3 秒にかけて 0.02 まで下がる |
| 15.9 | 残りの 5 枚が続けて割れる | 一時的に 0.7 まで上がり、16.3 秒に 0.02 へ戻る |
| 24.3 | 破片が床に落ちる | 25.2 秒にかけて 1 に戻る |

## 蹴りの進行

再生速度は終始等速です。カメラの点は `UnityChanGlassKick` の `GlassDirector` にあります。

| 秒 | 出来事 |
| --- | --- |
| 1.5、2.0、2.5 | 背後の鏡が 1 枚ずつ割れる |
| 3.75 | 回し蹴りを始める |
| 4.94 | つま先がガラスに届き、正面のガラスが割れる |
| 4.97 〜 5.02 | 残りの 5 枚が割れる |
| 8.25 | モーションが終わり、同じ姿勢から待機に戻る |

## 嵐のカメラ

`StormDirector` の `Shots` に設定しています。矢印の左が始まり、右が終わりの値です。角度は正面が 0 です。

| カット | 秒数 | 角度 | 距離 (m) | 高さ (m) | 見る高さ (m) | 画角 | 傾き |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 1. 水面を進む | 3 | -16 → -9 | 3.6 → 2.7 | 0.2 → 0.26 | 0.72 → 0.82 | 38 → 36 | -2.5 → -1 |
| 2. 顔に寄る | 2.2 | 20 → 13 | 1.75 → 1.45 | 1.28 → 1.34 | 1.32 → 1.36 | 24 → 22 | 1.5 → 0 |
| 3. 時間停止と回り込み | 5.6 | -40 → 38 | 3.3 → 2.3 | 0.45 → 1.75 | 0.85 → 0.95 | 38 → 40 | -3 → 3 |
| 4. 見上げる | 3.2 | 9 → 5 | 1.9 → 3.1 | 0.18 → 0.24 | 1.05 → 0.9 | 44 → 38 | 2 → 0 |

落雷は 1.7 秒、5.6 秒、11.9 秒です。再生速度は 5.65 秒から 5.75 秒にかけて 0.015 まで下がり、10.3 秒から 10.7 秒にかけて 1 に戻ります。落雷の瞬間に、カメラが最大 0.9 度揺れます。

## GPU 時間の計測

Development Build を作成し、`-gpuBenchmark` を付けて起動します。全シーンを順に再生し、結果をログに書いて終了します。

```powershell
& (./Tools/find_unity.ps1) -batchmode -projectPath . -executeMethod UnityEffects.Capture.Editor.CaptureCommand.BuildBenchmark -buildPath Builds/Benchmark/unity_effects.exe -logFile Logs/build.log
```

```powershell
./Builds/Benchmark/unity_effects.exe -gpuBenchmark -screen-width 1920 -screen-height 1080 -screen-fullscreen 0 -popupwindow -force-d3d12 -logFile Logs/benchmark.log
```

- 読み込み直後の 1 秒を除き、14 秒間の全フレームを `FrameTimingManager` で記録します。
- 垂直同期とフレームレートの上限は無効にします。
- 計測後の画面を `Application.persistentDataPath` に保存します。ビルド版の描画結果の確認に使います。
- p99 は、全フレームの 99% が収まる時間です。

ビルドすると、Unity が `ProjectSettings/` や `Assets/Settings/` の一部を書き換える場合があります。変更をコミットする前に、差分を確認してください。
