# unity_effects

![Unity](https://img.shields.io/badge/Unity-6.7%20LTS-black?logo=unity)
![URP](https://img.shields.io/badge/URP-17.7.0-blue)
![Graphics API](https://img.shields.io/badge/API-DirectX%2012-green)
![Ray Tracing](https://img.shields.io/badge/Ray%20Tracing-Inline%20(RayQuery)-orange)
[![License](https://img.shields.io/badge/License-MIT-green)](LICENSE)

[日本語](README.md) | **English**

A collection of real-time character effects built with Unity 6.7 LTS and URP.
The work centers on physics in compute shaders and inline ray tracing.

[![A roundhouse kick shatters the glass, throwing sparks and shards](Media/glass_kick.webp)](https://kei013144.github.io/unity_effects/#glass_kick)

All footage is rendered in Unity. Select an image to play the 1920-pixel-wide, 60 fps video on the [showcase page](https://kei013144.github.io/unity_effects/).

- Sparks and glass dust emitted along the cracks, up to 32,768 particles in a compute shader
- Ray tracing that follows up to 7 reflections and refractions between mirrors and glass, so each of up to 1,030 shards shows its surroundings
- An endless field of wind-blown grass, placed on the GPU at 5 cm spacing and drawn out to 384 m
- A field where branching trees and plane-cut rocks, both built in compute shaders, fade in ahead of the runner
- A 1024 × 1024 water surface driven by the wave equation, with caustics from refracted light
- One ray per raindrop decides whether it splashes on the body or on the water
- Lightning is treated as a line light, with ray-traced body shadows and reflections on the water
- 524,288 sand grains simulated and drawn on the GPU, with no readback to the CPU
- An avalanche model with 34° / 30° repose angles, so piles settle at a natural slope
- Every grain keeps the color of the hair or clothing it came from, which avoids muddy blending
- The surface-only mesh is voxelized, so the body collapses as a solid volume
- Wind drag and turbulence, which also lift sand that has already settled
- Floor reflections, laser lighting and laser shadows with `RayTracingAccelerationStructure` and `RayQuery`
- Stateless cubes for disassembly and rebuild, positioned from elapsed time alone
- Runtime mesh fracture into thick shards, driven by rigid body physics
- Foot placement with IK, and a skirt correction that follows the thighs
- Written in C# and HLSL, without commercial effect assets

## Table of Contents

- [Requirements](#requirements)
- [Getting Started](#getting-started)
- [Kick and Glass Shatter](#kick-and-glass-shatter)
- [Wind-Blown Grassland](#wind-blown-grassland)
- [Endless Running Field](#endless-running-field)
- [Snow Footprints](#snow-footprints)
- [Mirror and Glass Shatter](#mirror-and-glass-shatter)
- [Storm](#storm)
- [Sand and Wind](#sand-and-wind)
- [Sand Collapse and Piling](#sand-collapse-and-piling)
- [Laser Disassembly and Rebuild](#laser-disassembly-and-rebuild)
- [Freeze and Shatter](#freeze-and-shatter)
- [Stage and Ray Tracing](#stage-and-ray-tracing)
- [Character Grounding](#character-grounding)
- [Problems Solved](#problems-solved)
- [Performance](#performance)
- [Reproducing the Footage](#reproducing-the-footage)
- [Folder Structure](#folder-structure)
- [License](#license)

## Requirements

| Item | Details |
| --- | --- |
| Unity | 6000.7.1f1 (Unity 6.7 LTS) |
| Render pipeline | Universal Render Pipeline 17.7.0, Linear |
| Graphics API | DirectX 12 |
| Tested on | Windows 11, GeForce RTX 4070 |

On a GPU without ray tracing, the project is designed to draw without the reflections and light occlusion. The tested environment is the one listed above.

## Getting Started

1. Clone the repository and open it from Unity Hub with 6000.7.1f1.
2. Open a scene in `Assets/CharacterStage/Scenes/` and press Play. `Grassland` is in `Assets/Grassland/Scenes/` and `EndlessGrass` and `SnowFloor` are in `Assets/ComputeBasics/Scenes/`.

| Scene | Content |
| --- | --- |
| `UnityChanGlassKick` | A kick that shatters glass and mirrors |
| `Grassland` | Wind-blown grass at sunset |
| `EndlessGrass` | A field she can run through without end |
| `SnowFloor` | Footprints in snow |
| `UnityChanGlass` | Shattering mirrors and glass |
| `UnityChanStorm` | Rain, lightning and water |
| `UnityChanSandWind` | Sand blown away by wind |
| `UnityChanSand` | Sand that collapses and piles up |
| `UnityChanRebuild` | Laser disassembly and rebuild |
| `UnityChanFreeze` | Freeze and shatter |

Each effect is a self-contained component on the character. Code comments and Inspector tooltips are written in Japanese.

## Kick and Glass Shatter

A 10-second sequence. The mirrors behind the character collapse one after another while she stands idle, then a roundhouse kick breaks the glass in front and all remaining mirrors at once.

**Timing**: the front pane breaks on the frame the toes reach it, and the remaining mirrors follow within 0.03 to 0.08 seconds. Playback stays at normal speed throughout.

**Sparks and glass dust**: the crack lines of each pane are sent to the GPU, and particles are emitted along them. They fly faster near the point of impact and bounce off the floor. Dust flakes spin and flash only when they face the light.

```hlsl
// Pick a point on a crack line. Particles near the impact are thrown harder
particle.position = lerp(_Edges[edge * 2].xyz, _Edges[edge * 2 + 1].xyz, r2);
power = 0.25 + exp(-distance(particle.position, _Origin) * 1.6);
```

| Setting | Value | Description |
| --- | --- | --- |
| `Sparks Per Pane` | 900 | Sparks from the cracks of one pane. The same number of dust flakes is added |
| `Kick Seconds` | 4.94 s | Time of the impact |
| `Piece Count` | 150 | Shards of the front pane. The other eight use 110 |

- C#: [`ImpactParticles.cs`](Assets/CharacterStage/Scripts/ImpactParticles.cs), [`GlassDirector.cs`](Assets/CharacterStage/Scripts/GlassDirector.cs)
- Shaders: [`ImpactParticles.compute`](Assets/CharacterStage/Shaders/ImpactParticles.compute), [`ImpactParticles.shader`](Assets/CharacterStage/Shaders/ImpactParticles.shader)

The mirrors and glass are drawn as described in [Mirror and Glass Shatter](#mirror-and-glass-shatter).

## Wind-Blown Grassland

[![The camera flies through wind-blown grass at sunset](Media/grass.webp)](https://kei013144.github.io/unity_effects/#grass)

A 20-second uncut flight over hills at sunset. The grass is placed around the camera every frame, so the field continues wherever the camera goes.

**Placement**: The position, height and direction of each blade come from the number of its 5 cm cell. Nothing is stored, yet the same blade is there when the camera returns.

**Distant grass**: Cells double in size with distance, in 6 levels out to 384 m. A coarse cell reuses one blade from its four finer cells. The other three thin out before the border, which hides the switch.

```hlsl
// A distant cell reuses one blade from the finest cells
int2 cell = levelCell;
for (uint level = _Level; level > 0u; level--)
    cell = ChooseChild(cell, level);
```

**Drawing**: About 1.43 million cells are tested per frame, and only the blades in view are drawn with `RenderPrimitivesIndirect`. The count stays on the GPU, with no readback to the CPU.

**Wind and light**: Noise that travels downwind acts as gusts, and flattened grass is drawn brighter to show the waves. Against the sun, light passing through the blades is added.

**Hair and clothes**: The bones of the hair, sleeves, skirt and hems swing under spring and wind forces. The wind uses the same formula as the grass, so the hair moves as a wave of grass arrives. The body is treated as a set of capsules, and anything that sinks into it is pushed back out.

| Setting | Value | Details |
| --- | --- | --- |
| `Height` | 0.5 m | Typical blade height |
| `Width` | 0.009 m | Blade width |
| `Wind Speed` | 8 m/s | Speed of the gust bands |
| `Wind Strength` | 0.85 | How far the grass bends |
| `Avoid Radius` | 0.5 m | Radius in which grass bends away from the feet |

- C#: [`GrassField.cs`](Assets/Grassland/Scripts/GrassField.cs), [`CharacterWind.cs`](Assets/Grassland/Scripts/CharacterWind.cs), [`HillShape.cs`](Assets/Grassland/Scripts/HillShape.cs), [`SunsetSky.cs`](Assets/Grassland/Scripts/SunsetSky.cs), [`GrassCameraPath.cs`](Assets/Grassland/Scripts/GrassCameraPath.cs)
- Shaders: [`GrassField.compute`](Assets/Grassland/Shaders/GrassField.compute), [`GrassBlade.hlsl`](Assets/Grassland/Shaders/GrassBlade.hlsl), [`GrassBlade.shader`](Assets/Grassland/Shaders/GrassBlade.shader), [`Grassland.hlsl`](Assets/Grassland/Shaders/Grassland.hlsl)

## Endless Running Field

[![Trees and rocks fade in ahead as the character runs](Media/endless_grass.webp)](https://kei013144.github.io/unity_effects/#endless_grass)

A 20-second run. Grass grows ahead of the runner, and trees and rocks fade in. The terrain, grass, trees and rocks are all computed, and no placement is stored.

**Placement**: Grass uses 8 cm cells, trees and rocks use 7 m cells. Position and direction come from the cell number. Only the roughly 180,000 blades on screen are drawn, with `RenderPrimitivesIndirect`.

**Trees**: Each branch splits in two, for 63 branches in total. A branch number read in binary gives the path from the trunk, so every branch is computed at the same time.

**Rocks**: A sphere is cut by 18 planes. Four trees and four rocks are built once at the start.

**Fade**: Trees and rocks start to appear at 49 m and are solid at 29 m. Pixels are skipped instead of blended, so no sorting is needed.

**Foot contact**: The stride of the motion is doubled to match 6.5 m/s, and IK holds each foot in place while it is on the ground.

```hlsl
// Starts to appear at 49 m, solid at 29 m
prop.fade = 1.0 - smoothstep(_Fade.z, _Fade.w, distance(xz, _Fade.xy));
```

| Setting | Value | Meaning |
| --- | --- | --- |
| `Tree Rate` | 0.22 | Share of cells with a tree |
| `Rock Rate` | 0.18 | Share of cells with a rock |
| `Fade Length` | 20 m | Distance from first visible to solid |

`EndlessField` places the same trees and rocks as FBX models with materials. It reuses 25 chunks, so models with colliders can also repeat without end.

- C#: [`EndlessGrass.cs`](Assets/ComputeBasics/Scripts/EndlessGrass.cs), [`EndlessProps.cs`](Assets/ComputeBasics/Scripts/EndlessProps.cs), [`EndlessGround.cs`](Assets/ComputeBasics/Scripts/EndlessGround.cs), [`EndlessWalker.cs`](Assets/ComputeBasics/Scripts/EndlessWalker.cs), [`EndlessStride.cs`](Assets/ComputeBasics/Scripts/EndlessStride.cs), [`EndlessField.cs`](Assets/ComputeBasics/Scripts/EndlessField.cs)
- Shaders: [`EndlessGrass.compute`](Assets/ComputeBasics/Shaders/EndlessGrass.compute), [`EndlessProps.compute`](Assets/ComputeBasics/Shaders/EndlessProps.compute), [`EndlessProps.shader`](Assets/ComputeBasics/Shaders/EndlessProps.shader), [`EndlessGround.hlsl`](Assets/ComputeBasics/Shaders/EndlessGround.hlsl)

## Snow Footprints

[![Walking on snow leaves a footprint at every step](Media/snow.webp)](https://kei013144.github.io/unity_effects/#snow)

Snow that sinks where the character walks. The floor texture stores the snow height instead of a color, and the surface moves to that height.

**Pressing**: Snow above the sole is lowered to the height of the sole. A pixel changes only when it gets lower, so a shallow step never fills a deep print. The displaced snow is raised along the edge.

```hlsl
// Write only when the snow gets lower
_Snow[id.xy] = min(snow, lerp(sole, _Depth + 0.05, wall));
```

**Foot contact**: A foot presses only while it is low and nearly still. Pressing while the foot swings forward would leave a groove instead of footprints.

**Shade**: Each pixel takes 24 steps toward the sun and is shaded when the snow on the way is higher. Deeper snow is tinted blue.

| Setting | Value | Details |
| --- | --- | --- |
| `Size` | 2,048 | Pixels per side of the height texture |
| `Width` | 7 m | Side of the area that keeps footprints |
| `Depth` | 0.075 m | Height of the untouched snow |
| `Land Speed` | 0.8 m/s | Speed below which a foot counts as still |

- C#: [`SnowFloor.cs`](Assets/ComputeBasics/Scripts/SnowFloor.cs), [`SnowWalker.cs`](Assets/ComputeBasics/Scripts/SnowWalker.cs)
- Shaders: [`SnowFloor.compute`](Assets/ComputeBasics/Shaders/SnowFloor.compute), [`SnowFloor.shader`](Assets/ComputeBasics/Shaders/SnowFloor.shader)

## Mirror and Glass Shatter

[![Mirrors and glass shatter, and the camera flies through the shards in slow motion](Media/glass.webp)](https://kei013144.github.io/unity_effects/#glass)

A 30-second sequence with the character surrounded by six mirrors and two panes of glass. When they break, playback slows to 0.02×, and a single uncut camera move circles the character three times through the shards.

**Reflections**: a ray from each pixel is reflected by mirrors and refracted by glass, for up to 7 bounces. Facing mirrors show the character repeating into the distance.

**Character color**: a ray hit only returns a triangle index and a position. A lookup table turns the index into UVs and normals, so the face and clothing keep their texture inside the mirrors. A compute shader gathers the skinned normals every frame.

**Glass**: each pane is 8 mm thick and bends light where it enters and where it leaves. Shard edges are treated as beveled, and red, green and blue are traced with separate refractive indices.

```hlsl
// Blue bends the most. Tracing each color separately gives the edges a rainbow fringe
seen.r = TraceThrough(position, view, normal, flatNormal, 1.52 - _Dispersion, distance).r;
seen.g = TraceThrough(position, view, normal, flatNormal, 1.52, distance).g;
seen.b = TraceThrough(position, view, normal, flatNormal, 1.52 + _Dispersion, distance).b;
```

**Fracture**: a pane is cut repeatedly along straight lines, with finer pieces near the point of impact. Each shard flies as its own rigid body and is included in the reflections.

**Camera**: angle, distance, height and roll are set at 15 points and joined by a smooth curve. Shards that would block the view are moved aside, so they pass close to the lens.

| Setting | Value | Description |
| --- | --- | --- |
| `Piece Count` | 110 | Shards per pane, 880 for all eight |
| `Thickness` | 0.008 m | Pane thickness |
| `Burst Speed` | 3 m/s | Speed of the flying shards |
| `Time Scale` | 0.02 | Playback speed after the break |
| `Clear Radius` | 0.26 m | Width of the area kept clear along the view |

- C#: [`GlassDirector.cs`](Assets/CharacterStage/Scripts/GlassDirector.cs), [`GlassPane.cs`](Assets/CharacterStage/Scripts/GlassPane.cs), [`PaneFracture.cs`](Assets/CharacterStage/Scripts/PaneFracture.cs), [`BodySurface.cs`](Assets/CharacterStage/Scripts/BodySurface.cs), [`CameraKey.cs`](Assets/CharacterStage/Scripts/CameraKey.cs)
- Shaders: [`MirrorTrace.hlsl`](Assets/CharacterStage/Shaders/MirrorTrace.hlsl), [`GlassShard.shader`](Assets/CharacterStage/Shaders/GlassShard.shader), [`MirrorRoom.shader`](Assets/CharacterStage/Shaders/MirrorRoom.shader), [`BodyNormals.compute`](Assets/CharacterStage/Shaders/BodyNormals.compute)

## Storm

[![Time stops in a thunderstorm while the camera orbits the character](Media/storm.webp)](https://kei013144.github.io/unity_effects/#storm)

A 14-second sequence that combines rain, lightning, water and a wet character running through the rain. It has four shots. At the second strike, time almost stops and only the camera moves around the character.

**Water**: an 8 m square is divided into 1024 × 1024 cells, and the wave equation is solved in steps of 1/240 s. Waves reflect off the wall and the feet, and are absorbed at the other edges.

```hlsl
// Cells below the average of their neighbors are pulled up, cells above it are pulled down
water.y += _WaveSpeed * _WaveSpeed * curvature * _StepSeconds;
```

The caustics come from sending one photon through each water cell and counting where it lands after refraction. Reflections and the submerged feet are drawn with rays from the water surface.

**Rain**: each drop casts a single ray when it starts to fall, which fixes its landing point and time in advance. No work is needed while it falls, and a drop that lands on the water adds a wave. Drops also drip from the hair tips and sleeves.

**Lightning**: the bolt is shaped by repeated midpoint displacement. Its light uses 10 shadow rays per pixel and casts the body's shadow onto the bottom of the water.

| Setting | Value | Description |
| --- | --- | --- |
| `Drop Count` | 12,288 | Number of raindrops, 160 of which drip from the body |
| `Fall Speed` | 8 m/s | Speed of the falling rain |
| `Wave Speed` | 0.9 m/s | Speed at which waves travel |
| `Time Scale` | 0.015 | Playback speed while time is stopped |
| `_Reflectance` | 0.35 | How far reflections are strengthened beyond real water |

- C#: [`StormDirector.cs`](Assets/CharacterStage/Scripts/StormDirector.cs), [`WaterSurface.cs`](Assets/CharacterStage/Scripts/WaterSurface.cs), [`Rainfall.cs`](Assets/CharacterStage/Scripts/Rainfall.cs), [`Lightning.cs`](Assets/CharacterStage/Scripts/Lightning.cs), [`WetCharacter.cs`](Assets/CharacterStage/Scripts/WetCharacter.cs)
- Shaders: [`WaterSimulation.compute`](Assets/CharacterStage/Shaders/WaterSimulation.compute), [`Rainfall.compute`](Assets/CharacterStage/Shaders/Rainfall.compute), [`WaterSurface.shader`](Assets/CharacterStage/Shaders/WaterSurface.shader), [`WetBody.shader`](Assets/CharacterStage/Shaders/WetBody.shader)

## Sand and Wind

[![The character turns to sand and blows away](Media/sand_wind.webp)](https://kei013144.github.io/unity_effects/#sand_wind)

`SandWind` adds wind to the `SandCollapse` simulation. The body erodes from the windward side, and gusts lift the settled sand again.

Wind is not applied as a velocity. It is a force proportional to the speed difference between the air and the grain. The coefficient varies per grain, which gives the flow a natural spread.

```hlsl
// Only the speed difference pushes the grain. Lighter grains follow the wind sooner
float3 wind = GetWind(grain.position);
if (any(wind != 0.0))
    grain.velocity += (wind - grain.velocity) * ((2.0 + 3.0 * random) * _DeltaTime);
```

For settled grains, the chance of lifting off depends on wind speed, slope direction and pile height. The volume of each lifted grain is subtracted from the pile.

| Setting | Value | Description |
| --- | --- | --- |
| `Direction Degrees` | 80 | Wind direction. 90 is screen right |
| `Speed` | 7 m/s | Maximum wind speed |
| `Lift` | 0.15 | Share of upward wind |
| `Gust` | 0.35 | Variation in strength |
| `Windward Erosion` | 1.5 | How much earlier the windward side erodes |

- C#: [`SandWind.cs`](Assets/SandDissolve/Scripts/SandWind.cs)
- Shader: [`SandCollapse.compute`](Assets/SandDissolve/Shaders/SandCollapse.compute)

## Sand Collapse and Piling

[![The character collapses into a pile of sand](Media/sand_pile.webp)](https://kei013144.github.io/unity_effects/#sand_pile)

Grain motion and pile shape are computed separately. Instead of solving collisions between grains, settled grains pass their volume to a height map, which is then processed as avalanches.

1. `MoveGrains`: applies gravity, wind and contact with the body and pile, then deposits grains that have stopped
2. `ApplyDeposit`: adds the deposited volume to a 256 × 256 height map
3. `RelaxPile`: compares 16 neighboring directions and moves the excess above the repose angle downhill

A slope starts to slide above 34° and keeps flowing until it drops below 30°. Separate start and stop angles let sand build up and then give way at once.

![Comparison of falling, piling and avalanching](Media/sand_steps.gif)

From left to right: falling only, with piling, and with avalanches. The `Step` setting switches between them.

| Setting | Value | Description |
| --- | --- | --- |
| `Grain Count` | 524,288 | Number of grains |
| `Voxel Resolution` | 128 | How finely the body is divided |
| `Repose Angle` | 34° | Angle at which sliding starts |
| `Avalanche Angle` | 4° | How far the slope relaxes before it stops |
| Time step | 1/120 s | Fixed, with 24 avalanche iterations per step |

![A sand pile that keeps the original colors](Media/sand_colors.png)

Colors are not averaged. Each cell keeps the color of the last grain to settle. Colors are swapped at random in proportion to the incoming sand, so the gold of the hair and the blue of the sleeves remain.

- C#: [`SandCollapse.cs`](Assets/SandDissolve/Scripts/SandCollapse.cs), [`SandBodyVoxels.cs`](Assets/SandDissolve/Scripts/SandBodyVoxels.cs)
- Shaders: [`SandCollapse.compute`](Assets/SandDissolve/Shaders/SandCollapse.compute), [`SandCollapse.shader`](Assets/SandDissolve/Shaders/SandCollapse.shader)

## Laser Disassembly and Rebuild

[![A laser breaks the character into cubes, which then reassemble](Media/rebuild.webp)](https://kei013144.github.io/unity_effects/#rebuild)

The body breaks into cubes as the laser passes, then reassembles from the feet up.

The cubes are drawn with `Graphics.RenderPrimitives` and no vertex buffer. The vertex shader derives each position from elapsed time and a random number. Nothing depends on the previous frame, so the same time always gives the same shape.

```hlsl
// Leaves from the top down, returns from the bottom up
float leave = _ScanTimes.y * (1.0 - height);
float back = _ScanTimes.z + _ScanTimes.w * height;
```

The laser is a line light that illuminates the floor and the body. Each pixel casts shadow rays to 10 points on it, which also gives shadows from the arms and hair. The points are spaced evenly by viewing angle, which keeps noise low with few rays.

| Setting | Value | Description |
| --- | --- | --- |
| `Voxel Resolution` | 72 | Divisions along the body height |
| `Scan Seconds` | 2.2 s | Duration of disassembly |
| `Rebuild Seconds` | 2.2 s | Duration of the rebuild |
| `Fly Distance` | 0.45 m | How far the cubes spread |
| `Scan Color` | HDR (0.05, 1.1, 3.0) | Emission color |

- C#: [`LaserRebuild.cs`](Assets/CharacterStage/Scripts/LaserRebuild.cs)
- Shaders: [`ScanVoxels.shader`](Assets/CharacterStage/Shaders/ScanVoxels.shader), [`ScanBody.shader`](Assets/CharacterStage/Shaders/ScanBody.shader)

## Freeze and Shatter

[![The character freezes from the feet and shatters](Media/freeze.webp)](https://kei013144.github.io/unity_effects/#freeze)

Frost spreads from the feet, and the mesh is fractured in the pose it holds when fully frozen.

- Fracture: a Voronoi split that groups surface triangles by their nearest seed point
- Thickness: inner faces and crack sides are generated to form 14 mm plates
- Physics: each shard has a convex `MeshCollider` and a `Rigidbody`
- Reflection: shards are added to the acceleration structure and reflect in the floor as they fall

Frost veins are drawn where two noise values are nearly equal. No textures were added.

| Setting | Value | Description |
| --- | --- | --- |
| `Piece Count` | 160 | Number of seeds used for the fracture |
| `Thickness` | 0.014 m | Ice thickness |
| `Freeze Seconds` | 2 s | Duration of freezing |
| `Burst Speed` | 1.1 m/s | Speed of the flying shards |
| `Seed` | 7 | Number that determines the fracture pattern |

- C#: [`FreezeShatter.cs`](Assets/CharacterStage/Scripts/FreezeShatter.cs), [`PosedBody.cs`](Assets/CharacterStage/Scripts/PosedBody.cs)
- Shader: [`IceBody.shader`](Assets/CharacterStage/Shaders/IceBody.shader)

## Stage and Ray Tracing

Floor reflections and light shadows are traced inline from the fragment shader. No dedicated ray tracing pass or shader table is used.

The skinned character deforms every frame, so it is registered as `DynamicGeometry` and the acceleration structure is updated in `LateUpdate`.

```csharp
part.rayTracingMode = part is SkinnedMeshRenderer
    ? RayTracingMode.DynamicGeometry
    : RayTracingMode.DynamicTransform;

m_accelStruct.Build();
Shader.SetGlobalRayTracingAccelerationStructure(s_accelStructId, m_accelStruct);
```

Parts that have turned to sand are rejected during ray intersection, so the reflection always matches the visible shape.

```hlsl
if (!isBody || _SandCutEnabled < 0.5 || position.y < GetCutY(position.xz))
    query.CommitNonOpaqueTriangleHit();
```

The grid is computed in the shader without textures. Lines thinner than a pixel keep a fixed width and fade instead, which reduces flicker in the distance.

| `TrainingGrid` material | Value | Description |
| --- | --- | --- |
| `_CellSize` | 0.5 m | Spacing of the major lines |
| `_Divisions` | 5 | Divisions between major lines |
| `_Reflection` | 0.9 | Reflection strength, higher at grazing angles |
| `_ShadowDarkness` | 0.55 | Shadow darkness |

- C#: [`StageRayTracing.cs`](Assets/CharacterStage/Scripts/StageRayTracing.cs)
- Shaders: [`StageRayTracing.hlsl`](Assets/CharacterStage/Shaders/StageRayTracing.hlsl), [`TrainingGrid.shader`](Assets/CharacterStage/Shaders/TrainingGrid.shader)

## Character Grounding

- [`FootGroundIk.cs`](Assets/CharacterStage/Scripts/FootGroundIk.cs): reads the height and slope under each foot and places the feet with Humanoid IK.
- [`SkirtFollow.cs`](Assets/CharacterStage/Scripts/SkirtFollow.cs): for motions without skirt animation, passes the thigh rotation to the skirt to reduce leg clipping.

## Problems Solved

| Symptom | Cause | Solution |
| --- | --- | --- |
| The hands jump about 24 mm each time the idle motion loops | The pose was corrupted in the first few frames of the source clip | Started the clip at frame 4 and matched its start and end |
| Running feet float, and left and right move differently | The Avatar generated for each motion took a mid-run pose as its reference, and the clip range cut the cycle short | Use the character's own Avatar and one full cycle. The mean error against the source fell from 183 mm to 1.5 mm |
| While spinning, the body seen through glass has a different pose | The hip rotation was not passed to the ray tracing copy of the body | Updated the transform of every part each frame |
| Playback freezes at the moment of the break | Building the ray tracing geometry of shards added for the first time took up to 80 ms in one frame | Registered every shard at load time in a hidden state, so the break only switches visibility |
| The body looks blurred through clear glass | Focus was computed from the depth of the pane | Stopped the unbroken pane from writing depth |
| Sharp columns remain in the sand pile | Sand could not flow in under the remaining body | Allowed sand higher than the top of the body to flow in |
| Sand piles look angular | Sand flowed in only 8 directions | Extended to 16 directions |
| A wall of sand forms downwind | Sand stopped at the edge of the simulation area | Removed sand that reaches the edge |
| Ice shards disappear in a build | The keyword of a runtime material was stripped as unused | Changed `shader_feature` to `multi_compile` |
| Some ice shards glow white | Edges under 1 mm produced zero-length normals and invalid values | Normalized the edge lengths before computing the normal |
| The floor and wall are not drawn | The keyword was declared only for the fragment stage that uses rays | Declared the same keyword for the vertex stage |

## Performance

The following design choices keep processing time low.

- Particles are simulated and drawn entirely on the GPU, with no readback to the CPU
- Rain rays are cast once when a drop starts to fall, not every frame
- The number of simulation steps per frame is capped, so a slow frame does not cause further slow frames
- Avalanches are solved from height differences alone, without collisions between grains

## Reproducing the Footage

The recording and GPU time measurement can be reproduced with the scripts in this repository. Recording uses a fixed frame time, so the result does not depend on the speed of the PC.

```powershell
./Tools/capture.ps1 -Name glass_kick
```

The exception is the lead clip, which is a direct recording of the Editor in Play mode.

Required software, camera settings and measurement steps are described in [`Docs/CAPTURE.md`](Docs/CAPTURE.md) (Japanese).

## Folder Structure

| Path | Content |
| --- | --- |
| `Assets/Grassland/` | C#, shaders and scene of the grassland |
| `Assets/SandDissolve/` | C# and shaders for sand and wind |
| `Assets/CharacterStage/` | Stage, mirrors and glass, storm, rebuild, freeze, grounding and scenes |
| `Assets/ComputeBasics/` | Small samples for learning compute shaders |
| `Assets/MirrorSphere/` | Reflective sphere sample |
| `Assets/Capture/` | C# for recording and measurement |
| `Assets/UnityChan/` | Unity-chan assets and license documents |
| `Docs/` | Recording and measurement steps |
| `Tools/` | Recording and conversion scripts |
| `Media/` | Images and videos for the README and the showcase page |
| `index.html` | Showcase page |

## License

### Source code

The source code in this repository is open source under the [MIT License](LICENSE).
You are free to use, modify and redistribute it, including for commercial purposes.
The license does not cover the Unity-chan assets in `Assets/UnityChan/`, or images and videos that show the character.

### Unity-chan

© Unity Technologies Japan/UCL

This repository contains 3D models, motions and textures of Unity-chan.
These assets are provided under the [Unity-chan License](http://unity-chan.com/download/license.html). Please also read the [character use guidelines](http://unity-chan.com/download/guideline.html) before using them.

- Full license text: [`Assets/UnityChan/License/`](Assets/UnityChan/License/)
- Source: [unity3d-jp/Temprun_with_unitychan](https://github.com/unity3d-jp/Temprun_with_unitychan)
- This is a personal derivative work, not an official product.
