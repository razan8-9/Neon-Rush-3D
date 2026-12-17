# Neon Rush 3D

A 3D endless runner built in Unity (C#): weave through three neon lanes,
jump hurdles, slide under overhead gates, grab coin lines and thread
barriers for near-miss bonuses — while the speed keeps climbing.

![Web demo preview — rendered from the playable web demo, not a Unity screenshot.](preview/web-demo-preview.svg)

> The preview above is rendered from the **web demo** (see below), using the
> same seeded obstacle planner and projection as the playable page. It is
> not a Unity screenshot. Replace or supplement it with a real
> screenshot/GIF from the Unity Editor (Game view) after a playtest.

## Play the web demo

A self-contained browser version lives in [`web/index.html`](web/index.html) —
no build step or dependencies. Open the file in any modern browser, or serve
the repository with GitHub Pages and visit `/web/`. It ports the Core logic
(seeded spawn planner with its fairness guarantee, object pooling, speed
ramp, jump/slide physics, scoring) to JavaScript and renders the same
3-lane world with a pseudo-3D canvas projection. Keyboard, mouse-drag and
touch-swipe input all work.

## What this project demonstrates

- **Object pooling / performance** — obstacles, coins, track segments and
  scenery pillars all come from a generic, capped, prewarmed
  `ObjectPool<T>`. Steady-state play performs no `Instantiate`/`Destroy`
  and no per-spawn allocation; a headless bot simulation in the tests
  asserts the created-instance count stays flat over a 3 km run.
- **3D gameplay** — lane switching with lean, jump/slide state machine
  (including slide-cancel and air-slide fast-fall), follow camera with
  speed-based FOV, fog, emissive neon materials and a blob shadow that
  sells jump height.
- **Procedural spawning with a fairness guarantee** — obstacle rows are
  generated from a seeded RNG and *always* leave at least one lane free,
  so every row is survivable. Difficulty raises speed, tightens row
  spacing and increases two-lane blocks and jump/slide obstacles.
- **Mobile input** — touch swipes (and mouse drag in the Editor) go through
  the same pure `SwipeClassifier` as the tests; HUD buttons are sized for
  touch and layout scales with screen height.
- **Clean architecture** — all rules live in an engine-free
  `NeonRush.Core` assembly (no `UnityEngine` reference) covered by EditMode
  NUnit tests; the Gameplay assembly is a thin Unity adapter. The scene,
  materials, lighting, HUD and sound effects are all built in code, so the
  game runs from an empty scene with zero setup.

## Features

- **Three lanes, three obstacle types** — barriers (change lane), hurdles
  (jump) and overhead gates (slide), colour-coded with warning stripes.
- **Speed/difficulty ramp** — 10 → 30 m/s as distance grows, with row
  spacing tightening from 17 m to 12.5 m.
- **Scoring** — distance + 25 per coin + 50 per near miss (a barrier
  sweeping past in the adjacent lane), with a persistent best score
  (`PlayerPrefs` / `localStorage` in the demo).
- **Coin lines** that guide you into the free lane, or arc over hurdles to
  reward the jump.
- **Game flow** — Ready → Running → Paused → Game Over → restart, with the
  run seed shown so any run is reproducible.
- **Procedural audio** — synth beeps generated at startup; no audio assets.
- **No imported assets** — everything is generated in code.

## Controls

| Action | Keyboard | Touch / mouse |
| --- | --- | --- |
| Switch lane | `←` `→` or `A` `D` | swipe / drag left or right |
| Jump | `↑`, `W` or `Space` | swipe / drag up |
| Slide | `↓` or `S` | swipe / drag down |
| Pause | `P` or `Esc` | Pause button |
| Mute | `M` | Mute button |
| Start / restart | `Space`, `Enter` or `R` | Start / Run Again button |

## How to open and run (Unity)

Requirements: **Unity 2022.3 LTS** (authored against 2022.3.40f1; other
2022.3.x versions should open it fine, and newer Unity versions will offer
to upgrade the project on first open).

1. Clone or download this repository.
2. In Unity Hub, choose **Add → Add project from disk** and select the
   repository folder.
3. Open any scene (or create an empty one) and press **Play** — the game
   bootstraps itself via `RuntimeInitializeOnLoadMethod`, building the
   camera, lighting, track, player and HUD in code. There are no prefabs
   or scene objects to wire up.
4. To build for Android/iOS/WebGL, use the usual **File → Build Settings**
   flow; the game needs no platform-specific setup. Portrait and landscape
   both work; landscape shows more of the track.

## Architecture

```
Assets/
  Scripts/
    Core/       NeonRush.Core — pure C#, no UnityEngine reference
      RunnerTuning.cs    all gameplay constants in one place
      LaneMath.cs        lane clamping / stepping / world X
      SpeedCurve.cs      speed + difficulty ramp, row spacing
      SpawnPlanner.cs    seeded RNG + fair obstacle-row generation
      ObjectPool.cs      generic capped pool with reuse callbacks
      PlayerMotion.cs    jump/slide state machine + ballistic physics
      CollisionRules.cs  hit / near-miss / coin-pickup rules
      ScoreTracker.cs    derived scoring (distance + coins + near misses)
      SwipeClassifier.cs drag delta -> direction intent
    Gameplay/   NeonRush.Gameplay — the Unity adapter
      NeonRushBootstrap.cs  empty-scene entry point
      NeonRushGame.cs       code-built world, pooled spawning, input, camera
      NeonRushHud.cs        IMGUI HUD and menus
      SoundSynth.cs         procedural sound effects
  Tests/EditMode/  NUnit tests for the Core assembly
web/index.html     playable browser demo (Core logic ported to JS)
tests/             Node tests for the web demo's logic
preview/           web-demo preview media (labelled, not Unity captures)
```

Key design choices:

- **World moves, player doesn't.** The player stays at Z = 0 and obstacles,
  coins and scenery stream past, so coordinates stay small on endless runs
  (no floating-point drift) and recycling is trivial.
- **Rule-based collision** instead of physics colliders: deterministic,
  allocation-free, and unit-testable (`CollisionRules`).
- **One seeded RNG everywhere.** The same xorshift32 generator drives the
  Unity game, the tests and the web demo, so a seed reproduces the exact
  obstacle sequence in all three.

## Tests

- **Unity EditMode tests** (`Assets/Tests/EditMode/CoreTests.cs`) cover lane
  math, the speed curve, scoring, pool reuse/caps/double-release, spawn
  fairness over thousands of rows, seed determinism, jump/slide rules,
  collision rules and swipe classification. Run them from
  **Window → General → Test Runner → EditMode → Run All**.
- **Web demo tests** run headlessly with Node (no dependencies):

  ```bash
  node tests/web-logic.test.js
  ```

  They extract the logic from `web/index.html` and verify the same rules,
  including a bot simulation that plays 3 km using only the free-lane
  guarantee while asserting the pools never allocate after warm-up.

## What I learned / next steps

Building this reinforced how much of a runner's feel is systems rather than
assets: the fairness guarantee in the spawn planner, the pool sizing
against worst-case concurrent obstacles, and small touches like the
air-slide fast-fall and blob shadow matter more than model detail. The
pure-Core split also paid off — the web demo is a port of tested rules, not
a rewrite of behaviour.

Next steps I'd like to explore: authored obstacle *patterns* layered on top
of the random planner, character animation with an Animator state machine
instead of procedural limb swings, Addressables-based theming (different
city skins), and profiling on a low-end Android device to validate the
pooling budget with real frame data.

## License

MIT — see [LICENSE](LICENSE).
