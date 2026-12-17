using System.Collections.Generic;
using NeonRush.Core;
using UnityEngine;

namespace NeonRush.Gameplay
{
    public enum GameState
    {
        Ready,
        Running,
        Paused,
        GameOver,
    }

    /// <summary>
    /// Neon Rush 3D — an endless runner built entirely in code.
    ///
    /// Architecture notes for reviewers:
    /// * All rules (lanes, spawning fairness, pooling, scoring, collision,
    ///   swipe classification) live in the engine-free NeonRush.Core assembly
    ///   and are covered by EditMode tests. This class is the Unity adapter:
    ///   input, transforms, materials, HUD wiring.
    /// * The player stays at Z = 0 and the world streams past. That keeps
    ///   coordinates small forever (no floating-point drift on long runs)
    ///   and makes recycling trivial.
    /// * Obstacles, coins, track segments and side pillars all come from
    ///   ObjectPool instances prewarmed at startup, so steady-state play
    ///   performs no Instantiate/Destroy and (nearly) no allocation.
    /// </summary>
    public sealed class NeonRushGame : MonoBehaviour
    {
        private const float SpawnAhead = 95f;
        private const float DespawnZ = -7f;
        private const float SegmentLength = 10f;
        private const int SegmentCount = 14;
        private const string BestScoreKey = "NeonRush.BestScore";

        // ----- pooled instance wrappers -----
        private sealed class ObstacleInstance
        {
            public GameObject Root;
            public ObstacleKind Kind;
            public int Lane;
            public bool Passed;
        }

        private sealed class CoinInstance
        {
            public GameObject Root;
            public float Height;
        }

        private sealed class SceneryInstance
        {
            public GameObject Root;
        }

        // ----- run state (read by the HUD) -----
        public GameState State { get; private set; } = GameState.Ready;
        public ScoreTracker Score { get; } = new ScoreTracker();
        public int BestScore { get; private set; }
        public int Seed { get; private set; } = 20261217;
        public float CurrentSpeed { get; private set; } = RunnerTuning.StartSpeed;
        public float NearMissFlashTime { get; private set; } = -10f;

        private SpawnPlanner _planner;
        private readonly PlayerMotion _motion = new PlayerMotion();
        private int _lane = RunnerTuning.CenterLane;
        private float _playerX;
        private float _nextRowAt = RunnerTuning.FirstRowDistance;
        private float _runTime;
        private float _stateTime;
        private int _runCount;

        // ----- scene objects -----
        private Camera _camera;
        private Transform _playerRoot;
        private Transform _playerBody;
        private Transform _legLeft;
        private Transform _legRight;
        private Transform _armLeft;
        private Transform _armRight;
        private Transform _blobShadow;
        private SoundSynth _sound;

        private readonly Dictionary<ObstacleKind, ObjectPool<ObstacleInstance>> _obstaclePools =
            new Dictionary<ObstacleKind, ObjectPool<ObstacleInstance>>();
        private ObjectPool<CoinInstance> _coinPool;
        private ObjectPool<SceneryInstance> _segmentPool;
        private ObjectPool<SceneryInstance> _pillarPool;

        private readonly List<ObstacleInstance> _activeObstacles = new List<ObstacleInstance>();
        private readonly List<CoinInstance> _activeCoins = new List<CoinInstance>();
        private readonly List<SceneryInstance> _activeSegments = new List<SceneryInstance>();
        private readonly List<SceneryInstance> _activePillars = new List<SceneryInstance>();

        private Material _roadMaterial;
        private Material _dividerMaterial;
        private Material _edgeMaterial;
        private Material _buildingMaterial;
        private Material _barrierMaterial;
        private Material _hurdleMaterial;
        private Material _overheadMaterial;
        private Material _stripeMaterial;
        private Material _coinMaterial;
        private Material _playerMaterial;
        private Material _visorMaterial;
        private Material _shadowMaterial;

        private Vector2 _pointerStart;
        private bool _pointerDown;

        private void Awake()
        {
            BestScore = PlayerPrefs.GetInt(BestScoreKey, 0);
            _sound = gameObject.AddComponent<SoundSynth>();
            gameObject.AddComponent<NeonRushHud>().Bind(this, _sound);
            BuildMaterials();
            BuildEnvironment();
            BuildPools();
            BuildPlayer();
            ResetWorld();
        }

        // ================= construction =================

        private static Material NeonMaterial(Color color, float emission)
        {
            var material = new Material(Shader.Find("Standard"));
            material.color = color;
            material.SetColor("_EmissionColor", color * emission);
            material.EnableKeyword("_EMISSION");
            material.SetFloat("_Glossiness", 0.35f);
            return material;
        }

        private void BuildMaterials()
        {
            _roadMaterial = NeonMaterial(new Color(0.05f, 0.04f, 0.12f), 0.15f);
            _dividerMaterial = NeonMaterial(new Color(0f, 0.9f, 1f), 1.6f);
            _edgeMaterial = NeonMaterial(new Color(1f, 0.1f, 0.75f), 1.6f);
            _buildingMaterial = NeonMaterial(new Color(0.08f, 0.06f, 0.2f), 0.35f);
            _barrierMaterial = NeonMaterial(new Color(1f, 0.15f, 0.3f), 1.1f);
            _hurdleMaterial = NeonMaterial(new Color(1f, 0.55f, 0.05f), 1.1f);
            _overheadMaterial = NeonMaterial(new Color(0.62f, 0.2f, 1f), 1.1f);
            _stripeMaterial = NeonMaterial(new Color(1f, 1f, 1f), 0.9f);
            _coinMaterial = NeonMaterial(new Color(1f, 0.8f, 0.1f), 1.5f);
            _playerMaterial = NeonMaterial(new Color(0f, 0.85f, 1f), 0.85f);
            _visorMaterial = NeonMaterial(new Color(0.05f, 0.02f, 0.1f), 0.4f);
            _shadowMaterial = new Material(Shader.Find("Standard"))
            {
                color = new Color(0f, 0f, 0f, 0.55f),
            };
            _shadowMaterial.SetFloat("_Mode", 3f); // transparent
            _shadowMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            _shadowMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            _shadowMaterial.SetInt("_ZWrite", 0);
            _shadowMaterial.EnableKeyword("_ALPHABLEND_ON");
            _shadowMaterial.renderQueue = 3000;
        }

        private void BuildEnvironment()
        {
            var sky = new Color(0.043f, 0.024f, 0.125f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = sky;
            RenderSettings.fogDensity = 0.011f;
            RenderSettings.ambientLight = new Color(0.32f, 0.26f, 0.5f);

            // Reuse the scene's camera when there is one (Unity's default
            // scene has a Main Camera); create one only for a truly empty scene.
            _camera = Camera.main;
            if (_camera == null)
            {
                var cameraObject = new GameObject("Main Camera");
                cameraObject.tag = "MainCamera";
                _camera = cameraObject.AddComponent<Camera>();
            }
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = sky;
            _camera.fieldOfView = 62f;
            _camera.farClipPlane = 160f;
            _camera.transform.position = new Vector3(0f, 5.4f, -8.6f);
            if (FindObjectOfType<AudioListener>() == null)
                _camera.gameObject.AddComponent<AudioListener>();

            var sun = new GameObject("Directional Light").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(0.75f, 0.8f, 1f);
            sun.intensity = 1.05f;
            sun.transform.rotation = Quaternion.Euler(52f, -32f, 0f);

            AddPointLight(new Vector3(-6f, 4f, 2f), new Color(1f, 0.15f, 0.8f));
            AddPointLight(new Vector3(6f, 4f, 2f), new Color(0f, 0.8f, 1f));
        }

        private void AddPointLight(Vector3 position, Color color)
        {
            var light = new GameObject("Neon Light").AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.intensity = 1.4f;
            light.range = 22f;
            light.transform.position = position;
        }

        private static GameObject Primitive(PrimitiveType type, Material material,
                                            Transform parent, Vector3 position, Vector3 scale)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            var collider = go.GetComponent<Collider>();
            if (collider != null) Destroy(collider); // gameplay collision is rule-based
            go.GetComponent<Renderer>().sharedMaterial = material;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            return go;
        }

        private void BuildPools()
        {
            foreach (ObstacleKind kind in System.Enum.GetValues(typeof(ObstacleKind)))
            {
                ObstacleKind captured = kind;
                _obstaclePools[kind] = new ObjectPool<ObstacleInstance>(
                    () => CreateObstacle(captured),
                    item => item.Root.SetActive(true),
                    item => item.Root.SetActive(false),
                    prewarm: 24, maxSize: 24);
            }

            _coinPool = new ObjectPool<CoinInstance>(
                CreateCoin,
                item => item.Root.SetActive(true),
                item => item.Root.SetActive(false),
                prewarm: 60, maxSize: 60);

            _segmentPool = new ObjectPool<SceneryInstance>(
                CreateSegment,
                item => item.Root.SetActive(true),
                item => item.Root.SetActive(false),
                prewarm: SegmentCount, maxSize: SegmentCount);

            _pillarPool = new ObjectPool<SceneryInstance>(
                CreatePillar,
                item => item.Root.SetActive(true),
                item => item.Root.SetActive(false),
                prewarm: 28, maxSize: 28);
        }

        private ObstacleInstance CreateObstacle(ObstacleKind kind)
        {
            var root = new GameObject("Obstacle " + kind);
            root.transform.SetParent(transform, false);
            switch (kind)
            {
                case ObstacleKind.Barrier:
                    Primitive(PrimitiveType.Cube, _barrierMaterial, root.transform,
                              new Vector3(0f, 1.1f, 0f), new Vector3(1.9f, 2.2f, 0.5f));
                    Primitive(PrimitiveType.Cube, _stripeMaterial, root.transform,
                              new Vector3(0f, 1.55f, -0.27f), new Vector3(1.9f, 0.28f, 0.04f));
                    Primitive(PrimitiveType.Cube, _stripeMaterial, root.transform,
                              new Vector3(0f, 0.65f, -0.27f), new Vector3(1.9f, 0.28f, 0.04f));
                    break;
                case ObstacleKind.Hurdle:
                    Primitive(PrimitiveType.Cube, _hurdleMaterial, root.transform,
                              new Vector3(0f, 0.425f, 0f), new Vector3(1.9f, 0.85f, 0.4f));
                    Primitive(PrimitiveType.Cube, _stripeMaterial, root.transform,
                              new Vector3(0f, 0.62f, -0.22f), new Vector3(1.9f, 0.2f, 0.04f));
                    break;
                case ObstacleKind.Overhead:
                    Primitive(PrimitiveType.Cube, _overheadMaterial, root.transform,
                              new Vector3(0f, 1.78f, 0f), new Vector3(1.9f, 1.15f, 0.4f));
                    Primitive(PrimitiveType.Cube, _stripeMaterial, root.transform,
                              new Vector3(0f, 1.35f, -0.22f), new Vector3(1.9f, 0.2f, 0.04f));
                    Primitive(PrimitiveType.Cube, _overheadMaterial, root.transform,
                              new Vector3(-1.02f, 0.6f, 0f), new Vector3(0.14f, 1.2f, 0.3f));
                    Primitive(PrimitiveType.Cube, _overheadMaterial, root.transform,
                              new Vector3(1.02f, 0.6f, 0f), new Vector3(0.14f, 1.2f, 0.3f));
                    break;
            }
            root.SetActive(false);
            return new ObstacleInstance { Root = root, Kind = kind };
        }

        private CoinInstance CreateCoin()
        {
            var root = new GameObject("Coin");
            root.transform.SetParent(transform, false);
            GameObject disc = Primitive(PrimitiveType.Cylinder, _coinMaterial, root.transform,
                                        Vector3.zero, new Vector3(0.62f, 0.07f, 0.62f));
            disc.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            root.SetActive(false);
            return new CoinInstance { Root = root };
        }

        private SceneryInstance CreateSegment()
        {
            var root = new GameObject("Track Segment");
            root.transform.SetParent(transform, false);
            Primitive(PrimitiveType.Cube, _roadMaterial, root.transform,
                      new Vector3(0f, -0.06f, 0f), new Vector3(7.8f, 0.12f, SegmentLength));
            foreach (float x in new[] { -1.1f, 1.1f })
            {
                Primitive(PrimitiveType.Cube, _dividerMaterial, root.transform,
                          new Vector3(x, 0.015f, 0f), new Vector3(0.09f, 0.03f, SegmentLength * 0.92f));
            }
            foreach (float x in new[] { -3.8f, 3.8f })
            {
                Primitive(PrimitiveType.Cube, _edgeMaterial, root.transform,
                          new Vector3(x, 0.09f, 0f), new Vector3(0.16f, 0.18f, SegmentLength));
            }
            root.SetActive(false);
            return new SceneryInstance { Root = root };
        }

        private SceneryInstance CreatePillar()
        {
            var root = new GameObject("Neon Pillar");
            root.transform.SetParent(transform, false);
            float height = 4f + (root.GetInstanceID() & 7) * 0.9f; // varied skyline
            Primitive(PrimitiveType.Cube, _buildingMaterial, root.transform,
                      new Vector3(0f, height / 2f, 0f), new Vector3(1.6f, height, 1.6f));
            Material glow = (root.GetInstanceID() & 1) == 0 ? _dividerMaterial : _edgeMaterial;
            Primitive(PrimitiveType.Cube, glow, root.transform,
                      new Vector3(0f, height + 0.12f, 0f), new Vector3(1.7f, 0.22f, 1.7f));
            root.SetActive(false);
            return new SceneryInstance { Root = root };
        }

        private void BuildPlayer()
        {
            _playerRoot = new GameObject("Player").transform;
            _playerRoot.SetParent(transform, false);
            _playerBody = new GameObject("Body").transform;
            _playerBody.SetParent(_playerRoot, false);

            Primitive(PrimitiveType.Capsule, _playerMaterial, _playerBody,
                      new Vector3(0f, 1.05f, 0f), new Vector3(0.72f, 0.62f, 0.72f));
            Primitive(PrimitiveType.Cube, _visorMaterial, _playerBody,
                      new Vector3(0f, 1.52f, 0.3f), new Vector3(0.52f, 0.22f, 0.18f));
            Primitive(PrimitiveType.Cube, _edgeMaterial, _playerBody,
                      new Vector3(0f, 1.05f, -0.34f), new Vector3(0.4f, 0.55f, 0.1f));

            _legLeft = Limb(new Vector3(-0.2f, 0.55f, 0f));
            _legRight = Limb(new Vector3(0.2f, 0.55f, 0f));
            _armLeft = Limb(new Vector3(-0.48f, 1.35f, 0f));
            _armRight = Limb(new Vector3(0.48f, 1.35f, 0f));

            _blobShadow = Primitive(PrimitiveType.Cylinder, _shadowMaterial, transform,
                                    new Vector3(0f, 0.02f, 0f), new Vector3(0.95f, 0.02f, 0.95f)).transform;
        }

        private Transform Limb(Vector3 pivot)
        {
            var limb = new GameObject("Limb").transform;
            limb.SetParent(_playerBody, false);
            limb.localPosition = pivot;
            Primitive(PrimitiveType.Capsule, _playerMaterial, limb,
                      new Vector3(0f, -0.28f, 0f), new Vector3(0.22f, 0.3f, 0.22f));
            return limb;
        }

        // ================= run lifecycle =================

        public void StartRun()
        {
            _runCount++;
            Seed = 20261217 + (_runCount - 1) * 7919;
            ResetWorld();
            State = GameState.Running;
            _stateTime = 0f;
            _sound.Click();
        }

        public void TogglePause()
        {
            if (State == GameState.Running)
            {
                State = GameState.Paused;
                _sound.Click();
            }
            else if (State == GameState.Paused)
            {
                State = GameState.Running;
                _sound.Click();
            }
        }

        private void ResetWorld()
        {
            foreach (ObstacleInstance item in _activeObstacles)
                _obstaclePools[item.Kind].Release(item);
            _activeObstacles.Clear();
            foreach (CoinInstance item in _activeCoins)
                _coinPool.Release(item);
            _activeCoins.Clear();

            foreach (SceneryInstance item in _activeSegments) _segmentPool.Release(item);
            _activeSegments.Clear();
            for (int i = 0; i < SegmentCount; i++)
            {
                SceneryInstance segment = _segmentPool.Acquire();
                segment.Root.transform.position = new Vector3(0f, 0f, -10f + i * SegmentLength);
                _activeSegments.Add(segment);
            }

            foreach (SceneryInstance item in _activePillars) _pillarPool.Release(item);
            _activePillars.Clear();
            for (int i = 0; i < 14; i++)
            {
                foreach (float side in new[] { -5.6f, 5.6f })
                {
                    SceneryInstance pillar = _pillarPool.Acquire();
                    if (pillar == null) break;
                    pillar.Root.transform.position =
                        new Vector3(side, 0f, -8f + i * SegmentLength);
                    _activePillars.Add(pillar);
                }
            }

            _planner = new SpawnPlanner(Seed);
            Score.Reset();
            _motion.Reset();
            _lane = RunnerTuning.CenterLane;
            _playerX = 0f;
            _nextRowAt = RunnerTuning.FirstRowDistance;
            _runTime = 0f;
            CurrentSpeed = RunnerTuning.StartSpeed;
            NearMissFlashTime = -10f;
            UpdatePlayerVisual(0f);
        }

        private void Crash()
        {
            State = GameState.GameOver;
            _stateTime = 0f;
            _sound.Crash();
            if (Score.Score > BestScore)
            {
                BestScore = Score.Score;
                PlayerPrefs.SetInt(BestScoreKey, BestScore);
                PlayerPrefs.Save();
            }
        }

        // ================= per-frame =================

        private void Update()
        {
            float dt = Time.deltaTime;
            _stateTime += dt;
            HandleInput();

            if (State == GameState.Running)
            {
                StepRun(dt);
            }
            else
            {
                // Idle life on menu / game-over screens: coins keep spinning.
                SpinCoins(dt);
            }

            UpdatePlayerVisual(dt);
            UpdateCamera(dt);
        }

        private void StepRun(float dt)
        {
            _runTime += dt;
            CurrentSpeed = SpeedCurve.SpeedAtDistance(Score.DistanceMetres);
            float travel = CurrentSpeed * dt;
            Score.AddDistance(travel);
            _motion.Step(dt);

            float targetX = LaneMath.LaneToX(_lane);
            _playerX = Mathf.MoveTowards(_playerX, targetX,
                                         RunnerTuning.LaneChangeSpeed * dt);

            SpawnRowsAhead();
            MoveWorld(travel, dt);
        }

        private void SpawnRowsAhead()
        {
            while (_nextRowAt <= Score.DistanceMetres + SpawnAhead)
            {
                float z = _nextRowAt - Score.DistanceMetres;
                float difficulty = SpeedCurve.Difficulty01(_nextRowAt);
                RowPlan plan = _planner.PlanRow(difficulty);

                for (int lane = 0; lane < RunnerTuning.LaneCount; lane++)
                {
                    if (!plan.Lanes[lane].HasValue) continue;
                    ObstacleKind kind = plan.Lanes[lane].Value;
                    ObstacleInstance obstacle = _obstaclePools[kind].Acquire();
                    if (obstacle == null) continue; // pool capped: skip, never allocate
                    obstacle.Lane = lane;
                    obstacle.Passed = false;
                    obstacle.Root.transform.position =
                        new Vector3(LaneMath.LaneToX(lane), 0f, z);
                    _activeObstacles.Add(obstacle);
                }

                if (plan.CoinLane >= 0)
                {
                    float[] arcHeights = { 0.6f, 1.25f, 1.75f, 1.25f, 0.6f };
                    for (int i = 0; i < arcHeights.Length; i++)
                    {
                        CoinInstance coin = _coinPool.Acquire();
                        if (coin == null) break;
                        coin.Height = plan.CoinArc ? arcHeights[i] : 0.6f;
                        coin.Root.transform.position = new Vector3(
                            LaneMath.LaneToX(plan.CoinLane), coin.Height, z - 3.2f + i * 1.6f);
                        _activeCoins.Add(coin);
                    }
                }

                _nextRowAt += SpeedCurve.RowSpacingAtDistance(_nextRowAt);
            }
        }

        private void MoveWorld(float travel, float dt)
        {
            // Obstacles: move, collide, near-miss, recycle.
            for (int i = _activeObstacles.Count - 1; i >= 0; i--)
            {
                ObstacleInstance obstacle = _activeObstacles[i];
                Vector3 pos = obstacle.Root.transform.position;
                pos.z -= travel;
                obstacle.Root.transform.position = pos;

                if (Mathf.Abs(pos.z) < 0.55f &&
                    CollisionRules.IsHit(obstacle.Kind, _playerX, pos.x,
                                         _motion.Height, _motion.IsSliding))
                {
                    Crash();
                    return;
                }

                if (!obstacle.Passed && pos.z < -0.6f)
                {
                    obstacle.Passed = true;
                    if (CollisionRules.IsNearMiss(obstacle.Kind, _lane, obstacle.Lane))
                    {
                        Score.AddNearMiss();
                        NearMissFlashTime = Time.time;
                        _sound.NearMiss();
                    }
                }

                if (pos.z < DespawnZ)
                {
                    _activeObstacles.RemoveAt(i);
                    _obstaclePools[obstacle.Kind].Release(obstacle);
                }
            }

            // Coins: move, spin, collect, recycle.
            for (int i = _activeCoins.Count - 1; i >= 0; i--)
            {
                CoinInstance coin = _activeCoins[i];
                Vector3 pos = coin.Root.transform.position;
                pos.z -= travel;
                coin.Root.transform.position = pos;
                coin.Root.transform.Rotate(0f, 240f * dt, 0f);

                bool collected = Mathf.Abs(pos.z) < 0.75f &&
                    CollisionRules.IsCoinCollected(_playerX, _motion.Height, pos.x, coin.Height);
                if (collected)
                {
                    Score.AddCoin();
                    _sound.Coin();
                }
                if (collected || pos.z < DespawnZ)
                {
                    _activeCoins.RemoveAt(i);
                    _coinPool.Release(coin);
                }
            }

            RecycleScenery(_activeSegments, _segmentPool, travel);
            RecycleScenery(_activePillars, _pillarPool, travel);
        }

        /// <summary>Stream scenery past the player; anything behind the camera
        /// is released to its pool and re-acquired at the far end.</summary>
        private static void RecycleScenery(List<SceneryInstance> active,
                                           ObjectPool<SceneryInstance> pool, float travel)
        {
            float farthest = float.MinValue;
            foreach (SceneryInstance item in active)
            {
                Vector3 pos = item.Root.transform.position;
                pos.z -= travel;
                item.Root.transform.position = pos;
                if (pos.z > farthest) farthest = pos.z;
            }

            for (int i = active.Count - 1; i >= 0; i--)
            {
                SceneryInstance item = active[i];
                if (item.Root.transform.position.z >= -16f) continue;
                Vector3 pos = item.Root.transform.position;
                active.RemoveAt(i);
                pool.Release(item);
                SceneryInstance recycled = pool.Acquire();
                if (recycled == null) continue;
                farthest += SegmentLength;
                recycled.Root.transform.position = new Vector3(pos.x, 0f, farthest);
                active.Add(recycled);
            }
        }

        private void SpinCoins(float dt)
        {
            foreach (CoinInstance coin in _activeCoins)
                coin.Root.transform.Rotate(0f, 240f * dt, 0f);
        }

        private void UpdatePlayerVisual(float dt)
        {
            _playerRoot.position = new Vector3(_playerX, _motion.Height, 0f);
            float targetX = LaneMath.LaneToX(_lane);
            float lean = Mathf.Clamp((targetX - _playerX) * -9f, -22f, 22f);
            bool sliding = _motion.IsSliding;
            _playerBody.localRotation = Quaternion.Euler(sliding ? -58f : 0f, 0f, lean);
            _playerBody.localScale = new Vector3(1f, sliding ? 0.55f : 1f, 1f);
            _playerBody.localPosition = new Vector3(0f, sliding ? -0.25f : 0f, 0f);

            float swing = State == GameState.Running && !_motion.IsAirborne && !sliding
                ? Mathf.Sin(_runTime * (6f + CurrentSpeed * 0.55f)) * 42f
                : 0f;
            float legPose = _motion.IsAirborne ? -38f : sliding ? 65f : swing;
            _legLeft.localRotation = Quaternion.Euler(legPose, 0f, 0f);
            _legRight.localRotation = Quaternion.Euler(_motion.IsAirborne ? 24f : sliding ? 65f : -swing, 0f, 0f);
            _armLeft.localRotation = Quaternion.Euler(-swing * 0.8f, 0f, 8f);
            _armRight.localRotation = Quaternion.Euler(swing * 0.8f, 0f, -8f);

            _blobShadow.position = new Vector3(_playerX, 0.02f, 0f);
            float shadowScale = Mathf.Clamp(0.95f - _motion.Height * 0.22f, 0.45f, 0.95f);
            _blobShadow.localScale = new Vector3(shadowScale, 0.02f, shadowScale);
        }

        private void UpdateCamera(float dt)
        {
            float shake = State == GameState.GameOver && _stateTime < 0.4f
                ? (0.4f - _stateTime) * 0.55f
                : 0f;
            Vector3 desired = new Vector3(_playerX * 0.45f, 5.4f, -8.6f);
            if (shake > 0f)
            {
                desired.x += Random.Range(-shake, shake);
                desired.y += Random.Range(-shake, shake);
            }
            float blend = dt <= 0f ? 1f : 1f - Mathf.Exp(-7f * dt);
            _camera.transform.position =
                Vector3.Lerp(_camera.transform.position, desired, blend);
            _camera.transform.LookAt(new Vector3(_playerX * 0.72f, 1.25f, 11f));
            float speedT = SpeedCurve.Difficulty01(Score.DistanceMetres);
            _camera.fieldOfView = Mathf.Lerp(62f, 71f, speedT);
        }

        // ================= input =================

        private void HandleInput()
        {
            if (Input.GetKeyDown(KeyCode.M)) _sound.ToggleMute();

            if (Input.GetKeyDown(KeyCode.P) || Input.GetKeyDown(KeyCode.Escape))
            {
                if (State == GameState.Running || State == GameState.Paused) TogglePause();
            }

            bool confirm = Input.GetKeyDown(KeyCode.Space) ||
                           Input.GetKeyDown(KeyCode.Return) ||
                           Input.GetKeyDown(KeyCode.R);
            if (confirm && State == GameState.Ready) { StartRun(); return; }
            if (confirm && State == GameState.GameOver && _stateTime > 0.6f)
            {
                StartRun();
                return;
            }

            SwipeDirection swipe = ReadSwipe();
            if (State != GameState.Running)
            {
                if (swipe != SwipeDirection.None && State == GameState.Ready) StartRun();
                return;
            }

            if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A) ||
                swipe == SwipeDirection.Left)
            {
                _lane = LaneMath.MoveLane(_lane, -1);
            }
            else if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D) ||
                     swipe == SwipeDirection.Right)
            {
                _lane = LaneMath.MoveLane(_lane, 1);
            }

            if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W) ||
                Input.GetKeyDown(KeyCode.Space) || swipe == SwipeDirection.Up)
            {
                if (_motion.TryJump()) _sound.Jump();
            }
            else if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S) ||
                     swipe == SwipeDirection.Down)
            {
                if (_motion.TrySlide()) _sound.Slide();
            }
        }

        /// <summary>Touch swipe, with mouse drag as the Editor/desktop twin.
        /// Both go through the same pure SwipeClassifier as the tests.</summary>
        private SwipeDirection ReadSwipe()
        {
            if (Input.touchCount > 0)
            {
                Touch touch = Input.GetTouch(0);
                if (touch.phase == TouchPhase.Began)
                {
                    _pointerStart = touch.position;
                    _pointerDown = true;
                }
                else if (touch.phase == TouchPhase.Ended && _pointerDown)
                {
                    _pointerDown = false;
                    Vector2 delta = touch.position - _pointerStart;
                    return SwipeClassifier.Classify(delta.x, delta.y);
                }
                return SwipeDirection.None;
            }

            if (Input.GetMouseButtonDown(0))
            {
                _pointerStart = Input.mousePosition;
                _pointerDown = true;
            }
            else if (Input.GetMouseButtonUp(0) && _pointerDown)
            {
                _pointerDown = false;
                // Ignore drags that started on the top HUD bar (buttons).
                if (_pointerStart.y > Screen.height * 0.86f) return SwipeDirection.None;
                Vector2 delta = (Vector2)Input.mousePosition - _pointerStart;
                return SwipeClassifier.Classify(delta.x, delta.y);
            }
            return SwipeDirection.None;
        }
    }
}
