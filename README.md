# unity_effects

![Unity](https://img.shields.io/badge/Unity-6.7%20LTS-black?logo=unity)
![URP](https://img.shields.io/badge/URP-17.7.0-blue)
![Graphics API](https://img.shields.io/badge/API-DirectX%2012-green)
![Ray Tracing](https://img.shields.io/badge/Ray%20Tracing-Inline%20(RayQuery)-orange)
[![License](https://img.shields.io/badge/License-MIT-green)](LICENSE)

**日本語** | [English](README.en.md)

Unity 6.7 LTS と URP で制作した、リアルタイムのキャラクターエフェクト集です。
コンピュートシェーダーによる物理計算と、インラインレイトレーシングを中心に扱っています。

[![回し蹴りでガラスが砕け、火花と破片が飛び散る](Media/glass_kick.webp)](https://kei013144.github.io/unity_effects/#glass_kick)

映像はすべて Unity のレンダリング結果です。画像を選ぶと、[作品ページ](https://kei013144.github.io/unity_effects/)で横 1920・60 fps の動画を再生できます。

- 割れ目の線から飛ぶ火花とガラスの粉を、最大 32,768 粒までコンピュートシェーダーで計算
- 鏡とガラスの間で反射と屈折を最大 7 回たどり、最大 1,030 枚の破片の 1 枚ごとに周囲を映すレイトレーシング
- 5 cm 間隔の草を GPU で配置し、384 m 先まで風になびく、終わりのない草原
- 枝分かれする木と、球を切り落とした岩をコンピュートシェーダーで作り、走る先にフェードで出す草原
- 波動方程式で動く 1024 × 1024 の水面と、屈折した光が水底に作る網目模様
- 雨粒ごとに 1 本のレイを飛ばし、体と水面のどちらで跳ねるかを判定
- 稲妻を線状の光源として扱い、体の影と水面への映り込みをレイトレーシングで計算
- 524,288 粒の砂を GPU で計算し、CPU への読み戻しを行わずに描画
- 安息角 34° / 30° の雪崩れモデルにより、砂山が自然な傾きで静止
- 髪や服の色を 1 粒ごとに引き継ぎ、混色による濁りを回避
- 表面だけのメッシュをボクセル化し、中身の詰まった体として崩壊
- 風の抗力と渦、積もった砂の再飛散
- `RayTracingAccelerationStructure` と `RayQuery` による、床への映り込みと、レーザーによる照明と影
- 経過時間だけで位置が決まる、状態を持たない立方体の分解と再構築
- メッシュを実行時に分割し、厚みのある破片として剛体シミュレーションへ接続
- IK による足の接地と、太ももに追従するスカートの補正
- 市販のエフェクト素材を使わず、C# と HLSL で実装

## 目次

- [動作環境](#動作環境)
- [はじめかた](#はじめかた)
- [蹴りとガラスの粉砕](#蹴りとガラスの粉砕)
- [風になびく草原](#風になびく草原)
- [どこまでも走れる草原](#どこまでも走れる草原)
- [雪の足跡](#雪の足跡)
- [鏡とガラスの粉砕](#鏡とガラスの粉砕)
- [嵐の表現](#嵐の表現)
- [砂と風](#砂と風)
- [砂の崩落と堆積](#砂の崩落と堆積)
- [レーザーによる分解と再構築](#レーザーによる分解と再構築)
- [凍結と粉砕](#凍結と粉砕)
- [ステージとレイトレーシング](#ステージとレイトレーシング)
- [キャラクターの接地](#キャラクターの接地)
- [制作中に解決した問題](#制作中に解決した問題)
- [パフォーマンス](#パフォーマンス)
- [撮影と計測の再現](#撮影と計測の再現)
- [フォルダ構成](#フォルダ構成)
- [ライセンス](#ライセンス)

## 動作環境

| 項目 | 内容 |
| --- | --- |
| Unity | 6000.7.1f1（Unity 6.7 LTS） |
| レンダーパイプライン | Universal Render Pipeline 17.7.0、Linear |
| グラフィックス API | DirectX 12 |
| 確認した環境 | Windows 11、GeForce RTX 4070 |

レイトレーシングに対応していない GPU では、映り込みと、光をさえぎる影を省いて描画する設計です。動作を確認した環境は、上の表のとおりです。

## はじめかた

1. リポジトリをクローンし、Unity Hub から 6000.7.1f1 で開きます。
2. `Assets/CharacterStage/Scenes/` のシーンを開き、Play を押します。`Grassland` は `Assets/Grassland/Scenes/`、`EndlessGrass` と `SnowFloor` は `Assets/ComputeBasics/Scenes/` にあります。

| シーン | 内容 |
| --- | --- |
| `UnityChanGlassKick` | 蹴りとガラスの粉砕 |
| `Grassland` | 風になびく草原 |
| `EndlessGrass` | どこまでも走れる草原 |
| `SnowFloor` | 雪の足跡 |
| `UnityChanGlass` | 鏡とガラスの粉砕 |
| `UnityChanStorm` | 雨、落雷、水面 |
| `UnityChanSandWind` | 風で吹き飛ぶ砂 |
| `UnityChanSand` | 崩れて積もる砂 |
| `UnityChanRebuild` | レーザーによる分解と再構築 |
| `UnityChanFreeze` | 凍結と粉砕 |

エフェクトは、キャラクターに付けたコンポーネントとして独立しています。設定項目には、値を変えたときの変化を日本語のツールチップで記載しています。

## 蹴りとガラスの粉砕

10 秒の映像です。待機している間に背後の鏡が続けて崩れ、続く回し蹴りで正面のガラスと残りの鏡が一度に割れます。

**割れるタイミング**：つま先がガラスに届くコマで正面のガラスを割り、続く 0.03 〜 0.08 秒の間に残りの鏡を割ります。再生速度は終始等速です。

**火花とガラスの粉**：板を割ったときの割れ目の線を GPU に渡し、線の上から粒を放ちます。衝撃点に近いほど速く飛び、床では跳ね返ります。粉は回転しながら、光を返す向きになったときだけ強く光ります。

```hlsl
// 割れ目の線の上から 1 点を選ぶ。衝撃点に近い粒ほど勢いよく飛ばす
particle.position = lerp(_Edges[edge * 2].xyz, _Edges[edge * 2 + 1].xyz, r2);
power = 0.25 + exp(-distance(particle.position, _Origin) * 1.6);
```

| 設定 | 値 | 内容 |
| --- | --- | --- |
| `Sparks Per Pane` | 900 | 板 1 枚の割れ目から出す火花の数。同じ数の粉も出る |
| `Kick Seconds` | 4.94 秒 | 蹴りが当たる時刻 |
| `Piece Count` | 150 | 正面のガラスの破片の数。ほかの 8 枚は 110 |

- C#：[`ImpactParticles.cs`](Assets/CharacterStage/Scripts/ImpactParticles.cs)、[`GlassDirector.cs`](Assets/CharacterStage/Scripts/GlassDirector.cs)
- シェーダー：[`ImpactParticles.compute`](Assets/CharacterStage/Shaders/ImpactParticles.compute)、[`ImpactParticles.shader`](Assets/CharacterStage/Shaders/ImpactParticles.shader)

鏡とガラスの描き方は、[鏡とガラスの粉砕](#鏡とガラスの粉砕)と共通です。

## 風になびく草原

[![夕日の草原で、風になびく草の中をカメラが飛ぶ](Media/grass.webp)](https://kei013144.github.io/unity_effects/#grass)

夕日の丘を、カットを割らずに飛ぶ 20 秒の映像です。草はカメラの周りに毎フレーム配置するため、どこまで進んでも草原が続きます。

**配置**：草の位置、高さ、向きは、5 cm のマスの番号から計算します。配置を保存しなくても、同じ場所に戻れば同じ草が生えています。

**遠くの草**：カメラから離れるほどマスを 2 倍ずつ広げ、6 段階で 384 m 先まで描きます。粗いマスは、4 つの細かいマスから草を 1 本選んで使います。残りの 3 本は境目の手前で細くしておくため、切り替わりが目立ちません。

```hlsl
// 遠くのマスも、一番細かいマスの草を1本そのまま使う
int2 cell = levelCell;
for (uint level = _Level; level > 0u; level--)
    cell = ChooseChild(cell, level);
```

**描画**：1 フレームに約 143 万マスを調べ、画面に入る草だけを `RenderPrimitivesIndirect` で描きます。本数は GPU の中で受け渡し、CPU には読み戻しません。

**風と光**：風下へ流れるノイズを突風とし、寝た草ほど明るくして風の波を見せます。逆光では、葉を透けた光を加えます。

**髪と服**：髪、袖、スカート、裾の骨を、ばねと風の力で揺らします。風は草と同じ式で求めるため、草の波が届いた瞬間に髪もなびきます。体をカプセルの集まりとみなし、食い込んだ分を押し戻します。

| 設定 | 値 | 内容 |
| --- | --- | --- |
| `Height` | 0.5 m | 草の高さの目安 |
| `Width` | 0.009 m | 草の幅 |
| `Wind Speed` | 8 m/s | 突風の帯が進む速さ |
| `Wind Strength` | 0.85 | 草が倒れる度合い |
| `Avoid Radius` | 0.5 m | 足元で草が倒れる半径 |

- C#：[`GrassField.cs`](Assets/Grassland/Scripts/GrassField.cs)、[`CharacterWind.cs`](Assets/Grassland/Scripts/CharacterWind.cs)、[`HillShape.cs`](Assets/Grassland/Scripts/HillShape.cs)、[`SunsetSky.cs`](Assets/Grassland/Scripts/SunsetSky.cs)、[`GrassCameraPath.cs`](Assets/Grassland/Scripts/GrassCameraPath.cs)
- シェーダー：[`GrassField.compute`](Assets/Grassland/Shaders/GrassField.compute)、[`GrassBlade.hlsl`](Assets/Grassland/Shaders/GrassBlade.hlsl)、[`GrassBlade.shader`](Assets/Grassland/Shaders/GrassBlade.shader)、[`Grassland.hlsl`](Assets/Grassland/Shaders/Grassland.hlsl)

## どこまでも走れる草原

[![草原を走る先に、木と岩がうっすら現れる](Media/endless_grass.webp)](https://kei013144.github.io/unity_effects/#endless_grass)

走る先に草が生え、木と岩がフェードで現れる草原です。地形、草、木、岩をすべて計算で作り、配置を保存しません。

**配置**：草は 8 cm、木と岩は 7 m のマスに分け、マスの番号から位置と向きを計算します。画面に入る約 18 万本の草だけを `RenderPrimitivesIndirect` で描きます。

**木**：枝を 2 本ずつに分け、63 本の枝を作ります。枝の番号を 2 進数で読むと幹からの道順になるため、すべての枝を同時に計算できます。

**岩**：球を 18 枚の平面で切り落とします。木と岩は 4 種類ずつ、最初に 1 回だけ作ります。

**フェード**：木と岩は 49 m 先で見え始め、29 m ではっきり見えます。半透明にせず、ピクセルを間引いて薄く見せるため、描く順番の並べ替えが要りません。

```hlsl
// 49 m で見え始め、29 m ではっきり見える
prop.fade = 1.0 - smoothstep(_Fade.z, _Fade.w, distance(xz, _Fade.xy));
```

| 設定 | 値 | 内容 |
| --- | --- | --- |
| `Tree Rate` | 0.22 | 木が立つマスの割合 |
| `Rock Rate` | 0.18 | 岩が置かれるマスの割合 |
| `Fade Length` | 20 m | 見え始めてからはっきり見えるまでの長さ |

`EndlessField` は、同じ木と岩を FBX とマテリアルで置くシーンです。25 個の区画を使い回すので、当たり判定の付いたモデルも無限に並べられます。

- C#：[`EndlessGrass.cs`](Assets/ComputeBasics/Scripts/EndlessGrass.cs)、[`EndlessProps.cs`](Assets/ComputeBasics/Scripts/EndlessProps.cs)、[`EndlessGround.cs`](Assets/ComputeBasics/Scripts/EndlessGround.cs)、[`EndlessWalker.cs`](Assets/ComputeBasics/Scripts/EndlessWalker.cs)、[`EndlessField.cs`](Assets/ComputeBasics/Scripts/EndlessField.cs)
- シェーダー：[`EndlessGrass.compute`](Assets/ComputeBasics/Shaders/EndlessGrass.compute)、[`EndlessProps.compute`](Assets/ComputeBasics/Shaders/EndlessProps.compute)、[`EndlessProps.shader`](Assets/ComputeBasics/Shaders/EndlessProps.shader)、[`EndlessGround.hlsl`](Assets/ComputeBasics/Shaders/EndlessGround.hlsl)

## 雪の足跡

[![雪の上を歩き、1歩ずつ足跡が残る](Media/snow.webp)](https://kei013144.github.io/unity_effects/#snow)

歩いた所がへこみ、足跡が残る雪です。床の画像に色の代わりに雪の高さを書き込み、その高さまで面を動かします。

**踏む**：足の裏より高い雪を、足の裏の高さまで下げます。前より低くなるときだけ書き換えるため、深い跡は浅く踏み直しても埋まりません。押しのけた雪は、ふちに盛り上げます。

```hlsl
// 前より低くなるときだけ書き換える
_Snow[id.xy] = min(snow, lerp(sole, _Depth + 0.05, wall));
```

**足の判定**：足が低く、ほとんど動いていない間だけ踏みます。足を前へ運ぶ間も踏むと、足跡ではなく 1 本の溝になります。

**陰**：画面の 1 点ごとに太陽の方向へ 24 回進み、途中の雪のほうが高ければ陰にします。深い所ほど青くします。

| 設定 | 値 | 内容 |
| --- | --- | --- |
| `Size` | 2,048 | 高さを書き込む画像の 1 辺の画素数 |
| `Width` | 7 m | 足跡が残る範囲の 1 辺 |
| `Depth` | 0.075 m | 積もった雪の高さ |
| `Land Speed` | 0.8 m/s | 足が止まったとみなす速さ |

- C#：[`SnowFloor.cs`](Assets/ComputeBasics/Scripts/SnowFloor.cs)、[`SnowWalker.cs`](Assets/ComputeBasics/Scripts/SnowWalker.cs)
- シェーダー：[`SnowFloor.compute`](Assets/ComputeBasics/Shaders/SnowFloor.compute)、[`SnowFloor.shader`](Assets/ComputeBasics/Shaders/SnowFloor.shader)

## 鏡とガラスの粉砕

[![鏡とガラスが砕け、遅くなった時間の中をカメラが回り込む](Media/glass.webp)](https://kei013144.github.io/unity_effects/#glass)

鏡 6 枚とガラス 2 枚でキャラクターを囲んだ 30 秒の映像です。割れた瞬間に再生速度を 0.02 倍まで落とし、1 台のカメラがカットを割らずに破片の間を 3 周します。

**映り込み**：画面の 1 ピクセルから飛ばしたレイを、鏡では反射、ガラスでは屈折させながら、最大 7 回までたどります。向かい合った鏡の中に、姿が奥まで連なって映ります。

**体の色**：レイの交差判定で分かるのは、当たった三角形の番号と位置だけです。番号から UV と法線を引く表を用意し、鏡の中の顔や服にもテクスチャの模様を出しています。骨で変形した後の法線は、コンピュートシェーダーで毎フレーム集めます。

**ガラス**：厚み 8 mm の板として、入る面と出る面で光を曲げます。破片の縁は斜めに削った形とみなし、赤、緑、青を別々の屈折率でたどります。

```hlsl
// 青い光ほど大きく曲がる。色ごとに分けてたどると、縁に虹色がにじむ
seen.r = TraceThrough(position, view, normal, flatNormal, 1.52 - _Dispersion, distance).r;
seen.g = TraceThrough(position, view, normal, flatNormal, 1.52, distance).g;
seen.b = TraceThrough(position, view, normal, flatNormal, 1.52 + _Dispersion, distance).b;
```

**割れ方**：板を直線で繰り返し切り分け、衝撃点に近いほど細かくします。破片は 1 枚ごとに剛体として飛び、映り込みにも加わります。

**カメラ**：角度、距離、高さ、傾きを 15 個の点で指定し、滑らかな曲線でつなぎます。視線をさえぎる破片は脇へよけ、レンズのすぐ横を流れるようにしています。

| 設定 | 値 | 内容 |
| --- | --- | --- |
| `Piece Count` | 110 | 板 1 枚あたりの破片の数。8 枚で 880 |
| `Thickness` | 0.008 m | 板の厚み |
| `Burst Speed` | 3 m/s | 破片が飛ぶ速さ |
| `Time Scale` | 0.02 | 割れた後の再生速度 |
| `Clear Radius` | 0.26 m | 視線の周りから破片をよける太さ |

- C#：[`GlassDirector.cs`](Assets/CharacterStage/Scripts/GlassDirector.cs)、[`GlassPane.cs`](Assets/CharacterStage/Scripts/GlassPane.cs)、[`PaneFracture.cs`](Assets/CharacterStage/Scripts/PaneFracture.cs)、[`BodySurface.cs`](Assets/CharacterStage/Scripts/BodySurface.cs)、[`CameraKey.cs`](Assets/CharacterStage/Scripts/CameraKey.cs)
- シェーダー：[`MirrorTrace.hlsl`](Assets/CharacterStage/Shaders/MirrorTrace.hlsl)、[`GlassShard.shader`](Assets/CharacterStage/Shaders/GlassShard.shader)、[`MirrorRoom.shader`](Assets/CharacterStage/Shaders/MirrorRoom.shader)、[`BodyNormals.compute`](Assets/CharacterStage/Shaders/BodyNormals.compute)

## 嵐の表現

[![雨と落雷の中で時間が止まり、カメラが回り込む](Media/storm.webp)](https://kei013144.github.io/unity_effects/#storm)

雨、落雷、水面、濡れた体を組み合わせた 14 秒の映像です。キャラクターは雨の中を走り続けます。4 つのカットで構成し、2 回目の落雷で時間をほぼ止めて、カメラだけが回り込みます。

**水面**：8 m 四方を 1024 × 1024 に分け、波動方程式を 1/240 秒刻みで解いています。波は壁と足で跳ね返り、残りの端では吸収されます。

```hlsl
// 周りの平均より低い所は上へ、高い所は下へ引っ張られる
water.y += _WaveSpeed * _WaveSpeed * curvature * _StepSeconds;
```

水底の模様は、水面の 1 マスごとに光を 1 粒通し、屈折して届いた先を数えて求めます。映り込みと水中の足は、水面からレイを飛ばして描いています。

**雨**：粒は落ち始めるときにレイを 1 本だけ飛ばし、着地する場所と時刻を先に決めます。落下中の計算が不要になり、着地した粒は水面に波を加えます。髪の先や袖からは、しずくが滴ります。

**落雷**：2 点の中点をずらす処理を繰り返して、稲妻の形を作ります。光は 1 ピクセルあたり 10 本のシャドウレイで計算し、体の影を水底へ落とします。

| 設定 | 値 | 内容 |
| --- | --- | --- |
| `Drop Count` | 12,288 | 雨粒の数。うち 160 粒は体から滴るしずく |
| `Fall Speed` | 8 m/s | 雨の落ちる速さ |
| `Wave Speed` | 0.9 m/s | 波の伝わる速さ |
| `Time Scale` | 0.015 | 時間を止める場面での再生速度 |
| `_Reflectance` | 0.35 | 水面の映り込みを、実際の水より強める度合い |

- C#：[`StormDirector.cs`](Assets/CharacterStage/Scripts/StormDirector.cs)、[`WaterSurface.cs`](Assets/CharacterStage/Scripts/WaterSurface.cs)、[`Rainfall.cs`](Assets/CharacterStage/Scripts/Rainfall.cs)、[`Lightning.cs`](Assets/CharacterStage/Scripts/Lightning.cs)、[`WetCharacter.cs`](Assets/CharacterStage/Scripts/WetCharacter.cs)
- シェーダー：[`WaterSimulation.compute`](Assets/CharacterStage/Shaders/WaterSimulation.compute)、[`Rainfall.compute`](Assets/CharacterStage/Shaders/Rainfall.compute)、[`WaterSurface.shader`](Assets/CharacterStage/Shaders/WaterSurface.shader)、[`WetBody.shader`](Assets/CharacterStage/Shaders/WetBody.shader)

## 砂と風

[![風で砂になって吹き飛ぶキャラクター](Media/sand_wind.webp)](https://kei013144.github.io/unity_effects/#sand_wind)

砂の計算 `SandCollapse` に、風の `SandWind` を追加しています。
風上から体が削れ、積もった砂も突風で再び舞い上がります。

風は速度として直接与えず、砂との速度差に比例する力として加えています。粒ごとに係数を変えているため、流れに自然なばらつきが出ます。

```hlsl
// 風との速さの差だけ押される。軽い粒ほど風に早くなじむ
float3 wind = GetWind(grain.position);
if (any(wind != 0.0))
    grain.velocity += (wind - grain.velocity) * ((2.0 + 3.0 * random) * _DeltaTime);
```

積もった粒は、風速、斜面の向き、砂山の高さから飛びやすさを求めます。飛んだ粒の体積は砂山から差し引きます。

| 設定 | 値 | 内容 |
| --- | --- | --- |
| `Direction Degrees` | 80 | 風向き。90 で画面の右 |
| `Speed` | 7 m/s | 最大風速 |
| `Lift` | 0.15 | 上向きの風の割合 |
| `Gust` | 0.35 | 強弱の揺らぎ |
| `Windward Erosion` | 1.5 | 風上から先に崩れる度合い |

- C#：[`SandWind.cs`](Assets/SandDissolve/Scripts/SandWind.cs)
- シェーダー：[`SandCollapse.compute`](Assets/SandDissolve/Shaders/SandCollapse.compute)

## 砂の崩落と堆積

[![砂になって崩れ、山として残る様子](Media/sand_pile.webp)](https://kei013144.github.io/unity_effects/#sand_pile)

粒の運動と、砂山の形を分けて計算しています。粒どうしの衝突を解く代わりに、静止した粒の体積を高さマップへ渡し、斜面の雪崩れとして処理します。

1. `MoveGrains`：重力、風、体と砂山への接触を計算し、静止した粒を堆積させる
2. `ApplyDeposit`：堆積した体積を 256 × 256 の高さマップに加える
3. `RelaxPile`：16 方向の隣と比べ、安息角を超えた分を低い側へ流す

34° を超えると崩れ始め、30° を下回るまで流れ続けます。始まりと終わりの角度を分けることで、砂がたまってから一気に崩れる動きになります。

![落下、堆積、雪崩れの比較](Media/sand_steps.gif)

上の映像は、左から落下のみ、堆積まで、雪崩れまでを有効にした結果です。`Step` で切り替えられます。

| 設定 | 値 | 内容 |
| --- | --- | --- |
| `Grain Count` | 524,288 | 粒の数 |
| `Voxel Resolution` | 128 | 体を区切る細かさ |
| `Repose Angle` | 34° | 崩れ始める角度 |
| `Avalanche Angle` | 4° | 止まるまでに緩む角度 |
| 計算の刻み | 1/120 秒 | 固定。1 刻みにつき雪崩れを 24 回反復 |

![元の色を残した砂山](Media/sand_colors.png)

色は平均せず、最後に積もった粒の色を残します。流れ込む砂の量に応じて確率的に入れ替えるため、髪の金色や袖の水色が残ります。

- C#：[`SandCollapse.cs`](Assets/SandDissolve/Scripts/SandCollapse.cs)、[`SandBodyVoxels.cs`](Assets/SandDissolve/Scripts/SandBodyVoxels.cs)
- シェーダー：[`SandCollapse.compute`](Assets/SandDissolve/Shaders/SandCollapse.compute)、[`SandCollapse.shader`](Assets/SandDissolve/Shaders/SandCollapse.shader)

## レーザーによる分解と再構築

[![レーザーで立方体に分かれ、元に戻る様子](Media/rebuild.webp)](https://kei013144.github.io/unity_effects/#rebuild)

レーザーが通過した高さから体を立方体に分け、足元から組み立て直します。

立方体は `Graphics.RenderPrimitives` で描画し、頂点バッファを使いません。位置は経過時間と乱数だけから頂点シェーダーで求めます。前のフレームの状態に依存しないため、同じ時刻なら必ず同じ形になります。

```hlsl
// 上から順に離れ、下から順に戻る
float leave = _ScanTimes.y * (1.0 - height);
float back = _ScanTimes.z + _ScanTimes.w * height;
```

レーザーは線状の光源として扱い、床と体を照らします。1 ピクセルあたり 10 点へシャドウレイを飛ばし、腕や髪の影も求めます。サンプル点は見込み角が等間隔になるように選び、少ない本数でもノイズを抑えています。

| 設定 | 値 | 内容 |
| --- | --- | --- |
| `Voxel Resolution` | 72 | 身長方向の分割数 |
| `Scan Seconds` | 2.2 秒 | 分解にかける時間 |
| `Rebuild Seconds` | 2.2 秒 | 再構築にかける時間 |
| `Fly Distance` | 0.45 m | 外へ広がる距離 |
| `Scan Color` | HDR (0.05, 1.1, 3.0) | 発光色 |

- C#：[`LaserRebuild.cs`](Assets/CharacterStage/Scripts/LaserRebuild.cs)
- シェーダー：[`ScanVoxels.shader`](Assets/CharacterStage/Shaders/ScanVoxels.shader)、[`ScanBody.shader`](Assets/CharacterStage/Shaders/ScanBody.shader)

## 凍結と粉砕

[![足元から凍り、砕ける様子](Media/freeze.webp)](https://kei013144.github.io/unity_effects/#freeze)

足元から霜を広げ、凍りきった時点のポーズでメッシュを分割します。

- 分割：表面の三角形を、最も近い種の点ごとにまとめるボロノイ分割
- 厚み：内側の面と割れ目の側面を生成し、14 mm の板にする
- 物理：破片ごとに凸の `MeshCollider` と `Rigidbody` を設定
- 映り込み：破片を加速構造に追加し、落下中も床へ映す

霜の筋は、2 つのノイズの差が小さい場所を細く抜き出して描いています。テクスチャは追加していません。

| 設定 | 値 | 内容 |
| --- | --- | --- |
| `Piece Count` | 160 | 分割に使う種の数 |
| `Thickness` | 0.014 m | 氷の厚み |
| `Freeze Seconds` | 2 秒 | 凍結にかける時間 |
| `Burst Speed` | 1.1 m/s | 破片が飛ぶ速さ |
| `Seed` | 7 | 割れ方を決める番号 |

- C#：[`FreezeShatter.cs`](Assets/CharacterStage/Scripts/FreezeShatter.cs)、[`PosedBody.cs`](Assets/CharacterStage/Scripts/PosedBody.cs)
- シェーダー：[`IceBody.shader`](Assets/CharacterStage/Shaders/IceBody.shader)

## ステージとレイトレーシング

床の映り込みと光の影は、フラグメントシェーダーからインラインでレイを飛ばして求めます。レイトレーシング専用のパスやシェーダーテーブルは使っていません。

キャラクターはスキニングで毎フレーム変形するため、`DynamicGeometry` として登録し、`LateUpdate` で加速構造を更新します。

```csharp
part.rayTracingMode = part is SkinnedMeshRenderer
    ? RayTracingMode.DynamicGeometry
    : RayTracingMode.DynamicTransform;

m_accelStruct.Build();
Shader.SetGlobalRayTracingAccelerationStructure(s_accelStructId, m_accelStruct);
```

砂になって消えた部分は、レイの交差判定の中で除外します。見えている形と、床に映る形が一致します。

```hlsl
if (!isBody || _SandCutEnabled < 0.5 || position.y < GetCutY(position.xz))
    query.CommitNonOpaqueTriangleHit();
```

升目はテクスチャを使わず、シェーダーで計算しています。1 ピクセルより細い線は、太さを保って濃度を下げ、遠方のちらつきを抑えます。

| マテリアル `TrainingGrid` | 値 | 内容 |
| --- | --- | --- |
| `_CellSize` | 0.5 m | 太い線の間隔 |
| `_Divisions` | 5 | 太い線の間の分割数 |
| `_Reflection` | 0.9 | 映り込みの強さ。浅い角度ほど強く反射 |
| `_ShadowDarkness` | 0.55 | 影の濃さ |

- C#：[`StageRayTracing.cs`](Assets/CharacterStage/Scripts/StageRayTracing.cs)
- シェーダー：[`StageRayTracing.hlsl`](Assets/CharacterStage/Shaders/StageRayTracing.hlsl)、[`TrainingGrid.shader`](Assets/CharacterStage/Shaders/TrainingGrid.shader)

## キャラクターの接地

- [`FootGroundIk.cs`](Assets/CharacterStage/Scripts/FootGroundIk.cs)：足元の高さと傾きを調べ、Humanoid の IK で足を合わせます。
- [`SkirtFollow.cs`](Assets/CharacterStage/Scripts/SkirtFollow.cs)：スカートの動きを持たないモーションに対し、太ももの回転を伝えて脚の突き抜けを抑えます。

## 制作中に解決した問題

| 現象 | 原因 | 対応 |
| --- | --- | --- |
| 待機モーションの手が、ループのたびに約 24 mm 跳ねる | 元データの先頭の数コマで、姿勢が乱れていた | 使う範囲を 4 コマ目からに変え、始点と終点をつなげて解決 |
| 回転すると、ガラス越しの体だけ別の姿勢に見える | レイトレーシング用の体に、腰の回転を渡していなかった | 全部位の位置と向きを毎フレーム更新 |
| 割れる瞬間に映像が止まる | 破片をレイトレーシング用のデータに初めて加えたコマで、形の構築に最大 80 ms かかっていた | 全部の破片を読み込み時に見えない状態で登録し、割れた瞬間は表示を切り替えるだけに変更 |
| ガラス越しの体がぼける | 透明な板の奥行きで、ピントが計算されていた | 割れる前の板だけ、奥行きを書かないように変更 |
| 砂山に尖った柱が残る | 残っている体の真下へ砂が流れ込めない | 体の上面より高い砂は流れ込めるように変更 |
| 砂山が角ばる | 砂の流れる方向が 8 方向のみ | 16 方向に拡張 |
| 風下に砂の壁ができる | 計算範囲の端で砂が止まる | 端に届いた砂を範囲外へ出たものとして除去 |
| ビルドすると氷の破片が消える | 実行中に作るマテリアルのキーワードが、未使用とみなされて除去された | `shader_feature` を `multi_compile` に変更 |
| 氷の破片の一部が白く光る | 1 mm 未満の辺で法線の長さが 0 になり、計算結果が不正な値になった | 辺の長さをそろえてから法線を計算 |
| 床と壁が描画されない | レイを使うフラグメント側だけにキーワードを付けた | 頂点側にも同じキーワードを付けて解決 |

## パフォーマンス

処理時間を抑えるため、次の設計にしています。

- 粒子の計算から描画までを GPU 上で完結させ、CPU への読み戻しを行わない
- 雨のレイは毎フレームではなく、粒が落ち始めるときに 1 本だけ飛ばす
- 1 フレームあたりの計算の刻み数に上限を設け、処理落ちが連鎖しないようにする
- 砂山の雪崩れは、隣との高さの差だけで解き、粒どうしの衝突判定を行わない

## 撮影と計測の再現

映像の撮影と GPU 時間の計測は、リポジトリに含まれるスクリプトで再現できます。撮影では 1 フレームの長さを固定するため、PC の速度に左右されません。

```powershell
./Tools/capture.ps1 -Name glass_kick
```

先頭の映像だけは、エディターで再生している画面をそのまま録画したものです。

必要なソフトウェア、カメラの設定値、計測の手順は [`Docs/CAPTURE.md`](Docs/CAPTURE.md) に記載しています。

## フォルダ構成

| パス | 内容 |
| --- | --- |
| `Assets/Grassland/` | 草原の C#、シェーダー、シーン |
| `Assets/SandDissolve/` | 砂と風の C#、シェーダー |
| `Assets/CharacterStage/` | ステージ、鏡とガラス、嵐、分解、凍結、接地、各シーン |
| `Assets/ComputeBasics/` | コンピュートシェーダー入門用の小さなサンプル |
| `Assets/MirrorSphere/` | 反射する球のサンプル |
| `Assets/Capture/` | 撮影と計測の C# |
| `Assets/UnityChan/` | ユニティちゃんの素材とライセンス文書 |
| `Docs/` | 撮影と計測の手順 |
| `Tools/` | 撮影と変換のスクリプト |
| `Media/` | README と作品ページの画像、映像 |
| `index.html` | 作品ページ |

## ライセンス

### ソースコード

The source code in this repository is open source under the [MIT License](LICENSE).
You are free to use, modify and redistribute it, including for commercial purposes.
The license does not cover the Unity-chan assets in `Assets/UnityChan/`, or images and videos that show the character.

C# とシェーダーは MIT ライセンスで公開しています。`Assets/UnityChan/` の素材と、キャラクターが映る画像・映像は対象外です。

### ユニティちゃん

© Unity Technologies Japan/UCL

このリポジトリには、ユニティちゃんの 3D モデル、モーション、テクスチャが含まれています。
これらのアセットは、『[ユニティちゃんライセンス](http://unity-chan.com/download/license.html)』で提供されています。ご利用の際は、『[キャラクター利用のガイドライン](http://unity-chan.com/download/guideline.html)』も併せてご確認ください。

- ライセンス全文：[`Assets/UnityChan/License/`](Assets/UnityChan/License/)
- 入手元：[unity3d-jp/Temprun_with_unitychan](https://github.com/unity3d-jp/Temprun_with_unitychan)
- 本作品は個人による二次創作であり、公式の製品ではありません。
