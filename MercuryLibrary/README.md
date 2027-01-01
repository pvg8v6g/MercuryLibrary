# MercuryLibrary

MercuryLibrary is a specialized WinUI 3 component library designed to simplify the creation of high-performance, interactive graphical applications.
It provides a set of tools and controls built on top of Win2D, bridging the gap between standard WinUI controls and the needs of game-like or
real-time rendering environments.

The library is particularly useful for developers who need to manage complex sprite-based rendering, coordinate-based positioning, and low-latency
update loops within a modern Windows application using MVVM patterns.

### Version

Current version: `10.4.0`

From 10.0.0 on, the version number starts with the .NET version the library is made for:

 - **First number**: the .NET version. `10.x.x` is for .NET 10, and it only changes when the library moves to a new .NET.
 - **Middle number**: new features. A change that breaks existing code also raises it, and is marked **Breaking** under Changes.
 - **Last number**: fixes only.

The version before 10.0.0 was 1.0.46. Nothing was left out in between, only the numbering changed.

### Features
 - **3D scenes (v10.4.0)**: a `Scene` has land, models and Effekseer effects standing in one world, where everything hides what's behind it. Models are drawn in three flat tones with a dark line around them, move by blended motions, cast sun shadows, and show as a light outline while something stands in front of them. A `ScenePicture` puts it among a canvas' other sprites, so everything 2D still lies over it. It draws on the device Win2D already uses and needs no other package.
 - **3D models and motions (v10.4.0)**: `ModelFile` and `MotionFile` read and write `.model` and `.motion`, the library's own files for 3D characters, props and how they move. A motion finds the bones by name, so one motion fits every skeleton with the same names.
 - **3D that opens where you were (v10.3.0)**: give a `TerrainView` a `Start` and it first looks at that spot, as near as you say, instead of at the whole of the land.
 - **Walking behind the art of several maps (v10.2.0)**: put in a `SceneDepth` for each map shown side by side, and pictures hide behind the art of whichever one they're standing on, or reaching over to.
 - **Water recolours what's under it, and it dries back (v10.1.0)**: a `WaterStyle` has a `Bed`, a `WaterBed` with a `Hue` and how strongly it takes over, `Saturation`, `Contrast` and `Brightness`. Sand, dirt and rock can all look like they belong under the same sea without painting a floor for it. The pictures never change: what the water leaves keeps its underwater colours while it's wet and gets its own back as it dries, from the top down. Water runs off props sooner than ground dries.
 - **Sharp rock and exact game view in 3D (v1.0.46)**: a `TerrainView` puts a `RockSurface`'s textures on steep faces on the graphics card, sharp from every side and up close, and with `IsGroundTilted` its `Game` view shows the map's own picture pixel for pixel.
 - **Painting land in 3D (v1.0.45)**: give a `TerrainView` a `BrushSize` and the left button becomes a brush: a ring lies on the ground under the pointer and `BrushCommand` is told where it presses, moves and lets go, in map pixels. What painting does is up to you; set new `Heights` while the stroke goes on and the land changes under the brush. An `Overlay` picture shows over the ground's own, for marking what's painted. The new `Game` mode looks at the land straight on without perspective, at the angle the map is drawn at, so it lines up with a 2D game's own picture pixel for pixel.
 - **Land in 3D (v1.0.44)**: `TerrainView` shows a height map in 3D with a ground picture laid over it. Orbit round it, move over it and zoom, or switch to `Walk` and walk through it at eye height. Level ground shows the picture exactly as it was painted, and slopes are shaded by the way they face. It draws with Direct3D 11 on the device Win2D already uses, so it needs no other package. It draws on a thread of its own, and only when something changes, so the page around it stays free.
 - **Shoreline ripples stay at the foot of tall art (v1.0.43)**: give a `Water` with heights the art's `RowsPerUnit` and its shoreline ripples ring the foot of a spire or pillar standing in the water instead of climbing its sides.
 - **Sun shadows from the heights (v1.0.42)**: `SunShadow` lays the shadows map art throws from the sun or moon over the art, worked out from its `SceneHeights`: cliffs, walls, buildings, rocks and pillars shade the ground and anything lower behind them, with soft edges. Turn `Direction` and `Length` with the clock and they swing round and lengthen toward dusk; they use the same meaning as a `ShadowCast`, so the art's shadows and the characters' agree. It is worked out again only when the sun has moved enough (`Redraw`). `ShadeAt` tells you on the CPU how much of the sun a spot gets, to dim a character in a cliff's shadow or take away their own sun shadow there. Replaces a painted shadow layer.
 - **Lights shade by the way surfaces face (v1.0.42)**: with heights, a `PointLight` works out which way every pixel's surface faces from the heights round it and darkens surfaces turned away from the light (the far side of a pillar or rock, a wall facing away). Facing never adds light: everything that faces the light keeps what its distance gives it, floors included. Nothing new to make: it comes from the same heights file. `Facing` (0 to 1) sets how much it matters and `FacingWrap` how soft the turn is.
 - **Character shadows (v1.0.41)**: `CharacterShadow` draws the shadows a character throws, from the character's own picture with nothing to paint: a soft oval under the feet (`Contact`) and any number of silhouettes laid on the ground away from a light, the sun or the moon (`Casts`, each a `ShadowCast` with a direction, a length and a darkness). The silhouettes fade toward their tips and are softened a little, and with a `GroundRow` they hide behind map art like the character does. `PointLight.ReachAt` says how much of a light reaches a point (its falloff, cone and walls), so a game can tell which lights should throw a shadow.

- **GameCanvasView**: A high-performance canvas control for WinUI 3 powered by Win2D, designed for real-time rendering and game-like applications.
- **UpdateCallback**: A bindable property to hook into the game update loop from your ViewModel, allowing for clean MVVM-compliant logic.
- **PictureBox**: A sprite-like component for `GameCanvasView` supporting positioning (X, Y, Z), viewport clipping, blend modes, image effects (scale, rotation, hue, saturation, contrast, brightness, opacity), a color tint and a mask.
- **High Performance**: Leverages Win2D's hardware acceleration for smooth graphics.
- **WinUI 3 Ready**: Built on the latest Windows App SDK.
- **New String Is Null or Empty Extension**
- **New Dictionary GetOrDefault Extension**: Safely retrieve values from a dictionary with a default fallback. (v1.0.8)
 - **New BlendMode enum with attribute mapping (v1.0.9)**: Friendlier `BlendMode` values (e.g., `Multiply`, `Screen`, `Overlay`) map to Win2D's `BlendEffectMode` via a custom `BlendModeAttribute`.
 - **New EnumExtensions.GetAttribute helper (v1.0.9)**: Utility to read attributes from enum members, used to resolve the underlying `BlendEffectMode` at runtime.
 - **PictureBox BlendMode API update (v1.0.9)**: `PictureBox.BlendMode` now uses the library’s `BlendMode` enum for clearer, stable public API.
 - **Rendering pipeline glue for blends (v1.0.9)**: `GameCanvasView` uses the new enum+attribute approach to apply Win2D blend effects during drawing.
 - **New PictureBox image-effect properties (v1.0.10)**: `PictureBox` now exposes `ScaleX`/`ScaleY` (default `1.0`), `Rotate` (degrees), `Hue`, `Saturation`, `Contrast`, and `Brightness`, using decimals for percentage-style values (`1.0` = 100%) and neutral color values at `0`.
 - **Effect rendering chain in GameCanvasView (v1.0.10)**: `GameCanvasView` applies a Win2D effect chain (crop → hue → saturation → contrast → exposure → scale/rotate → opacity) per sprite on both the blended and non-blended draw paths.
 - **NuGet now ships the compiled XAML resources (v1.0.11)**: the package includes `MercuryLibrary.pri` alongside the assembly so apps consuming the library via NuGet can load `GameCanvasView` without a `XamlParseException`.
 - **Thread-safe draw loop (v1.0.12)**: `GameCanvasView` now snapshots the `Sprites` collection before rendering each frame, so mutating the bound collection from the UI thread (e.g. clearing/re-adding sprites) no longer throws `InvalidOperationException: Collection was modified`.
 - **Optional FPS counter (v1.0.12)**: `GameCanvasView` now exposes a bindable `ShowFps` property (default `false`) that toggles the on-canvas FPS overlay.
 - **Safe sprite loading before device creation (v1.0.13)**: `GameCanvasView` no longer throws `ArgumentException: The control does not currently have a CanvasDevice associated with it.` when sprites are added to the bound collection before the control has created its Win2D device (e.g. when a popup's canvas is populated as it opens).
 - **Bindable `ClearColor` (v1.0.14)**: `GameCanvasView` now exposes a bindable `ClearColor` property (default `Black`) so the canvas background color can be chosen by the consumer.
 - **Anchor overlay (v1.0.14)**: `GameCanvasView` now exposes bindable `AnchorRect` and `AnchorColor` properties to draw a reference rectangle (e.g. a red anchor box) behind all sprites; it is hidden by default (`AnchorColor` defaults to transparent).
 - **Blend modes composite against the background (v1.0.15)**: `GameCanvasView` now seeds its render accumulator with the `ClearColor` and anchor overlay, so blend-mode sprites blend against the canvas background and the sprites beneath them instead of against transparency (which previously made blended sprites disappear when no opaque sprite was behind them).
 - **Selection highlight (v1.0.15)**: `GameCanvasView` now exposes bindable `SelectionRect`, `SelectionColor` (default transparent/off) and `SelectionThickness` (default `2`) properties to draw a border rectangle on top of all sprites (e.g. to indicate a selected cell in an editor).
 - **Optional image DPI (v1.0.16)**: `GameCanvasView` now exposes a bindable `ImageDpi` property (`int`, default `0`). At `0` each image loads at the DPI saved in its file; any other value loads every image at that DPI. Win2D sizes images by DPI (a 72 DPI image is drawn 96 / 72 = 1.33x bigger), so setting `96` draws every image one image pixel per screen pixel no matter what DPI it was saved with.
 - **Color tint (v1.0.17)**: `PictureBox` now exposes `TintColor`, `TintStrength` (`0` = off, `1` = full) and `TintBlendMode`. The tint covers only the picture's own pixels (never the transparent space around them), so a character can flash red when hit or turn green when poisoned, and fading `TintStrength` fades the color in and out.
 - **Distortions (v1.0.18)**: `Shockwave` and `HeatHaze` bend whatever has been drawn under them, like looking through moving glass. Add them to `Sprites` like any picture; their place in the list decides what they bend.
 - **Weather (v1.0.19)**: `Weather` draws rain, snow or ash over the canvas (or an area of it), with wind, size, speed, an overcast sky, rain splashes and rising ash embers. It animates on its own and stays put in the world when the view scrolls.
 - **Lightning (v1.0.20)**: `Lightning` draws a bolt of lightning from code between two points: jagged at every scale, with forks, a coloured glow around a white-hot core, a glow where it lands and an optional flash over the whole scene. A new `Seed` gives a new bolt, so changing it every few frames makes it crackle.
 - **Effekseer effects (v1.0.21)**: `EffekseerEffect` plays Effekseer particle effects (`.efkefc`, the format most effect packs come in) live on the canvas, blending with everything drawn before it. Each effect is centred on a point and sized by a screen height.
 - **Effekseer effects the right way up (v1.0.22)**: effects are no longer drawn upside down, and `RotateZ` turns them clockwise, like `PictureBox.Rotate`.
 - **Effekseer screen parts (v1.0.23)**: `EffekseerEffect.ScreenParts` decides what happens to the parts of an effect made to cover the whole screen, such as a dim behind it or a full-screen flash: drawn as made, left out, or always across the whole canvas.
 - **Effekseer hidden parts (v1.0.24)**: `EffekseerPart.Read` lists an effect's parts, and `EffekseerEffect.HiddenParts` leaves any of them out, such as one burst far bigger than the rest of the effect.
 - **Effekseer effects split across the scene (v1.0.25)**: an `EffekseerEffect` with a `Source` draws another effect's playing effect again, at its own place in the sprites, showing only its `ShownParts`. A magic circle can lie under the characters while its sparks rise over them.
 - **Screen transitions (v1.0.26)**: `ScreenTransition` takes the whole screen away from a point, the way a battle starts: Shatter, Sun Flare, Swirl, Mosaic, Zoom Blur, Slash, Ink Bleed or Fade. It can tint the screen first, red for an ambush.
 - **Smoke (v1.0.27)**: `Smoke` draws a cloud of smoke from code out of soft, noisy puffs: a burst that rolls out, hangs thick and drifts apart (a smoke bomb or a puff of dust), or a plume that keeps rising and leaning with the wind (a campfire or chimney). It's worked out from its age, so it can be scrubbed to any moment.
 - **Light map (v1.0.29)**: `LightMap` darkens everything before it in `Sprites` by an `Ambient` colour (night, a cave), and every `PictureBox` with `IsLight` set pushes that darkness back. A lamp at full strength shows the scene as it looks by day, tinted by its colour, and never brighter, so lamps can light a wide area without washing out the map. `Glow` adds a share of each light over the scene so flames still look hot.
 - **Fog (v1.0.30)**: `Fog` draws drifting fog or mist from code over the canvas or an area of it. Two layers of soft noise drift with the wind at different sizes and speeds so it keeps changing shape, `Patchiness` breaks it into banks with clear air between, an area's edges fade out, and it stays put in the world when the view scrolls. Put it before a `LightMap` and lamps light it at night.
 - **Bodies of water (v1.0.34)**: water regions can belong to a named body of water, each with its own level (`Water.SetLevel(body, level)`). Regions in the same body fill and drain together, so a canal and its lake drawn as several rectangles move as one, while two canals that don't touch can drain separately.
 - **Water splashes (v1.0.33)**: `Water.Splash(x, y, size)` sends rings out across the water from a point, for a footstep or something dropped in. The rings bend and shade the floor under them rather than drawing lines, break up along their length and drift with the current; bigger splashes churn the water where they go in and throw up drops (`Water.Spray`). `Water.DepthAt(x, y)` says how deep the water is at a point, so a game can tell who is standing in it.
 - **Water (v1.0.32)**: `Water` draws water from code with a pixel shader, so there are no animation frames or masks to make. Give it stretches of water (`WaterRegion`: a floor, the height of its banks, a flow and a shore width) and a `Level`: wherever the level is above the floor there's water, as deep as the difference. The floor shows through, tinted by depth, bright and clear along the shore and falling away into the dark, and bent by the swell. Rivers carry their glints downstream. Changing `Level` over time fills or drains it while you watch, and the ground it leaves stays wet for a while. Optional shoreline ripples light the floor along the shore. `WaterStyle` has presets for the sea, a clear river, a cave pool, a swamp and the cold grey of a dam.
 - **Lights from code (v1.0.40)**: `PointLight` is a torch, lamp, campfire or crystal with no picture to paint: a spot on the ground, a height above it, a reach, a colour, a soft edge, flicker and an optional cone. With a `LightMap` it pushes the night back like a light picture does and adds a little glow. Give it the map art's `SceneHeights` and it lights the world in 3D: its reach runs up and down as well as across, and anything standing between a pixel and the light (a cliff, a wall, a boulder) throws that pixel into shadow, so light stops at walls. Without heights it's a soft circle.
 - **Drawing a scene off screen (v1.0.39)**: `SceneDrawing.Draw` draws any picture made from code (`Water`, `Waterfall`, `WaterSpray`, `Fog`, `Smoke`, `Lightning`) onto your own render target exactly as `GameCanvasView` does, so a scene can be saved as an image with its water and waterfalls in it.
 - **Shaped areas (v1.0.38)**: a water region can have an `Outline`, its corners in order round its edge, so a lake, a bend or a slanted bank isn't stuck to a rectangle: the water is only inside the shape and its shore slopes in from the shape's edge. A `Waterfall` or a `Distortion` such as `HeatHaze` can be given a `Clip` shape and only shows inside it.
 - **Walking behind map art (v1.0.37)**: pre-rendered map art with heights (`SceneHeights`) decides who is in front pixel by pixel, with no hand-cut layer over the player. Put a `SceneDepth` after the art and give pictures a `GroundRow` (where they stand on the ground); each is hidden wherever the art stands nearer the camera. A character walks behind a cliff, under an arch or behind a wall, and in front of it when they're in front.
 - **Terrain heights for water (v1.0.37)**: give a `Water` the height of the ground under every pixel (`Water.Heights`, a `SceneHeights` read from a file made with the map art) and it fills the real terrain: wherever a region's level is above the ground there's water, with a sharp shore wherever the level meets it. Raising the level climbs the real banks, lowering it pulls back down the real slopes and leaves a wet band that dries. Optional: without heights water works as before.
 - **Held water (v1.0.36)**: a `PictureBox` can hold water inside it, such as a trough, a barrel or a fountain's basin. Give it a water image made with the picture (`HeldWaterPath`) and a `HeldWaterLevel`, and the water is drawn inside the picture in a `WaterStyle`, under its front rim and over its floor at every level, so raising the level fills it while you watch.
 - **Masks (v1.0.31)**: a `PictureBox` can be cut by a greyscale mask image (`MaskPath`): white shows the picture, black or transparent hides it and grey shows it partly. `MaskViewport` picks the part of the mask laid over the picture, so one big mask can cut many tiles. It lets a repeating animated picture show only where it belongs, such as foam along one shore or light ripples in the shallows.

### Changes

- 10.4.0
  - `Scene` with a `SceneCamera`, a `SceneSun`, and lists of `SceneLand`, `SceneModel` and `SceneEffect`. `ScenePicture` shows one in a `GameCanvasView`; `SceneRenderer` draws one into a `CanvasRenderTarget` of yours. `LoadedModel.LoadAsync` reads a model; its pictures are read when it first comes near the view, and only the graphics card keeps them.
  - Fixed: an app with two canvases, one of them with a 3D scene, could close by itself. The Windows projection it was built with (WinRT.Runtime 2.1) let the garbage collector free a drawing session while it was still being closed. The library is built with 10.0.26100.57 now, and **an app that uses it needs the same or a newer one**: `<WindowsSdkPackageVersion>10.0.26100.57</WindowsSdkPackageVersion>`.
  - Lights of the flat canvas share their working pictures instead of making new ones for every light of every frame, and the sun's shadow only draws what can throw a shadow into the picture, which more than halves what it costs over a large world.
  - `SceneLand.CanComeLater` is for land put in the scene before anybody gets near it: the picture goes on without it until it's made. `Scene.Timed` tells how long each part of a frame took, to find out what a slow one was about.
  - `SceneModel.Shape` stretches a model or makes it lean, along its own axes: a bridge made longer without getting wider, or one that goes up to a higher bank. Its light, lines, shadows and `Hit` follow.
  - A world can be moved as a whole, as when a game's next map becomes its middle: the shadows its lights have already stay.
  - `SceneWater` puts a `Water` in a `Scene`, with the same look as in 2D. Its depth comes from whatever stands in it, and its bigger splashes throw up drops (`HasSpray`). `Ready()` works its pictures out ahead, on a thread of your choice, so it doesn't cost a frame when it comes into view.
  - `SceneLight` puts a `PointLight` in a `Scene`: all its settings mean what they do in 2D. Up to 64 show at once. The 8 that light the most of the view cast soft shadows of land, props and characters; the next 24 stop at walls and whatever else stands still, so a lamp indoors doesn't light the street. Whoever carries one (`Carrier`) doesn't stand in its light.
  - `Scene.Darkness` takes a `LightMap` for night and caves, which the lights push back. Effects shine through it.
  - `SceneSun.FromShadow` turns the sun to where its shadows fall a given way and length, and `Strength` fades them out at dusk or under clouds.
  - `SceneWaterfall` puts a `Waterfall` in a `Scene` between two ends of an edge, facing any way and following the edge where it bends or slopes (`Edge`), with its mist and the water heaving where it lands.
  - `SceneModel.Contact` is how dark the soft round shadow under somebody's feet is. It stays on the ground when they jump.
  - `SceneCard` puts smoke, or an image such as an animation's sheet or a balloon, in a `Scene`. It gets the light that's where it is. `Scene.Fog` lays a `Fog` over the scene, and `SceneCamera.Scroll` is what a `Weather` lying over the scene is scrolled by.
  - For map editors: `SceneLand.Overlay` lays a see-through picture over the land and may change every frame, `Scene.Brush` shows a brush's ring that follows the ground, `SceneLand.Hit` and `SceneModel.Hit` find what's under the pointer, and `SceneModel.Opacity` shows a model half there.
  - Stones stand along the edges of high ground that falls away behind it in a scene, so its far side can be seen and cliffs don't end in thin points. Lands that touch each other look at one another's edges, so cliffs, stones and slopes run on over a border as if it weren't there. `SceneLand.HasStones` turns them off.
  - `SceneLand.Surface` is ground made of up to 8 repeating textures with a share of each, instead of one big picture. It stays sharp near by, runs on over the borders of joined lands and takes far less memory.
  - Land that changes keeps showing as it was until its new shape and pictures are ready, and the old ones are given back at once.
  - Parts of an Effekseer effect no longer go missing at random. Effekseer left some of their values unset.
  - `GameCanvasView` gives the graphics memory of its scenes and effects back as soon as it leaves the screen, and makes them again when it returns.
  - `Scene.ReadyImages` reads images for `SceneCard`s before they're needed, and a card with a brightening blend mode adds its light to what's behind it.
  - `SceneModel.Paint` lays a colour over a model after the light, flat or with one of the blend modes, as a `PictureBox`'s tint does.
  - Land up to 40 tiles over the middle of a `SceneCamera`'s view without an opening is always in the picture, not cut off in front, and the edge of a `SceneWater` follows its regions' outlines smoothly.
  - Two programs can load the same Effekseer effect at once.
  - The depth that soft effects fade against is always drawn whole.
  - `EffekseerBridge.dll` can draw effects with a 3D camera and a shared depth. Effects on a flat canvas draw as before.
  - Effects fade out just before the ground or a wall they cut into, so they don't end in a straight line (`SceneEffect.Softness`).
  - A scene can hold as many lands as a world has maps, each with its own rock at full sharpness: only the blocks in view are drawn, and what's within 30 tiles of the view is made ready on other threads, models as well.
  - `MercuryLibrary.SceneComponents` is new. `ModelFile` is a 3D model: its `Points`, `Corners`, `Parts` with their pictures, and `Bones`. `MotionFile` is one motion, 30 pictures a second. Both have `Load`, `Read`, `Save` and `Write`, and refuse a file that's damaged, of another kind or newer than the library with an `InvalidDataException` that says why.
  - `MotionFile.Fit(bones)` puts a motion on another skeleton with the same bone names, also when its bones are longer or turned differently at rest.
- 10.3.0
  - `TerrainView.Start`: a `TerrainStart` with `X` and `Y` in map pixels and `Size`, about how many map pixels there are from the top of the view to the bottom. It counts when `Heights` of another size are set, so set it first. None (the default) looks at the whole of the land, as `ResetCamera()` still does.
- 10.2.1
  - Fixed: with `TerrainView.IsGroundTilted`, low ground right behind a cliff or a hill showed a copy of the picture on top of it, so anything painted up there seemed to be painted behind it too. The map's camera never sees that ground, so the picture has nothing for it. It now takes its look from the nearest ground further north that does show, mirrored. The `Game` view draws exactly as before.
- 10.2.0
  - `GameCanvasView`: pictures and `PointLight`s wholly past the edges of the canvas are no longer drawn. Each one used to cost as much as one in view, so big scenes with many sprites are much faster. Nothing looks different.
  - `GameCanvasView`: setting or adding to `Sprites` no longer waits for the frame being drawn, which could hold up the app for as long as a frame takes.
  - Several `SceneDepth`s in the `Sprites` now work together, for art of maps lying side by side. Every `PictureBox.GroundRow` after them is counted from the top of the first one's art: add how many map pixels lower the picture's own art starts. A second one used to take the place of the first. With one `SceneDepth` everything draws as before.
- 10.1.1
  - Fixed: with `Heights`, a `Water` was also drawn outside its regions wherever the ground was more than 1 below its own lowest floor, so a shallow lake showed up over a deep sea on the same map.
- 10.1.0
  - `WaterStyle.Bed` (`WaterBed`): `Hue` (degrees), `HueStrength` (0 to 1), `Saturation`, `Contrast` and `Brightness` (1 is unchanged) for everything under the water, before its `Tint`. The default, `WaterBed.None`, changes nothing, so water that stands still draws exactly as before.
  - What the water leaves keeps the `Bed`'s colours, darkened by `WetDarkness`, and fades back to its own. `WaterStyle.GroundDrySeconds` (14) and `PropDrySeconds` (5) say how long each takes.
  - `PictureBox.IsProp`: something lying on the floor, drawn before the `Water`, dries as a prop instead of as ground.
  - `Water.DryingAt(x, y)` gives a `WaterDrying`: how far up something standing in the water is still wet, and how wet. `PictureBox.Wetness`, `WetTop`, `WetBottom` and `WetStyle` draw it on a picture that comes after the `Water`.
  - `SceneDrawing.Draw` has an optional `props` target, for drying props sooner off screen.
  - **Breaking**: `Water.DryRate` is gone. Drying goes by seconds out of the water, set on the style, not by heights a second.

- 10.0.0
  - New version numbers: the first number is now the .NET version (see Version above). Code written for 1.0.46 works without changes.
  - Fix: dragging sideways in `TerrainView`'s `Orbit` view turned the land the wrong way. The near side of the land now follows the pointer: drag right and it goes right.
- 1.0.46
  - `TerrainView.Rock`: a `RockSurface` with the kinds of rock (`RockTexture`: a repeating texture and an optional one in patches over it), a `Cover` picture saying where it is, how dark and what's under water (seen through `WaterColor`), and `Shares` when there's more than one kind (up to 8). Faces steeper than about 45 degrees are always rock.
  - `TerrainView.IsGroundTilted`: the `Ground` picture is the map as its tilted camera draws it, instead of one from straight above.
  - `TerrainViewMode.Game` lines the map's pixels up with the screen's, so at a `Scale` of 1 (on a screen at 100%) nothing is smoothed.
  - `TerrainView.Detail` (`GroundDetail`): a sharper picture of the part being looked at, for land too big for one picture. `TerrainView.SpotCommand` is given a `Point` in map pixels whenever the view has moved a little way, so the app can make the next one.
- 1.0.45
  - `TerrainView.BrushSize` (map pixels across, 0 for no brush, the default) and `BrushCommand`, an `ICommand` given a `TerrainBrushPoint`: `Action` (`Pressed`, `Moved`, `Released`), `X` and `Y` in map pixels, and `OnLand`. `Moved` also comes without a button down, for showing what's under the pointer. With a brush the right button turns the land or looks round, and the middle button or Shift moves over it.
  - During a stroke the brush goes by the land as it was when the stroke started, and the camera's height stays put, so ground rising under the brush doesn't push it along.
  - `TerrainView.Overlay`: a `TerrainImage` laid over the ground's own picture by its transparency, one copy over all the land.
  - `TerrainViewMode.Game`: north up, no perspective, at the angle of the camera the heights were made for (`TerrainHeights.FromTiltedMap`). Dragging moves, the wheel zooms, and `TerrainCamera.Scale` is how big it draws a map pixel (1 is full size).
  - New heights with land in the same places keep the triangles there are, so changing them often is quicker.
  - The demo's Terrain 3D tab has a brush and the game view.

- 1.0.44
  - Added `TerrainView` (namespace `MercuryLibrary.TerrainComponents`), a control showing land in 3D. `Heights` is the land and `Ground` the picture on it, laid on from straight above (none leaves it white). `GroundTileSize` is how many map pixels one copy of the picture covers before it repeats, or 0 (the default) for one copy over all the land. `Shading` (0 to 1) is how much slopes are lit and shaded, and `SkyColor` the background. All can be bound.
  - `TerrainView.Mode`: `Orbit` (drag to turn, drag with the right or middle button or with Shift held to move, wheel to zoom) or `Walk` (W A S D or the arrow keys, Shift for faster, drag to look). `EyeHeight` and `WalkSpeed` are in map pixels. Walking follows the ground up and down but isn't stopped by cliffs, only by the edge of the land and holes in it. `ResetCamera()` looks at the whole of the land again; `Camera` (a `TerrainCamera`) can be read or set from code, with `Redraw()` after.
  - Added `TerrainHeights`: a grid of heights seen from straight above (a `SceneHeights` is by place on a slanted picture instead), NaN where there's no land. `FromTiltedMap(columns, rows, values, step, cameraAngle, rowsPerUnit)` gives a map drawn by a tilted camera its true proportions. `GroundAt(x, z)` is the height at a place. Setting new heights over the same area keeps the camera where it is.
  - Added `TerrainImage`: a picture read with `LoadAsync(path)` or made from RGBA bytes.
  - Known limit: the ground picture is laid on from above, so it stretches down steep cliffs.
  - The demo app has a Terrain 3D tab.

- 1.0.43
  - Added `Water.RowsPerUnit` (the same as a `SceneDepth`'s, 0 by default). With `Heights`, the shoreline ripples used to follow every edge where raised art is next to water on the picture, all the way up a spire standing in a lake. With the art's scale set, they only follow edges where the water touches the art. 0 draws exactly as 1.0.42.
  - Known limit: art cut off by the picture's top edge counts as going on past it (a cliff running into the next map), so a spire whose tip is cut off there keeps its ripples.

- 1.0.42
  - New `SunShadow` (with `Shaders\SunShadow.hlsl`): the art's own shadows from the sun or moon, from its heights: `Heights`, `RowsPerUnit`, `Direction` (degrees, 0 east, 90 south), `Length` (shadow length per height of what throws it), `Color`, `Opacity`, `Redraw` (degrees the sun must turn before it is worked out again), and `ShadeAt(ground, height)` on the CPU. Put it in the Sprites just after the map art.
  - `PointLight.Facing` (default 1) and `PointLight.FacingWrap` (default 0.35): with heights, each pixel's surface direction is worked out from its neighbours' heights, placed in the world the same way the pixel is, and a surface turned away from the light gets less of it (none when it faces fully away). Facing never brightens anything. 0 turns it off. Without heights it does nothing.

  - Fix: a `PointLight`'s wall test now walks the line to the light across a floor plan made from the heights (for every spot on the ground, the tallest art standing on it) instead of across the picture. Something tall drawn up the picture no longer shadows the floor it is merely drawn over (a pillar threw its shadow toward the light), and a wall no longer shadows its own face. Wall shadows are tested a little either side of the line, wider further from the wall, so their edges are soft and they spread slightly as a flame's do. Facing is worked out from the exact heights, so only the turned-away surface itself darkens. `ReachAt` does the same.
- 1.0.41
  - Added `CharacterShadow`: put it just before a character in the sprites with the character's `ImagePath`, `Viewport`, X, Y, ScaleX and ScaleY. `Contact` (0 to 1) with `ContactWidth`/`ContactHeight` (picture pixels) is the oval under the feet; `Casts` is a list of `ShadowCast(Direction, Length, Opacity)`: direction in degrees on screen (0 east, 90 south) away from what lights them, length as a share of the character's height, darkness at the feet. `FeetRow` (null is the bottom row), `Color`, `Softness` (blur in screen pixels) and `TipFade` (how dark the tip is next to the feet). `GroundRow` hides it behind map art after a `SceneDepth`: a shadow lies flat, so each pixel is judged by the ground it lies on at the character's height (Shaders\ShadowOcclusion.hlsl), and it still shows on the ground in front of them. `Opacity` fades all of it. Only `GameCanvasView` draws it (it needs the character's bitmap); `SceneDrawing.Draw` skips it.
  - Added `PointLight.ReachAt(shownAt, height)`: how much of the light reaches a point of the art, 0 to 1, worked out on the CPU as the shader does (falloff, cone and, with heights, whatever stands in the way). No brightness, flicker or colour.

- 1.0.40
  - Added `PointLight`: a light drawn from code. `GroundX`/`GroundY` (the spot on the ground it stands over, map pixels from the art's top left), `Elevation` (units of height above that ground), `Radius` (map pixels), `Color`, `Intensity`, `Softness`, `Flicker`, `FlickerSpeed`, `Seed`, `ConeWidth`/`ConeDirection` (degrees, 360 all round; 0 east, 90 south), `CastsShadows`, `Heights` and `RowsPerUnit` (the same as a `SceneDepth`'s). X/Y and ScaleX/ScaleY place the art it lights, like `Water`. The canvas draws every `PointLight` into the `LightMap`'s light and adds `Glow` of it where it sits in the list; with no light map it's added onto the scene. `SceneDrawing.Draw` draws it too.
  - With heights, every pixel and the light are placed in the world (row plus height times RowsPerUnit), the reach is measured in 3D, and the line to the light is walked on screen: wherever the art stands higher than the line, the pixel is in shadow (Shaders\PointLight.hlsl).

- 1.0.39
  - Added `SceneDrawing.Draw(sprite, sender, scene, seconds)`: draws a `Water`, `Waterfall` (honouring its `Clip`), `WaterSpray`, `Fog`, `Smoke` or `Lightning` onto any `CanvasRenderTarget` over what is already on it, at a time on the canvas clock, and returns false for anything else (images are drawn by the caller). `GameCanvasView` draws those pictures through it too, so an off-screen picture matches the canvas. Place the sprites (X, Y, scale) for the target before drawing, as on the canvas.

- 1.0.38
  - Added `WaterRegion.Outline` (optional, the last parameter): the region's corners in order round its edge, in map pixels from the water's top left like `Bounds`, which should be the box round them. Only field texels whose middle is inside the shape are water, so the sloping shore, the flow and everything else follow its edge. None, or fewer than three corners, is the whole of `Bounds` as before.
  - Added `PictureBox.Clip` (optional): a shape the picture only shows inside, its corners in the picture's own pixels from its top left, scaled and placed with it. A `Waterfall` and any `Distortion` (`HeatHaze`, `Shockwave`) honour it: the canvas keeps the scene from before, lets the sprite draw, and puts the scene from before back outside the shape. A waterfall still falls from the top of its box; the shape cuts where it shows. None draws as before.
  - The demo app has tick boxes for shapes: Terrain Water (the river cut off on a slant, with or without heights), Waterfall (the sheet clipped by a slanted cut) and Distortions (the heat haze as a diamond).

- 1.0.37
  - Added `SceneHeights`: the ground's height under every pixel of a picture, in the regions' units. `SceneHeights.LoadAsync(path)` reads a heights file: a PNG the same size as the picture and lined up with it, holding a 16-bit height for every pixel. The 16 bits are split across two channels, the high byte in red and the low byte in green (height value = R * 256 + G, the same encoding as the prop data), because some image loaders quietly cut a 16-bit grey PNG down to 8 bits while red and green always come through exactly. `Zero` (32768) is height 0 and `StepsPerUnit` (2048) steps make one unit, so heights run from about -16 to 16 units in steps of 1/2048. Blue is 255 where there is a height and 0 where there isn't. It reads the numbers as they are (no colour management). `new SceneHeights(width, height, values)` makes one from numbers (NaN for none).
  - Added `Water.Heights` (optional). Inside a region, every pixel with a height is the floor there in place of the region's `Floor`, `Bank` and `Shore`, so the water fills the real terrain. The regions still say where water can be: a pixel outside every region is never water, however low, so draw regions around a basin with care (a rectangle that also covers lower ground next to it floods that too). Pixels without a height, and water without heights, use the regions' floors as before. `DepthAt` and `FlowAt` read the heights pixel for pixel, the shader reads them at full resolution for a sharp shore, the wet band and shoreline ripples follow the real slopes, and the real waves and ripples use them per field texel.
  - `Shaders\Water.hlsl` takes a fifth input, the heights laid over the scene.
  - Added `SceneDepth`, a sprite that says who is in front for pre-rendered map art. Give it the art's `Heights` (a `SceneHeights`), `RowsPerUnit` (how many map rows one unit of height lifts a surface up the screen; exact for art rendered with an orthographic camera) and the art's `X`, `Y`, `ScaleX` and `ScaleY`. Each pixel of the art stands on the ground at its row plus its height times `RowsPerUnit`. `GroundRowAt(x, y)` gives that for a point of the art. Pixels with no height never hide anything.
  - Added `PictureBox.GroundRow`: where a picture stands on the ground, a map row from the top of the art (for a character, their feet's row plus the height of the surface they stand on times `RowsPerUnit`). After a `SceneDepth` in the `Sprites`, a picture with a ground row is hidden wherever the art over it stands nearer the camera (a bigger row); ties go to the picture, softened across one row. Null (the default) draws as before. Sort pictures among themselves by their ground rows, so someone on a bridge deck is drawn after the bridge and someone under it before.
  - New shader `Shaders\Occlusion.hlsl` (built by `build_shaders.bat` into `Occlusion.bin`).
  - The demo app has a Walk Behind tab (someone walking round a rendered rock with no hand-cut layer, a tick box to compare with the old Parallax layer, and a level slider) and a Terrain Water tab: a gorge from a pre-rendered island with its heights, a level slider, Drain and Fill, and a tick box to turn the heights off.

- 1.0.36
  - Added held water: `PictureBox.HeldWaterPath`, `HeldWaterLevel`, `HeldWaterStyle` and `HeldWaterDeep`. The water image is the same size as the picture and lined up with it: water shows at a pixel when the water's height is above its red and no higher than its green (in the picture's pixels, 0 to 255), with blue set where water can show at all. An art pipeline can make it from a 3D model by following each pixel's view ray, so the rim covers the water and the floor and back wall sit under it at every level. A level at or below 0 holds none.
  - Under held water the picture is tinted like the floor under a `Water` in the same `WaterStyle` (null is a clear river): clear and bright in the shallows, falling away into the style's deep colour over `HeldWaterDeep` pixels (default 40). The surface's light and slow drifting glints go on top, with a thin line of light where the water meets the far wall.
  - New shader `Shaders\HeldWater.hlsl` (built by `build_shaders.bat` into `HeldWater.bin`, embedded like the others).
  - The water demo has a trough on the bank with a fill slider and a button that fills or empties it over two seconds, in the style picked for the river.
- 1.0.35
  - The bright, clear shallows reach across all the shallow water again instead of only `ShallowWidth` from the waterline. `ShallowWidth` now limits only the shoreline ripples.
  - The shallows' brightening is feathered twice as wide, centred where it used to fade, so it melts into the water.
  - Added `Water.FlowAt(x, y)`: which way and how fast the water runs at a point (map pixels a second), the same current the swell and splashes drift with. Zero where it's dry or still. Use it to push swimmers downstream.
  - Added `PictureBox.Waterline`, `WaterlineSide`, `WaterlineSoftness`, `WaterlineWidth` and `WaterlineCurve`: a picture cut where it meets the water (in its own pixels from the top of its viewport, faded over the softness). Across the middle `WaterlineWidth` the line curves like the front of the ring the water makes around a body, `WaterlineCurve` higher at the sides. `Above` shows only what's over the surface, for someone wading or swimming; `Below` only what's under it, for a copy put before the `Water` so the water tints and bends it like the floor.
  - Added `Water.SetContact(key, x, y, width)` and `RemoveContact(key)`: something standing or moving in the water. The surface rises against it in a thin wavering rim of light, and small rings leave it from its waterline: a few gentle ones while it stands, stronger and more often while it moves, left behind so they trail like a wake. They stay close to the body. Up to 4 at once; one not updated for half a second goes by itself. `Water.ContactSquash` is how flat the ring is (cut a picture with `WaterlineCurve = width * ContactSquash / 2` to meet it).
  - The water demo's wader is a real 48 x 96 character walking across the river, sinking deeper as the river does, ringed by the water instead of splashing at every step.
  - `WaterRegion` has an optional `Rough` (0 to 1): rapids. Standing waves stay put over the rocks while the water runs through them (they bend the floor and catch the light, broken into short humps, never pale stripes), and round lumps of churned water are carried downstream. `WaterStyle.RoughColor` and `RoughStrength` set how pale churned water gets.
  - Added `Waterfall`, drawn from code over the rock wall before it in `Sprites`: a glassy lip where it curls over, the wet rock seen through the sheet and bent by it, streaks of light that speed up and lengthen as the water falls, ragged wavering sides, thin places that break up toward the bottom, and a foot that fades into the water below. `Speed`, `Lip`, `Foot`, `SheetColor`, `StreakColor`, and `Strength` (0 dry to 1 a torrent, for sluice gates).
  - `Waterfall.Mist` is spray billowing up off the foot: a looping `Smoke` rising from all along it (`MistSpread` times the falls' width, moved by `MistOffsetY`). Put it in `Sprites` over the characters. Its defaults are a faint white veil of many slow puffs.
  - `Smoke.SourceWidth`: a plume's puffs start anywhere along a line that wide instead of from one point (a waterfall's spray, steam off a hot spring, a burning hedge). `Smoke` now honours `Opacity`.
  - `Waterfall.Strength` is how much water comes over, not how see-through it is: a full falls is one sheet, less splits it into solid ribbons pouring over the low points of the edge, narrowing as they fall. The river runs into the falls over `Approach` map pixels (smoother and faster near the edge), and a bright line where it rolls over feathers up into the river and down the falls (`LipBrightness`).
  - Real waves: every `Water` can simulate its surface as a grid of heights (2 map pixels apart, 60 steps a second). Waves travel, cross each other, bounce off nothing (shores soak them up) and small choppy ripples die faster than long waves. It only runs while something is moving. The waves' slope bends the floor and catches the light, and a hollow in the water reads darker.
  - `Water.SetChop(key, x, y, width, strength)` / `RemoveChop`: water pouring in (a falls landing) keeps shoving the surface, so it heaves in real waves that calm close by. `Waterfall.ChopInto` does it for the water below.
  - `Water.Push(x, y, radius, depth, seconds)`: something falling in presses a bowl into the water, then the hollow collapses and real waves come out of it. `Water.RealSplashes` makes `Splash` do this instead of drawing rings (drops still fly); off by default.
  - New demo page, Waterfall: a river on high ground runs through rapids, over a rock wall and into a pool, with sliders for the rapids, the falls and the mist.
- 1.0.34
  - `WaterRegion` has an optional `Body`: the body of water it belongs to. Regions with the same body share one level and one wet line, and fill and drain together; regions without one use `Water.Level` as before.
  - Added `Water.SetLevel(body, level)`, `LevelOf(body)`, `WetLevelOf(body)` and `ClearLevels()`. A body never given a level uses `Level`. Where two bodies at different levels meet, the surface steps over a few pixels.
  - `DepthAt` and the shader read each pixel's level from its body. The shader takes a third input for this (each pixel's surface and wet line), rebuilt only while a level or a wet line is changing.
  - The water demo's river (three regions) and lake are separate bodies, each with its own level slider, Drain and Fill.
- 1.0.33
  - Added `Water.Splash(x, y, size)`: rings spreading out from a point on the water, in map pixels. Size 0.3 is a footstep, 1 something dropped in, 2 a boulder. The rings tilt the surface like the swell does, so they bend the floor under them and shade it lighter and darker, with uneven, broken crests; they fade as they spread and drift with the current. From 0.7 up a splash also churns the water briefly where it went in and throws up drops. Up to 8 splashes show at once, a new one replaces the oldest. Nothing happens where it's dry, and it returns whether it splashed.
  - Added `Water.Spray`, a `WaterSpray` that draws the drops splashes throw up. Put it in `Sprites` over the characters, so drops show in the air and where they land on the bank. It follows the water's place on the canvas.
  - Added `Water.DepthAt(x, y)`: how deep the water is at a point (map pixels), 0 or less where it's dry. Use it to splash a character's steps only while they're in the water.
  - The water demo page splashes where the water is clicked, drops a stone in the lake and has someone wade across the river.
- 1.0.32
  - Added `Water`, a `PictureBox` that draws water instead of a picture, over everything before it in `Sprites`. Put it after the floor it covers (an underlayment picture, underwater props) and before the ground with the hole the water shows through. `X` and `Y` are its top left corner on the canvas, `Width` and `Height` its size in map pixels, and `ScaleX` and `ScaleY` how big a map pixel is on the canvas.
  - The water is made of `Regions`, each a `WaterRegion(Bounds, Floor, Bank, Flow, Shore)`: a rectangle in map pixels, the height of its floor in the middle, the height of the floor at its edge, which way and how fast it runs (map pixels a second, zero is still), and how wide its sloping shore is (map pixels). The floor slopes from `Bank` down to `Floor` across the shore, and neighbouring regions blend into each other, so a river can be drawn as a few rectangles.
  - `Level` is the height of the water's surface. Wherever it's above the floor there's water, as deep as the difference, so raising or lowering it fills or drains the water and the waterline moves across the sloping shore. Change it a little every update to let the player watch the water go down. Ground the water has just left stays wet, darkened by the style's `WetDarkness`, and dries from the top down at `DryRate` (heights a second). `DryOut()` dries it all at once, for a map just loaded.
  - `Style` is a `WaterStyle` that sets the look: the floor tinted by `Tint`, brighter along the shore (`ShoreBrightness`, within `ShallowWidth` map pixels of the waterline, wandering along the bank so it never makes a straight band), a band with more contrast before the drop (`BandStart`, `BandEnd`, `BandContrast`, `BandTint`), then falling away into `DeepColor` (`DeepStart`, `DeepEnd`, with `Murk` hiding the floor even in the shallows). The swell (`WaveSize`) bends the floor by up to `Wobble` map pixels, and glints (`GlintColor`, `GlintSize`, `GlintStretch`) and a faint `SurfaceColor` are added on top. Depths are measured against `DeepDepth`. Presets: `Sea` (the default), `ClearRiver`, `CavePool`, `Swamp` and `Dam`, all listed in `WaterStyle.Presets`.
  - Rivers carry their swell and glints downstream at their flow. Glints always lie across the screen, whichever way the water runs, and fast water (over `RapidsSpeed`) is only choppier, never white.
  - Optional shoreline ripples (`ShowRipples`, on by default, strength `RippleStrength` in the style): a web of light on the floor of the shallows along the shore, fading out into the water. They stay on the water and follow the shore as the level changes.
  - The water is drawn by one pixel shader, `Shaders\Water.hlsl`, compiled by `Shaders\build_shaders.bat` into `Water.bin`, which the library embeds. The regions are turned into a small field of floor heights and flow (one texel per 4 map pixels) when they change, so nothing has to be loaded.
  - The demo app has a Water tab: a river running down a short fast stretch into a still lake, with a style picker, a level slider, Drain and Fill buttons that move the level over a chosen number of seconds, a Shoreline ripples tick box and a tick box to hide the ground.
- 1.0.31
  - Added `PictureBox.MaskPath` and `PictureBox.MaskViewport`. The mask's brightness becomes the picture's alpha. It's applied to the cropped frame before colour effects, tint, scale and rotation, so it lines up with the picture's own pixels and moves with it.
  - `MaskViewport` is in the mask's own size and is stretched over the picture's viewport; any part of it outside the mask image is hidden. With no `MaskViewport` the whole mask is stretched over the picture.
  - Masks load and unload with their sprites through the same bitmap cache as `ImagePath`, so many sprites can share one mask. It works with every blend mode, and with lights.
- 1.0.30
  - Added `Fog`, a `PictureBox` that draws fog instead of a picture, over everything before it in `Sprites`. It covers `X`, `Y`, `Width`, `Height` (the whole canvas when they are `0`), and an area's edges fade out over `Feather` pixels. `Color`, `Density` (`0` to `1`), `Scale` (how big the wisps are, in pixels), `WindX` and `WindY` (pixels a second), `Patchiness` (`0` is an even blanket, `1` is banks with clear air between) and `Intensity` (for fading it in and out). It moves by itself with the canvas clock; set `ScrollX` and `ScrollY` to the camera's position so it stays put in the world.
  - The noise it's made from is one 256-pixel picture that tiles, made once per device, so nothing needs to be loaded and a big fog costs no more than a small one.
  - The demo app is split into tabs by topic: Image Effects is only the picture's own settings (position, scale, rotation, colour, blend and tint), and Distortions (shockwave and heat haze), Smoke, and Weather & Fog each have their own tab and canvas.
  - The demo app's Weather & Fog tab has a Fog section: fade on and off, density, wisp size, wind, patchiness, a camera scroll and a colour picker. Ticking Only an Area keeps the fog to a box set by the Area X, Area Y, Area Width and Area Height sliders, with its edges fading over Feather pixels.
  - The demo app's Day & Night tab has a Fog tick box that puts fog under the darkness, to show lamps lighting fog at night.
- 1.0.29
  - Added `LightMap`, a `PictureBox` that darkens the scene instead of drawing a picture. Everything before it in `Sprites` is multiplied by `Ambient` plus every light added together, so the scene is only as dark as the lights leave it. White `Ambient` is no darkness at all.
  - Added `PictureBox.IsLight`. With a `LightMap` in `Sprites`, a light lifts the darkness wherever its picture reaches (a soft white circle tinted with `TintColor` makes a good lamp), and only `Glow` (`0` to `1`, default `0.2`) of it is added over the scene where it sits in the list. With no `LightMap`, a light is drawn like any picture, with its own `BlendMode`.
  - The demo app has a Day & Night tab: a time-of-day slider and running clock, three flickering lamps with reach, brightness, glow and colour, and a Light Map tick box to compare with lamps added the old way.
- 1.0.28
  - `Smoke` follows its `Color` far more closely: white smoke is white instead of light grey. The shading under each puff is gentler (the top of a puff is exactly `Color`, the bottom 14% darker), and the middles of the puffs are more solid, so less of what's behind shows through. The edges stay soft.
  - Fixed `Smoke` turning dark as it faded out, to black at the very end. Its colour was being multiplied by how see-through it was twice; now it keeps its colour and only gets more see-through.
  - The demo app has a Smoke section: a button that puffs a new burst each time, a Plume tick box that keeps one rising, and sliders and a colour picker for every property. Moving a slider changes the smoke as it plays.
- 1.0.27
  - Added `Smoke`, a `PictureBox` that draws a cloud of smoke instead of a picture. It's drawn over everything before it in `Sprites` with a normal blend, so where it's thick it hides what's behind it.
  - It's made of `Puffs` soft puffs, each `PuffSize` pixels across when grown. The puff shapes are made from noise once per device (four of them, lumpy-edged and lighter on top), so nothing needs to be loaded. Each puff is drawn twice, two different shapes turning opposite ways, so it churns as it moves. `Churn` (`0` to `1`) is how much they turn.
  - It plays one of two ways:
    - A burst (`Looping` off, the default): every puff pops out of `X`, `Y` over the first moments, rolls outward up to `Radius` pixels and slows, grows, stays thick for `Hold` (`0` to `1`) of its life, then thins and drifts apart into wisps. It's gone once `Age` reaches `Duration`.
    - A plume (`Looping` on): puffs keep rising from `X`, `Y` one after another, widening as they climb and fading out, forever. `Duration` is one puff's life.
  - `Rise` is how far a puff climbs over its life and `Drift` how far it moves sideways (wind; negative is left), both in pixels. `Squash` (`0` to `1`) spreads it flatter up and down than across, so a burst sits on the ground in a 3/4 view (`1` is round). `Density` (`0` to `1`) is how thick it is, and `Color` tints it.
  - Everything comes from `Age` (seconds since it started) and `Seed`, so there is no state to update or store: move `Age` along each update to play it, or set it to any time to scrub it. The same `Age` and `Seed` always draw the same cloud, in every run. Puffs are drawn back to front with a Win2D sprite batch (at most 400 puffs).
- 1.0.26
  - Added `ScreenTransition`, a `PictureBox` that redraws everything before it in `Sprites` as a transition, so put it last. It starts from `X`, `Y` (in screen pixels), and `Progress` runs it from `0` (the screen as it is) to `1` (fully black). Move `Progress` along once an update. The scene under it keeps drawing, so anything still moving keeps moving inside the transition.
  - `Style` (`TransitionStyle`) picks how the screen goes:
    - `Shatter`: glass cracks run out from the point, then the screen breaks into shards that spin, fly out and fall away.
    - `SunFlare`: a bright yellow lens flare blooms at the point, with a sideways streak, rays and lens ghosts, then the screen zooms into it and burns out.
    - `Swirl`: the screen twists around the point, more strongly near the middle, and is drawn into it.
    - `Mosaic`: big square pixels spread out from the point and grow.
    - `ZoomBlur`: the screen rushes into the point in a radial blur.
    - `Slash`: a bright cut flashes through the point, then the two halves slide apart.
    - `InkBleed`: black ink spreads from the point with a wobbling edge, throwing drops ahead of it.
    - `Fade`: a plain fade to black.
  - `TintColor` and `TintStrength` colour the screen before it breaks up: the picture's brightness in the tint colour, mixed in by the strength (`TintBlendMode` isn't used). Raise the strength over the first few updates to turn an ambush red.
  - The same `Seed` always breaks the screen the same way. The shards, the slash's angle and the ink's shape all come from it.
  - The demo app doesn't have a transitions section yet.
- 1.0.25
  - Added `EffekseerEffect.Source`. An effect with a `Source` plays nothing of its own: it draws the `Source`'s playing effect again, where it sits in the sprites list. `X`, `Y`, `ReferenceHeight`, `Mirror`, `ScreenParts`, `HiddenParts` and `ShownParts` are its own. The file, `Play`, `Stop`, speed, turn and looping are the `Source`'s. It draws nothing until the `Source` has started, and it stops when the `Source` leaves the canvas.
  - Added `EffekseerEffect.ShownParts`: the only parts drawn, by number, or `null` (the default) for all of them. Hidden parts stay hidden either way.
  - Together they split one effect without playing it twice, so random particles stay the same in both halves: give the main effect the floor parts in `HiddenParts`, and put an effect with it as `Source` and the floor parts as `ShownParts` earlier in the sprites, under the characters.
- 1.0.24
  - Added `EffekseerPart.Read(path)`, which lists the parts an `.efkefc` draws in order: each one's number, kind (`EffekseerPartKind`: sprite, ribbon, ring, model or track), texture, size in the effect's own units (a ring's outer edge across), how many it spawns, and whether `ScreenParts` treats it as a screen part. It only reads the file, so nothing needs to be drawing.
  - Added `EffekseerEffect.HiddenParts`: the numbers of parts to leave out of the drawing. Packs sometimes have one burst or flash far bigger than the rest of an effect, and hiding it keeps the rest. Numbers the effect doesn't have are ignored. Give it a new list to change it rather than changing the list in place, because the draw thread reads it.
  - `EffekseerEffect.PartCount` says how many parts an effect has, once it has loaded.
- 1.0.23
  - Added `EffekseerEffect.ScreenParts` (`EffekseerScreenParts`). Many packs dim the screen behind an effect with a huge plain sprite, or flash the whole screen. Those parts grow and shrink with the effect, so a small effect turned them into a box around it. `AsMade` (the default) draws them as before, `Hidden` leaves them out, and `FullScreen` draws them across the whole canvas whatever the effect's size, turn or position.
  - A screen part is a sprite whose size reaches 100 or more; ordinary parts stay well under that. `EffekseerEffect.ScreenPartCount` says how many an effect has, once it has loaded.
  - To draw an effect smaller or bigger, prefer `ReferenceHeight` to `Scale`. `ReferenceHeight` sizes the whole picture at once. `Scale` only reaches the parts set to follow their parent's size, and packs often leave sparkles and trails free of it, so those stay full size.
- 1.0.22
  - Fixed `EffekseerEffect` drawing every effect upside down: its projection flipped the picture top to bottom. Effects now come out the way up they were made.
  - `RotateZ` turns an effect clockwise on the screen, the same way `PictureBox.Rotate` turns a picture.
- 1.0.21
  - Added `EffekseerEffect`, a `PictureBox` that plays an Effekseer effect (`.efkefc`) centred on `X`, `Y`. An `.efkefc` is a recipe rather than a picture: it describes how particles spawn, move and change colour, and its textures, models and materials sit in folders next to it (`Texture`, `Model`, `Materials`). Keep a pack's folders as they come.
  - `EffectPath` is the file (a full path, or one relative to the app). `Play()` starts it from the beginning (again if it's already playing) and `Stop()` ends it. `Loop` restarts it each time it ends, and `Paused` holds it on its current frame.
  - `Scale` (`1` is the effect's own size), `Speed` (`1` is normal), `RotateZ` (turns it flat on the screen), `RotateX` and `RotateY` (tilt its 3D parts) and `Mirror` (flips it left to right, for the other side of a battle) change how it plays. `ReferenceHeight` is the screen height the effect is sized for (an effect grows with the screen's height); at `0` it uses the canvas height.
  - Status is read-only and written by the draw thread without change notifications, so read it on a timer: `IsPlaying`, `Frame` (frames played, at 60 a second), `Length` (its longest run in frames) and `Error` (why the file couldn't be loaded, or `null`).
  - Each part of an effect keeps the blend mode its artist chose (alpha, add, subtract, multiply), and effects that bend the scene (heat haze, shockwaves) bend what was drawn before them. The sprite's own `BlendMode`, `Opacity` and image-effect properties are not used.
  - Effekseer doesn't play sound. Packs ship their sounds as separate files (usually `.ogg` in an `SFX` folder), so play them yourself alongside the effect.
  - It's drawn by Effekseer 1.80 (MIT licence) through Direct3D 11 on Win2D's own device. The native half, `EffekseerBridge.dll`, ships in the package under `runtimes\win-x64\native` and is copied next to the app. It's built with the static C runtime, so it needs nothing beyond Windows. `Native\build_effekseer.bat` downloads and builds Effekseer, and `Native\build_bridge.bat` rebuilds the DLL.
  - The demo app has an Animations tab for testing effects: it lists every `.efkefc` in a folder and its subfolders, plays the one you click over a backdrop and a target, and has controls for every property above.
- 1.0.20
  - Added `Lightning`, a `PictureBox` that draws a bolt instead of a picture. It runs from `X`, `Y` to `X + ToX`, `Y + ToY`, and its light is added onto everything before it in `Sprites` (an additive blend, so it reads as light rather than paint).
  - The shape is a straight line split in half 6 times, each new midpoint pushed sideways by a random amount that halves at every split. `Jaggedness` is the first push as a share of the bolt's length (`0` is a straight line, about `0.2` looks natural). `Branches` (`0` to `1`) is the chance of a thinner, dimmer fork at each place one can split off; forks can fork once more.
  - It's drawn three times: a wide halo and a tighter glow in `Color` (both blurred with a Win2D `GaussianBlurEffect`), then a white-hot core `Thickness` pixels wide. `Glow` is how far the glow spreads, in pixels.
  - `GroundFlash` is the radius of a soft glow where the bolt lands (`0` for none). `SceneFlash` (`0` to `1`) lights up the whole scene a little, for the first frames of a strike.
  - `Intensity` fades all of it (`0` draws nothing, a little over `1` is a bright flash). The same `Seed` always draws the same bolt.
- 1.0.19
  - Added `Weather`, a `PictureBox` that draws falling particles instead of a picture. Put it in `Sprites` after whatever it should fall over. `Kind` is `Rain` (fast streaks angled by the wind, with splashes), `Snow` (swaying flakes) or `Ash` (slow tumbling flakes, with `Embers` the share of particles that glow in `EmberColor` and rise).
  - `Amount` is particles per 100 x 100 pixels and `Intensity` (`0` to `1`) how much of it is falling; fade `Intensity` to bring the weather in and out a few particles at a time. `Speed`, `Wind` (pixels a second sideways), `Size` and `Color` (its alpha is how see-through the particles are) change the look. `Overcast` (`0` to `1`) darkens the sky under it in `OvercastColor`.
  - `Width` and `Height` of `0` cover the whole canvas. Set `ScrollX` and `ScrollY` to the camera's position so the weather stays put in the world as the view moves.
  - Every particle's place is worked out from the canvas' running time, so there is no per-particle state to update or store (at most 6000 are drawn).
  - The demo app has a Weather section (kind, fade on and off, amount, speed, wind, size, overcast, splashes, embers and a camera scroll).
- 1.0.18
  - Added `Distortion`, a `PictureBox` that bends the scene instead of drawing a picture. When `GameCanvasView` reaches one in `Sprites`, it redraws the distortion's area from everything drawn so far through a Win2D `DisplacementMapEffect`. Pictures before it in the list are bent and pictures after it are drawn sharp on top, so the list order (Z order) decides what it distorts. `Strength` is how many pixels the strongest part pulls the picture; at `0` it is skipped.
  - Added `Shockwave`: a ring around `X`, `Y` with a `Radius`, a `Thickness` and an optional `Glow` (a light edge, `0` to `1`). Grow the radius and lower the strength every update for a blast that spreads out and fades.
  - Added `HeatHaze`: an area (`X`, `Y` top left, `Width`, `Height`) of shimmering air that moves on its own using the canvas' running time. `Scale` is the ripple size, `Speed` how fast it rises in pixels a second, and `Feather` how far in from the edges it reaches full strength.
  - The scene's edges are stretched outward under a distortion, so a wave at the edge of the screen doesn't pull in emptiness.
  - The demo app has Shockwave (fire button, position, strength, thickness, radius, glow, duration) and Heat Haze (strength, ripple size, rise speed, size) sections. The haze sits under the test picture and the shockwave over it, to show the list order at work.
- 1.0.17
  - Added `TintColor`, `TintStrength` and `TintBlendMode` to `PictureBox`. `GameCanvasView` masks a flat color with the picture's own alpha, optionally blends it with the picture using `TintBlendMode` (cut back to the picture's pixels afterwards), then mixes the result with the original by `TintStrength`. It runs on the cropped frame before scale and rotation, so the tint lines up with the pixels exactly.
  - With no `TintBlendMode` the color is laid flat over the picture (a solid silhouette at full strength). With a blend mode such as `Multiply`, `Overlay` or `SoftLight` the picture keeps its shading under the color.
  - The alpha of `TintColor` is ignored; `TintStrength` controls how much of the tint shows. A strength of `0` (the default) skips the tint entirely.
  - The demo app has a Tint section (strength, fade in/out, color picker, tint blend mode) for trying it out.
- 1.0.16
  - Added a bindable `ImageDpi` property to `GameCanvasView`. Unset (`0`) keeps the old behavior and honors each file's DPI; setting it (e.g. `96`) loads every image at that DPI. Fixes pixel art saved at 72 DPI (Photoshop's default) being drawn 1.33x too big and shimmering as it scrolls, because it was scaled by a fraction instead of a whole number.
  - Changing `ImageDpi` at runtime reloads the images that were already loaded.
- 1.0.15
  - `GameCanvasView` seeds its draw accumulator with the `ClearColor` + anchor so blend-mode sprites composite against the background scene (and each other) rather than transparency. Fixes blend modes appearing to "do nothing" when there is no opaque sprite behind the blended sprite.
  - Added bindable `SelectionRect`/`SelectionColor`/`SelectionThickness` properties to `GameCanvasView` that draw a selection border on top of the rendered sprites (off by default).
- 1.0.14
  - Added a bindable `ClearColor` property (default `Black`) to `GameCanvasView` for choosing the canvas background color.
  - Added bindable `AnchorRect`/`AnchorColor` properties to `GameCanvasView` that render a reference rectangle behind the sprites (transparent/off by default).
- 1.0.13
  - `GameCanvasView` now guards sprite-bitmap loading in its collection-changed handler with `ReadyToDraw` (and a try/catch), deferring the load to `CreateResources` when the Win2D device isn't available yet. This fixes the `ArgumentException`/"no CanvasDevice associated" crash when the bound `Sprites` collection is populated before the canvas has initialized.
- 1.0.12
  - `GameCanvasView` now iterates a snapshot of the `Sprites` collection in its draw loop, preventing "Collection was modified; enumeration operation may not execute" errors (and the associated flicker) when the bound collection is updated from the UI thread.
  - Added a bindable `ShowFps` property (default `false`) to `GameCanvasView` that controls whether the FPS counter is drawn on the canvas.
- 1.0.11
  - Fixed packaging so `MercuryLibrary.pri` (the compiled XAML/XBF resources) is included in the NuGet package next to `MercuryLibrary.dll`.
  - Resolves `Microsoft.UI.Xaml.Markup.XamlParseException` thrown from `GameCanvasView.InitializeComponent()` when the library was consumed as a NuGet package instead of a project reference.
- 1.0.10
  - Added `ImageComponents.PictureBox` image-effect properties: `ScaleX`, `ScaleY`, `Rotate`, `Hue`, `Saturation`, `Contrast`, and `Brightness`.
  - Percentage-style values use decimals (`1.0` = 100%); neutral color values default to `0`.
  - Updated `CanvasComponents.GameCanvasView` to render each sprite through a Win2D effect chain (crop → hue → saturation → contrast → exposure → scale/rotate → opacity) on both the blended and non-blended draw paths.
- 1.0.9
  - Introduced `Enumerations.BlendMode` with `[BlendModeAttribute]` mapping to Win2D `BlendEffectMode`.
  - Added `EnumExtensions.GetAttribute<T>` to fetch attributes from enum values.
  - Updated `ImageComponents.PictureBox.BlendMode` type from `BlendEffectMode?` to `BlendMode?`.
  - Updated `CanvasComponents.GameCanvasView` to resolve and apply blend effects using the new system.

### Installation

Add the `MercuryLibrary` project to your solution and reference it, or install the NuGet package:

```bash
dotnet add package MercuryLibrary --version 1.0.26
```

### Usage

#### XAML

Include the namespace in your XAML file:

```xml
xmlns:mercury="using:MercuryLibrary.CanvasComponents"
```

Then add the `GameCanvasView`. You can bind the `Sprites` collection and the `UpdateCallback`:

```xml

<mercury:GameCanvasView x:Name="GameCanvas"
                        UpdateRate="16.66666667"
                        Sprites="{x:Bind ViewModel.MySprites, Mode=OneWay}"
                        UpdateCallback="{x:Bind ViewModel.UpdateHandler, Mode=OneWay}"/>
```

Pixel art should usually set `ImageDpi="96"` so every image is drawn at its pixel size, whatever DPI the file was saved with:

```xml
<mercury:GameCanvasView ImageDpi="96"
                        Sprites="{x:Bind ViewModel.MySprites, Mode=OneWay}" />
```

#### C# (MVVM Update Loop)

In your ViewModel, define a property that returns the update handler method, and the handler method itself:

```csharp
using Microsoft.Graphics.Canvas.UI.Xaml;

public Action<ICanvasAnimatedControl, CanvasAnimatedUpdateEventArgs> UpdateHandler => OnUpdate;

public void OnUpdate(ICanvasAnimatedControl sender, CanvasAnimatedUpdateEventArgs args)
{
    // Update your logic here
    foreach (var sprite in MySprites)
    {
        sprite.X += 1;
    }
}
```

#### C# (Direct Collection Access)

Alternatively, you can populate the `Sprites` collection directly in C#:

```csharp
using MercuryLibrary.Enumerations;
using MercuryLibrary.ImageComponents;
using Windows.Foundation;
using System.Collections.ObjectModel;

// ...

GameCanvas.Sprites = new ObservableCollection<PictureBox>
{
    new PictureBox { ImagePath = "Graphics/under.png", X = 100, Y = 100, Z = 0 },
    new PictureBox { ImagePath = "Graphics/moving.png", X = 200, Y = 200, Z = 1, Viewport = new Rect(48, 0, 48, 48) },
    new PictureBox { ImagePath = "Graphics/over.png", X = 300, Y = 300, Z = 2, BlendMode = BlendMode.LinearDodge }
};
```

#### Color Tint

Tint a sprite by giving it a color and a strength. The tint only covers the sprite's own pixels:

```csharp
using MercuryLibrary.Enumerations;
using Windows.UI;

// poisoned: green, keeping the sprite's shading
sprite.TintColor = Color.FromArgb(255, 60, 200, 80);
sprite.TintBlendMode = BlendMode.Multiply;
sprite.TintStrength = 0.6f;

// hit: a flat red silhouette
sprite.TintColor = Color.FromArgb(255, 255, 40, 40);
sprite.TintBlendMode = null;
sprite.TintStrength = 1.0f;
```

To fade a tint in or out, change `TintStrength` a little every update (for example from `0` to `1` over 30 updates). Set it back to `0` to remove the tint.

#### Masks

Cut a picture with a greyscale image: white shows it, black or transparent hides it. Here a 1008x1008 foam animation is tiled in 504-pixel pieces, and each piece takes its own part of one map-sized mask:

```csharp
var foam = new PictureBox
{
    ImagePath = "Graphics/Foam_0.png",
    X = 504, Y = 0,
    Viewport = new Rect(0, 0, 504, 504),
    BlendMode = BlendMode.LinearDodge,
    MaskPath = "Graphics/Masks/map7_Foam.png",
    MaskViewport = new Rect(504, 0, 504, 504)
};
```

Leave `MaskViewport` empty to stretch the whole mask over the picture. Set `MaskPath` back to `null` to remove the mask.

#### Distortions

A distortion bends everything before it in `Sprites`. Put it after the pictures it should bend:

```csharp
// lava: the ground shimmers, the characters standing over it stay sharp
var lava = new HeatHaze { X = 96, Y = 240, Width = 192, Height = 144, Strength = 3, Scale = 32, Speed = 40 };
Sprites.Add(ground);
Sprites.Add(lava);
Sprites.Add(character);

// a blast: everything under it bends, grow it and weaken it every update
var wave = new Shockwave { X = 400, Y = 300, Thickness = 32, Glow = 0.2f };
Sprites.Add(wave);

// each update, with progress going from 0 to 1
wave.Radius = 300 * progress;
wave.Strength = 16 * (1 - progress);
```

#### Weather

```csharp
// a storm over the whole canvas, blown to the right, over everything before it in Sprites
var rain = new Weather { Kind = WeatherKind.Rain, Amount = 10, Wind = 120, Overcast = 0.4f, Intensity = 0 };
Sprites.Add(rain);

// each update: fade it in, and keep it in the world as the camera moves
rain.Intensity = Math.Min(1, rain.Intensity + 0.01f);
rain.ScrollX = (float) camera.X;
rain.ScrollY = (float) camera.Y;
```

#### Light Map

```csharp
// night over the map and everyone on it; lamps anywhere in Sprites push it back
var night = new LightMap { Ambient = Color.FromArgb(255, 38, 46, 92), Glow = 0.2f };
Sprites.Add(night);

// a warm lamp lighting about 220 pixels around it (glow.png is a soft white circle, 256 across)
var lamp = new PictureBox { ImagePath = "Graphics/glow.png", IsLight = true, TintColor = Color.FromArgb(255, 255, 190, 120), TintStrength = 1, ScaleX = 1.7f, ScaleY = 1.7f };
Sprites.Add(lamp);
```

#### Fog

```csharp
// mist over the whole canvas drifting right, under the light map so the night darkens it and lamps light it
var fog = new Fog { Density = 0.5f, Scale = 480, WindX = 12, WindY = 3, Patchiness = 0.5f };
Sprites.Insert(Sprites.IndexOf(lightMap), fog);

// each update: keep it in the world as the camera moves
fog.ScrollX = (float) camera.X;
fog.ScrollY = (float) camera.Y;
```

#### Water

```csharp
// a river running east into a still lake. Heights are in any units: here the banks are 0 and the lake is 2 deep
var water = new Water
{
    Width = 1008, Height = 720,
    Level = -0.15f,
    Style = WaterStyle.Sea,
    Regions =
    [
        new WaterRegion(new Rect(0, 150, 620, 130), Floor: -0.9f, Bank: 0, Flow: new Vector2(45, 0), Shore: 34),
        new WaterRegion(new Rect(360, 420, 620, 290), Floor: -2.0f, Bank: 0, Flow: Vector2.Zero, Shore: 130)
    ]
};

// the floor first, then the water, then the ground with the hole the water shows through
Sprites.Add(floor);
Sprites.Add(water);
Sprites.Add(ground);

// each update while draining: ease the level down, the waterline pulls back and the shore it leaves stays wet
water.Level = start + (target - start) * progress;
```

The colours of what's under the water, and how fast it dries once the water has gone:

```csharp
water.Style = WaterStyle.Sea with
{
    Bed = new WaterBed { Hue = 150, HueStrength = 0.9f, Contrast = 0.8f, Brightness = 0.4f },
    GroundDrySeconds = 14,
    PropDrySeconds = 5
};

// shells on the floor, before the water in Sprites, dry as a prop
Sprites.Add(new PictureBox { ImagePath = "shells.png", IsProp = true });

// a post drawn after the water: 40 of its pixels to one unit of height
var drying = water.DryingAt(postX, postY);
post.Wetness = drying.Wetness;
post.WetBottom = postHeight - Math.Max(water.DepthAt(postX, postY), 0) * 40;
post.WetTop = postHeight - drying.Height * 40;
post.WetStyle = water.Style;
```

Bodies of water: give regions a `Body` and set each body's level on its own. Regions in the same body drain together.

```csharp
Regions =
[
    new WaterRegion(new Rect(0, 150, 620, 130), -0.9f, 0, new Vector2(45, 0), 34, Body: "Canal"),
    new WaterRegion(new Rect(600, 150, 160, 130), -0.45f, 0, new Vector2(110, 25), 30, Body: "Canal"),
    new WaterRegion(new Rect(360, 420, 620, 290), -2.0f, 0, Vector2.Zero, 130, Body: "Lake")
]

// drains the canal (both rectangles) and leaves the lake as it is
water.SetLevel("Canal", start + (target - start) * progress);
```

Set `ShowRipples` to `false` to leave out the shoreline ripples. After loading a map, set `Level` and call `DryOut()` so the ground doesn't start wet.

Splashes:

```csharp
// the drops big splashes throw up go over the characters
Sprites.Add(water.Spray);

// a step every so often while someone walks, only while their feet are in the water
if (water.DepthAt(feetX, feetY) > 0.02f) water.Splash(feetX, feetY, 0.3f);

// something dropped in: rings, a churn where it went in and drops flying out
water.Splash(x, y, 1.0f);
```

Terrain heights: the water fills the real ground under the picture instead of the regions' sloping floors.

```csharp
// the heights file comes from the art pipeline with the map picture, the same size and lined up with it
water.Heights = await SceneHeights.LoadAsync("Maps/Height/map46.png");

// how many map rows one unit of height shows, so the shoreline ripples don't climb tall art standing in the water
water.RowsPerUnit = 185;

// the region only says where the water can be; the level fills the ground under it
water.Regions = [new WaterRegion(new Rect(280, 0, 470, 1008), Floor: 0.125f, Bank: 1.0f, Flow: new Vector2(0, 30), Body: "River")];
water.SetLevel("River", 0.624f);
water.DryOut();
```

Shapes: a water region, a waterfall or a heat haze that isn't a rectangle.

```csharp
// the region's corners round its edge, map pixels from the water's top left; Bounds is the box round them
var bounds = new Rect(280, 0, 470, 700);
Vector2[] outline = [new(280, 0), new(750, 0), new(750, 420), new(280, 700)];
water.Regions = [new WaterRegion(bounds, 0.125f, 1.0f, new Vector2(0, 30), Body: "River", Outline: outline)];

// a waterfall or a heat haze only shows inside its clip, corners in its own pixels from its top left
falls.Clip = [new(0, 0), new(202, 0), new(120, 196), new(0, 196)];
haze.Clip = [new(320, 0), new(640, 120), new(320, 240), new(0, 120)];
```

Walking behind map art: the heights also say who is in front, pixel by pixel.

```csharp
// after the map art, before the characters; 185 map rows a level for art rendered at 40 degrees, 37 rows a metre
var depth = new SceneDepth { Heights = heights, RowsPerUnit = 185 };
Sprites.Add(ground);
Sprites.Add(depth);
Sprites.Add(hero);

// each update: where the hero stands on the ground (their feet's row lifted by their level)
hero.GroundRow = feetY + (level * depth.RowsPerUnit);
```

Two maps side by side: a depth for each, and every ground row counted from the top of the first one's art.

```csharp
var here = new SceneDepth { Heights = heights, RowsPerUnit = 185 };
var south = new SceneDepth { Heights = southHeights, RowsPerUnit = 185, Y = 1008 };
Sprites.Add(here);
Sprites.Add(south);

// the hero stands on the map to the south, whose art starts 1008 map pixels lower
hero.GroundRow = 1008 + feetY + (level * south.RowsPerUnit);
```

Held water, for a prop that holds water (a trough, a barrel, a fountain's basin):

```csharp
// the water image comes from the art pipeline with the picture; its floor and spill heights (pixels) come with it
var trough = new PictureBox
{
    ImagePath = "Props/trough.png",
    HeldWaterPath = "Props/trough_water.png",
    HeldWaterStyle = WaterStyle.ClearRiver
};
Sprites.Add(trough);

// each update while filling: raise the water from the floor to the spill height
trough.HeldWaterLevel = floor + (spill - floor) * progress;
```

#### Lightning

```csharp
// a bolt from the sky onto a spot, over everything before it in Sprites
var bolt = new Lightning { X = 400, Y = 0, ToX = 0, ToY = 300, Color = Color.FromArgb(255, 110, 160, 255), Glow = 8 };
Sprites.Add(bolt);

// each update: a new shape every 2 updates so it crackles, flashing in and fading out
bolt.Seed = frame / 2;
bolt.Intensity = frame < 2 ? 1.3f : Math.Max(0, 1 - (frame - 12) / 12f);
bolt.SceneFlash = frame < 2 ? 0.3f : 0;
```

#### Smoke

```csharp
// a smoke bomb at a spot, over everything before it in Sprites
var smoke = new Smoke { X = 400, Y = 300, Puffs = 24, PuffSize = 48, Radius = 60, Rise = 30, Duration = 1.5f, Seed = Random.Shared.Next() };
Sprites.Add(smoke);

// each update: let it play out, then take it away
smoke.Age += (float) elapsed.TotalSeconds;
if (smoke.Age >= smoke.Duration) Sprites.Remove(smoke);

// a campfire's smoke: a plume that never ends, leaning with the wind
var plume = new Smoke { X = 200, Y = 250, Looping = true, Puffs = 14, PuffSize = 28, Radius = 8, Rise = 120, Drift = 25, Duration = 3, Density = 0.5f };
```

#### Effekseer Effects

```csharp
// a spell on a target, over everything before it in Sprites
var spell = new EffekseerEffect { EffectPath = @"Effects\Sanctuary\Heal.efkefc", X = 400, Y = 300 };
Sprites.Add(spell);
spell.Play();

// cast by the other side: flip it
spell.Mirror = true;

// on a timer, check whether it has finished
if (!spell.IsPlaying) Sprites.Remove(spell);

// drawn small (ReferenceHeight sizes every part of it; Scale misses parts that don't follow their parent's size),
// without the dim it puts behind itself
var spark = new EffekseerEffect { EffectPath = @"Effects\Spark\Bolt.efkefc", ReferenceHeight = 200,
    ScreenParts = EffekseerScreenParts.Hidden };

// list its parts and leave out the biggest sprite (EffekseerPart.Read only reads the file)
var parts = EffekseerPart.Read(@"Effects\Spark\Bolt.efkefc");
var biggest = parts.Where(x => x.Kind == EffekseerPartKind.Sprite).MaxBy(x => x.Size);
if (biggest is not null) spark.HiddenParts = [biggest.Index];

// a cast whose magic circle (parts 0 to 3) lies under the characters while the rest rises over them: the circle is
// drawn by a second effect earlier in Sprites that draws the cast's own playing effect
var cast = new EffekseerEffect { EffectPath = @"Effects\Cast\Circle.efkefc", RotateX = 50, HiddenParts = [0, 1, 2, 3] };
var floor = new EffekseerEffect { Source = cast, ShownParts = [0, 1, 2, 3] };
```

Effects only run on x64, because `EffekseerBridge.dll` is built for x64.

#### Screen Transitions

```csharp
// a battle starting where the player touched an enemy, last in Sprites so it covers everything
var transition = new ScreenTransition { Style = TransitionStyle.Shatter, X = 420, Y = 310, Seed = Random.Shared.Next() };
Sprites.Add(transition);

// each update, over a second at 60 updates a second; at 1 the screen is black and the next scene can load
transition.Progress = Math.Min(1, transition.Progress + 1 / 60f);

// caught from behind: the screen turns red over the first fifth
transition.TintColor = Color.FromArgb(255, 255, 40, 30);
transition.TintStrength = Math.Min(1, transition.Progress / 0.2f) * 0.85f;
```

#### Lights From Code

```csharp
// night, with a torch on the grass that stops at the rock beside it
var heights = await SceneHeights.LoadAsync("map_height.png");
sprites.Add(new PictureBox { ImagePath = "map.png" });
sprites.Add(new LightMap { Ambient = Color.FromArgb(255, 34, 40, 82) });
sprites.Add(new PointLight
{
    GroundX = 760, GroundY = 430, Elevation = 0.3f, Radius = 460,
    Color = Color.FromArgb(255, 255, 176, 96), Flicker = 0.5f,
    Heights = heights, RowsPerUnit = 185
});
```

#### Character Shadows

```csharp
// a soft shadow under the hero, and a long one thrown east by the evening sun
var hero = new PictureBox { ImagePath = "hero.png", Viewport = frame, X = 400, Y = 300, ScaleX = 2, ScaleY = 2 };
sprites.Add(new CharacterShadow
{
    ImagePath = hero.ImagePath, Viewport = hero.Viewport, X = hero.X, Y = hero.Y, ScaleX = 2, ScaleY = 2,
    Contact = 0.35f, ContactWidth = 24, ContactHeight = 8,
    Casts = [new ShadowCast(Direction: 340, Length: 1.3f, Opacity: 0.3f)]
});
sprites.Add(hero);
```

#### Sun Shadows from the Heights

```csharp
var heights = await SceneHeights.LoadAsync("Graphics/map_height.png");
var sunShadow = new SunShadow { Heights = heights, RowsPerUnit = 185, Opacity = 0.35f };
Sprites.Add(new PictureBox { ImagePath = "Graphics/map.png" });
Sprites.Add(sunShadow);          // just after the map art, before the characters

// each frame, from the clock: the same direction and length as the characters' sun ShadowCast
sunShadow.Direction = 200;       // falling west-north-west in the morning
sunShadow.Length = 1.2f;         // long, the sun low

// is a character standing in a cliff's shadow? (their feet's ground spot, their chest's height)
var shade = sunShadow.ShadeAt(new Vector2(feetX, feetRow), groundHeight + 0.2f);
```

#### Drawing a Scene Off Screen

```csharp
// a map saved as a PNG with its water in it: images are drawn by hand, pictures made from code by SceneDrawing
var device = CanvasDevice.GetSharedDevice();
using var scene = new CanvasRenderTarget(device, 1008, 1008, 96);
using (var ds = scene.CreateDrawingSession()) ds.Clear(Colors.Transparent);
foreach (var sprite in sprites)
{
    if (SceneDrawing.Draw(sprite, scene, scene, seconds: 10)) continue;
    using var ds = scene.CreateDrawingSession();
    ds.DrawImage(bitmaps[sprite.ImagePath], sprite.X, sprite.Y);
}
await scene.SaveAsync(path, CanvasBitmapFileFormat.Png);
```

#### Land in 3D

```xml
<terrain:TerrainView xmlns:terrain="using:MercuryLibrary.TerrainComponents"
                     Heights="{x:Bind ViewModel.Heights, Mode=OneWay}"
                     Ground="{x:Bind ViewModel.Ground, Mode=OneWay}"
                     Mode="{x:Bind ViewModel.CameraMode, Mode=OneWay}" />
```

```csharp
// a 1008 x 1008 map with a height every 2 pixels, in levels, drawn by a camera at 30 degrees
// where one level lifts the ground 209 rows up the map
Heights = TerrainHeights.FromTiltedMap(505, 505, levels, step: 2, cameraAngle: 30, rowsPerUnit: 209);
Ground = await TerrainImage.LoadAsync("Graphics/map_ground.png");

CameraMode = TerrainViewMode.Walk;   // or Orbit, or Game

// open on a spot instead of the whole land: Start="{x:Bind ViewModel.Start, Mode=OneWay}", set before Heights
Start = new TerrainStart(504, 300, 700);

// painting: BrushSize="{x:Bind ViewModel.BrushSize}" BrushCommand="{x:Bind ViewModel.BrushCommand}" on the view
void OnBrush(TerrainBrushPoint point)
{
    if (point.Action is TerrainBrushAction.Pressed) StartStroke();
    if (point.OnLand && IsPainting) RaiseLand(point.X, point.Y);   // then set new Heights
    if (point.Action is TerrainBrushAction.Released) EndStroke();
}
```

#### 3D Models and Motions

Lengths are in tiles. X is east, Y is north and Z is up; a model faces south (-Y) and stands at height 0.

```csharp
// a prop: one part, no bones. Pictures are counted from the model's folder
var part = new ModelPart("barrel", 0, corners.Length) { Colours = "barrel.png", Bumps = "barrel_normal.png" };
new ModelFile(points, corners, [part]).Save(@"Graphics\Models\barrel\barrel.model");

// a character: every bone comes after the one it hangs on, and is counted from it
ModelBone[] bones = [new("Hips", -1, hipsAtRest), new("Spine", 0, spineAtRest)];
var model = new ModelFile(points, corners, [part], bones);

// a motion: for every picture, the place of every bone. Length is how many tiles a round of walking goes
new MotionFile("walk", isLoop: true, length: 1.95f, bones, frames).Save(@"Graphics\Motions\walk.motion");

// on someone else
var walk = MotionFile.Load(@"Graphics\Motions\walk.motion").Fit(model.Bones);
```

#### 3D Scenes

```csharp
var tavern = await LoadedModel.LoadAsync(@"Graphics\Models\tavern\tavern.model");
var hero = await LoadedModel.LoadAsync(@"Graphics\Models\hero\hero.model");

// 11 tiles from top to bottom, looking 30 degrees down
var scene = new Scene { Camera = new SceneCamera(new Vector3(0, 0, 0.7f), 11) };
scene.Lands.Add(new SceneLand { Heights = heights, Ground = ground, Rock = rock });   // as a TerrainView has them
field.Surface = new GroundSurface(groundTextures, [shares]) { RepeatSize = 5.25f };       // or textures that repeat, in place of Ground
scene.Waters.Add(new SceneWater(water));   // a Water as in 2D
scene.Darkness = new LightMap { Ambient = Color.FromArgb(255, 62, 74, 128) };   // night
scene.Lights.Add(new SceneLight(new PointLight { Radius = 260 }) { At = new Vector3(2, -1, 1.5f) });   // a torch 1.5 tiles up
scene.Models.Add(new SceneModel(tavern) { At = new Vector3(3, 2, 0) });

// half way from standing into a walk. IsSeenThrough: an outline shows where he is behind the tavern
var body = new SceneModel(hero) { IsSeenThrough = true, Turn = SceneModel.Facing(new Vector2(1, 0)) };
body.Motions = [new MotionLayer(stand, seconds / stand.Seconds), new MotionLayer(walk, steps, 0.5f)];
scene.Models.Add(body);

var flames = new EffekseerEffect { EffectPath = "Graphics/flames.efkefc", Scale = 0.4f };
scene.Effects.Add(new SceneEffect(flames) { At = new Vector3(1, 0, 0.05f) });
flames.Play();

Sprites.Add(new ScenePicture(scene));   // and the sprites after it lie over it

// where something is on the picture, for a name over a head
var spot = scene.Camera.ToPicture(body.PlaceOf("Head")!.Value.Translation, width, height);

// what's under the pointer: a spot on the land, and how far along the look a model is
var (from, way) = scene.Camera.FromPicture(pointer, width, height);
var ground = land.Hit(from, way);
var along = tree.Hit(from, way);   // goes between its leaves

// a brush 3 tiles across, its stroke over the land, and a prop that isn't placed yet
scene.Brush = ground is { } g ? new SceneBrush(new Vector2(g.X, g.Y), 3) : null;
land.Overlay = new TerrainImage(504, 504, strokePixels);
newProp.Opacity = 0.5f;
```

### Dependencies

- Microsoft.WindowsAppSDK (>= 1.6.241114003)
- Microsoft.Graphics.Win2D (>= 1.3.0)
- Microsoft.Windows.SDK.BuildTools (>= 10.0.26100.1742)

### License

This library is free to use for any purpose. Citing the author is not necessary, but appreciated.

Copyright © 2026
