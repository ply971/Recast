using System;
using System.Collections.Generic;
using RealityForge.Core;
using RealityForge.Interaction;
using RealityForge.Navigation;
using RealityForge.WorldModel;
using UnityEngine;

namespace RealityForge.Gameplay.Defense
{
    /// <summary>
    /// Reality Defense in a mode scene (S5-T01). Runs a <see cref="DefenseGame"/> on the frame clock while the mode is
    /// playing, turns taps into placements (Core, portals) and zaps, and shows the game with pooled views: enemies,
    /// bolts, flashes and the route each portal's enemies will take. It uses only shared APIs: gestures from
    /// IInteractionInput, the desk from IPlaneProvider, routes from INavigationField and cover from the proxy
    /// colliders. Every action is a public method, so the buttons, the gestures and the tests go through the same code.
    /// <para>
    /// S7-T03: a tower button selects a kind; the next tap buys it on the desk, or on top of the real object under the
    /// tap (a marker card block or a marked block), and a tower on a real object rides along when it moves. Taps are
    /// ignored while the Mark object tool is open. When the session ends the results panel shows after a short delay.
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(95)]
    public sealed class DefenseController : MonoBehaviour
    {
        /// <summary>How far from an enemy a tap may land and still zap it, in points (pixels at 160 dpi).</summary>
        const float PickRadiusPoints = 56f;

        const int BurstCount = 12;
        const int BoltPrewarm = 16;
        const float RouteLift = 0.004f;
        const float RouteWidth = 0.006f;
        const float ResultsDelaySeconds = 1.5f;

        static readonly Color RouteOpen = new Color(0.25f, 0.85f, 1f, 0.55f);
        static readonly Color RouteBlocked = new Color(1f, 0.3f, 0.25f, 0.7f);
        static readonly Color KillFlash = new Color(1f, 0.65f, 0.2f, 0.8f);
        static readonly Color HitFlash = new Color(0.3f, 0.9f, 1f, 0.7f);
        static readonly Color CoverFlash = new Color(0.8f, 0.8f, 0.8f, 0.6f);
        static readonly Color CoreFlash = new Color(1f, 0.2f, 0.2f, 0.8f);

        [SerializeField] DefenseConfig _config;
        [SerializeField] GameObject _corePrefab;
        [SerializeField] GameObject _portalPrefab;
        [SerializeField] GameObject _boltPrefab;
        [SerializeField] GameObject _burstPrefab;
        [SerializeField] Material _routeMaterial;

        readonly PhysicsCoverQuery _cover = new PhysicsCoverQuery();
        readonly List<Vector3>[] _routes = { new List<Vector3>(64), new List<Vector3>(64) };
        readonly LineRenderer[] _routeLines = new LineRenderer[DefenseGame.MaxPortals];
        readonly GameObject[] _portalViews = new GameObject[DefenseGame.MaxPortals];
        readonly BurstView[] _bursts = new BurstView[BurstCount];
        readonly List<RealWorldObjectEntity> _objects = new List<RealWorldObjectEntity>(32);

        DefenseGame _game;
        IInteractionInput _input;
        DefenseProgressStore _progress;
        string _progressPath;
        Transform _actors;
        GameObject _coreView;
        DefenseHealthBar _coreBar;
        EnemyView[] _enemyViews;
        int[] _enemyViewGeneration;
        List<EnemyView>[] _freeEnemyViews;
        GameObject[] _boltViews;
        GameObject[] _towerViews;
        int[] _towerViewKind;
        int _selectedTower = -1;
        float _resultsAt = -1f;
        int _nextBurst;
        int _routeVersion = int.MinValue;
        int _routeLayout = -1;
        int _layoutStamp;
        bool _shownCore;
        int _shownPortals;
        Transform _cameraTransform;
        Camera _camera;

        string _hint = string.Empty;
        DefensePhase _hintPhase = (DefensePhase)(-1);
        int _hintDetail = -1;

        /// <summary>Raised after anything the HUD shows has changed.</summary>
        public event Action Changed;

        public DefenseGame Game => _game;
        public DefenseConfig Config => _config;

        /// <summary>One line telling the player what to do next or what just happened.</summary>
        public string Hint => _hint;

        /// <summary>Off in tests that drive the clock themselves with <see cref="Step"/>.</summary>
        public bool AutoTick { get; set; } = true;

        /// <summary>Seconds between the end of a session and the results panel.</summary>
        public float ResultsDelay { get; set; } = ResultsDelaySeconds;

        /// <summary>The tower kind the next tap buys, or -1 when taps place the layout or zap.</summary>
        public int SelectedTower => _selectedTower;

        /// <summary>What the last finished session did to the records.</summary>
        public DefenseRecordOutcome LastOutcome { get; private set; }

        /// <summary>The local records, read on first use.</summary>
        public DefenseProgressStore Progress
        {
            get
            {
                _progress ??= new DefenseProgressStore(_progressPath ?? DefenseProgressStore.DefaultPath);
                if (_progress.Status == ProgressLoadStatus.NotLoaded) _progress.Load();
                return _progress;
            }
        }

        public AiVisionMode AiVision => Get<SettingsService>()?.Current.aiVisionMode ?? AiVisionMode.Off;

        /// <summary>Enemy views on screen now. Equals the living enemies after a frame.</summary>
        public int ShownEnemyViews
        {
            get
            {
                var n = 0;
                if (_enemyViews == null) return 0;
                for (var i = 0; i < _enemyViews.Length; i++)
                    if (_enemyViews[i] != null) n++;
                return n;
            }
        }

        /// <summary>Enemy views created so far, shown or pooled. Stays flat once the pools are warm.</summary>
        public int CreatedEnemyViews { get; private set; }

        /// <summary>The route line of a portal is showing a route (true) or a blocked straight line (false).</summary>
        public bool RouteOpenFor(int portal) => portal >= 0 && portal < _routeLines.Length && _routeLines[portal] != null && _routeLines[portal].enabled &&
                                                _routeLines[portal].positionCount > 2 || (_routeLines[portal] != null && _routeLines[portal].enabled && _routes[portal].Count > 0);

        /// <summary>For tests and generators: sets what the scene would otherwise serialize. Call before enabling.</summary>
        public void Configure(DefenseConfig config, GameObject corePrefab = null, GameObject portalPrefab = null, GameObject boltPrefab = null,
            GameObject burstPrefab = null, Material routeMaterial = null)
        {
            _config = config;
            _corePrefab = corePrefab;
            _portalPrefab = portalPrefab;
            _boltPrefab = boltPrefab;
            _burstPrefab = burstPrefab;
            _routeMaterial = routeMaterial;
        }

        /// <summary>For tests: keep the records in this file instead of the app's private storage. Call before use.</summary>
        public void ConfigureProgress(string path)
        {
            _progressPath = path;
            _progress = null;
        }

        void OnEnable()
        {
            if (_config == null)
            {
                Log.Error(LogCategory.Game, "defense controller has no content (DefenseConfig); the mode cannot run");
                enabled = false;
                return;
            }

            if (_game == null)
            {
                _game = new DefenseGame(_config, null, _cover);
                CreateViews();
            }

            _game.Changed += OnGameChanged;
            _game.EnemyRemoved += OnEnemyRemoved;
            _game.ProjectileEnded += OnProjectileEnded;
            _game.ProjectileFired += OnProjectileFired;
            _game.SessionEnded += OnSessionEnded;
            _game.Field = Get<INavigationField>();
            _ = Progress;
            ConnectInput();
            RefreshHint(true);
        }

        void OnDisable()
        {
            if (_input != null) _input.Gesture -= OnGesture;
            _input = null;
            if (_game == null) return;
            _game.Changed -= OnGameChanged;
            _game.EnemyRemoved -= OnEnemyRemoved;
            _game.ProjectileEnded -= OnProjectileEnded;
            _game.ProjectileFired -= OnProjectileFired;
            _game.SessionEnded -= OnSessionEnded;
        }

        void Update()
        {
            if (_game == null) return;
            ConnectInput();
            _game.Field = Get<INavigationField>();
            FollowBoundTowers();
            if (AutoTick && Playing) _game.Tick(Time.deltaTime);
            if (_resultsAt >= 0f && Time.time >= _resultsAt) ShowResults();
        }

        void LateUpdate()
        {
            if (_game == null) return;
            SyncViews();
            SyncRoutes();
        }

        // ---- Actions (buttons, gestures and tests) ----

        /// <summary>Advances the game by one step on the caller's clock. Tests use it with AutoTick off.</summary>
        public void Step(float dt)
        {
            if (_game == null) return;
            _game.Field = Get<INavigationField>();
            FollowBoundTowers();
            _game.Tick(dt);
        }

        /// <summary>
        /// A tap: buys the selected tower; otherwise places the Core or a portal before the first wave and zaps during
        /// a wave.
        /// </summary>
        public bool TapAt(Vector2 screenPoint)
        {
            if (_game == null) return false;
            if (_selectedTower >= 0 && _game.CanBuildTowers) return PlaceTowerAtScreen(screenPoint);
            switch (_game.Phase)
            {
                case DefensePhase.Setup:
                case DefensePhase.Ready:
                    return PlaceAtScreen(screenPoint);
                case DefensePhase.Wave:
                    return ZapAtScreen(screenPoint);
                default:
                    return false;
            }
        }

        public PlacementResult PlaceCoreAt(Vector3 point)
        {
            if (_game == null) return PlacementResult.NotNow;
            _game.Field = Get<INavigationField>();
            var result = _game.PlaceCore(point);
            if (result != PlacementResult.Ok) SetHint(PlacementMessage(result, "Core"));
            else Sounds.Play(SoundId.Place);
            return result;
        }

        public PlacementResult PlacePortalAt(Vector3 point)
        {
            if (_game == null) return PlacementResult.NotNow;
            _game.Field = Get<INavigationField>();
            var result = _game.PlacePortal(point);
            if (result == PlacementResult.Ok) Sounds.Play(SoundId.Place);
            if (result != PlacementResult.Ok) SetHint(PlacementMessage(result, "portal"));
            else if (!_game.HasRoute(_game.PortalCount - 1))
                SetHint("Real objects block this portal's way to the Core. Its enemies will wait until you open a path.");
            return result;
        }

        /// <summary>Selects a tower kind for the next tap, or clears the selection when it is already selected.</summary>
        public void SelectTower(int kindIndex)
        {
            if (_game == null) return;
            var next = kindIndex == _selectedTower || kindIndex < 0 || kindIndex >= _config.Towers.Count ? -1 : kindIndex;
            if (next == _selectedTower) return;
            _selectedTower = next;
            if (next >= 0)
            {
                var kind = _config.Towers[next];
                SetHint(_game.CanAfford(next)
                    ? $"Tap the {PlaySpace.Surface} or the top of a real object to build a {kind.DisplayName} ({kind.Cost} coins)."
                    : $"A {kind.DisplayName} costs {kind.Cost} coins. Kill enemies to earn more.");
            }
            else
            {
                RefreshHint(true);
            }

            Changed?.Invoke();
        }

        /// <summary>Buys the selected tower where the screen point lands: on a real object's top or on the desk.</summary>
        public bool PlaceTowerAtScreen(Vector2 screenPoint)
        {
            if (_game == null || _selectedTower < 0) return false;
            var cam = ViewCamera();
            var world = Get<IRealityWorld>();
            if (cam != null && world != null && TryPickObject(world, cam.ScreenPointToRay(screenPoint), _objects, out var id, out var top))
                return PlaceTowerAt(_selectedTower, top, id) == PlacementResult.Ok;

            var planes = Get<IPlaneProvider>();
            if (planes == null || !planes.TryRaycast(screenPoint, out var hit))
            {
                SetHint($"No {PlaySpace.Surface} there yet. Scan the {PlaySpace.Surface} slowly, then tap it.");
                return false;
            }

            return PlaceTowerAt(_selectedTower, hit.Pose.position) == PlacementResult.Ok;
        }

        /// <summary>Buys a tower of the kind at the point; on a real object when the id is not -1. Clears the selection on success.</summary>
        public PlacementResult PlaceTowerAt(int kindIndex, Vector3 point, int boundObjectId = -1)
        {
            if (_game == null) return PlacementResult.NotNow;
            _game.Field = Get<INavigationField>();
            var result = _game.PlaceTower(kindIndex, point, boundObjectId);
            if (result != PlacementResult.Ok)
            {
                SetHint(PlacementMessage(result, "tower"));
                return result;
            }

            _selectedTower = -1;
            Sounds.Play(SoundId.Place);
            RefreshHint(true);
            Changed?.Invoke();
            return result;
        }

        /// <summary>
        /// The real object the ray hits first, with the middle of its top face. Uses the world model's boxes, so it
        /// works for marker card blocks, marked blocks and detected objects alike. Allocates nothing.
        /// </summary>
        public static bool TryPickObject(IRealityWorld world, Ray ray, List<RealWorldObjectEntity> scratch, out int stableId, out Vector3 top)
        {
            stableId = -1;
            top = default;
            if (world == null) return false;
            scratch.Clear();
            var objects = world.Objects;
            var best = float.MaxValue;
            for (var i = 0; i < objects.Count; i++)
            {
                var o = objects[i];
                if (o == null || !Placeable(o.State)) continue;
                var inverse = Quaternion.Inverse(o.Rotation);
                var origin = inverse * (ray.origin - o.Position);
                var direction = inverse * ray.direction;
                if (!RayBox(origin, direction, o.Extents * 0.5f, out var distance) || distance >= best) continue;
                best = distance;
                stableId = o.StableId;
                top = TopOf(o);
            }

            return stableId >= 0;
        }

        /// <summary>The middle of the object's top face, where a tower on it stands.</summary>
        public static Vector3 TopOf(RealWorldObjectEntity o) => o.Position + Vector3.up * (o.Extents.y * 0.5f);

        static bool Placeable(ObjectState state) => state == ObjectState.TrackedStatic || state == ObjectState.TrackedMoving || state == ObjectState.Occluded ||
                                                    state == ObjectState.Dormant;

        /// <summary>Slab test of a ray against a box centred on the origin. The distance is along the ray.</summary>
        static bool RayBox(Vector3 origin, Vector3 direction, Vector3 half, out float distance)
        {
            var near = 0f;
            var far = float.MaxValue;
            distance = 0f;
            for (var axis = 0; axis < 3; axis++)
            {
                var o = origin[axis];
                var d = direction[axis];
                var h = half[axis];
                if (Mathf.Abs(d) < 1e-8f)
                {
                    if (o < -h || o > h) return false;
                    continue;
                }

                var t1 = (-h - o) / d;
                var t2 = (h - o) / d;
                if (t1 > t2) (t1, t2) = (t2, t1);
                near = Mathf.Max(near, t1);
                far = Mathf.Min(far, t2);
                if (near > far) return false;
            }

            distance = near;
            return true;
        }

        /// <summary>Moves every tower that stands on a real object to that object's top. A lost object leaves its tower where it was.</summary>
        void FollowBoundTowers()
        {
            if (_game.TowerCount == 0) return;
            var world = Get<IRealityWorld>();
            if (world == null) return;
            var towers = _game.Towers;
            for (var i = 0; i < towers.Count; i++)
            {
                var t = towers[i];
                if (!t.Active || !t.IsBound || !world.TryGetObject(t.BoundObjectId, out var o) || o == null || !Placeable(o.State)) continue;
                _game.MoveTower(i, TopOf(o));
            }
        }

        /// <summary>Zaps the enemy nearest the screen point, or the desk where it points.</summary>
        public bool ZapAtScreen(Vector2 screenPoint)
        {
            if (_game == null || !_game.ZapReady) return false;
            var cam = ViewCamera();
            if (cam != null)
            {
                var slot = PickEnemy(cam, screenPoint);
                if (slot >= 0) return _game.ZapEnemy(slot);
            }

            var planes = Get<IPlaneProvider>();
            return planes != null && planes.TryRaycast(screenPoint, out var hit) && _game.ZapPoint(hit.Pose.position);
        }

        /// <summary>The Start button: starts wave 1 when ready, or the next wave during the countdown.</summary>
        public bool StartOrNextWave()
        {
            if (_game == null) return false;
            return _game.Phase == DefensePhase.Intermission ? _game.StartNextWave() : _game.StartGame();
        }

        /// <summary>Plays again on the same layout, without resetting the app or the AR session.</summary>
        public void Restart()
        {
            if (_game == null) return;
            _resultsAt = -1f;
            _selectedTower = -1;
            _game.Restart();
            RefreshHint(true);
        }

        /// <summary>Removes the Core and the portals so they can be placed again.</summary>
        public void NewLayout()
        {
            if (_game == null) return;
            _resultsAt = -1f;
            _selectedTower = -1;
            _game.ClearLayout();
            RefreshHint(true);
        }

        public void CycleAiVision()
        {
            var settings = Get<SettingsService>();
            if (settings == null) return;
            settings.Update(s => s.aiVisionMode = (AiVisionMode)(((int)s.aiVisionMode + 1) % 4));
            Changed?.Invoke();
        }

        // ---- Game events ----

        void OnGameChanged()
        {
            if (_game.HasCore != _shownCore || _game.PortalCount != _shownPortals)
            {
                _shownCore = _game.HasCore;
                _shownPortals = _game.PortalCount;
                _layoutStamp++;
            }

            RefreshHint(false);
            Changed?.Invoke();
        }

        void OnEnemyRemoved(DefenseEnemy e, EnemyRemoval reason)
        {
            if (reason == EnemyRemoval.Killed) PlayBurst(e.Position, 0.06f + e.Radius * 2f, KillFlash);
            else if (reason == EnemyRemoval.ReachedCore) PlayBurst(_game.CorePosition, 0.16f, CoreFlash);
        }

        static void OnProjectileFired(DefenseProjectile p) => Sounds.Play(SoundId.Fire);

        void OnProjectileEnded(DefenseProjectile p, ProjectileEnd end)
        {
            if (end == ProjectileEnd.Hit) Sounds.Play(SoundId.Hit);
            if (end == ProjectileEnd.Hit) PlayBurst(p.Position, Mathf.Max(0.03f, p.SplashRadius * 2f), HitFlash);
            else if (end == ProjectileEnd.Blocked) PlayBurst(p.Position, 0.03f, CoverFlash);
        }

        void OnSessionEnded(DefenseResult result)
        {
            LastOutcome = Progress.Record(result);
            var best = Progress.Current;
            Log.Info(LogCategory.Game, $"defense records: best wave {best.bestWave}{(best.bestWaveWon ? " (won)" : string.Empty)}, best score {best.bestScore}, games {best.gamesPlayed}, saved {LastOutcome.Saved}");
            _selectedTower = -1;
            _resultsAt = Time.time + Mathf.Max(0f, ResultsDelay);
            Sounds.Play(result.Won ? SoundId.Win : SoundId.Lose);
        }

        /// <summary>Fills the shared results panel and opens it.</summary>
        void ShowResults()
        {
            _resultsAt = -1f;
            var r = _game.LastResult;
            var best = Progress.Current;
            var headline = r.Won ? "The Core held!" : "The Core fell";
            var details = $"Waves survived {r.WavesSurvived}/{r.WaveCount}   Score {r.Score}\n" +
                          $"Kills {r.Kills}   Leaks {r.Leaks}   Towers {_game.TowerCount}\n" +
                          (LastOutcome.NewBestScore ? "New best score!" : $"Best score {best.bestScore}");
            var results = Get<ModeResults>();
            results?.Set(headline, details);
            Get<AppFlow>()?.ShowResults();
        }

        // ---- Gestures ----

        void OnGesture(InteractionEvent e)
        {
            if (!Playing || e.Kind != GestureKind.Select) return;
            var marking = Get<MarkingState>();
            if (marking != null && marking.Active) return;
            TapAt(e.Position);
        }

        void ConnectInput()
        {
            var input = Get<IInteractionInput>();
            if (ReferenceEquals(input, _input)) return;
            if (_input != null) _input.Gesture -= OnGesture;
            _input = input;
            if (_input != null) _input.Gesture += OnGesture;
        }

        bool PlaceAtScreen(Vector2 screenPoint)
        {
            var planes = Get<IPlaneProvider>();
            if (planes == null || !planes.TryRaycast(screenPoint, out var hit))
            {
                SetHint($"No {PlaySpace.Surface} there yet. Scan the {PlaySpace.Surface} slowly, then tap it.");
                return false;
            }

            var point = hit.Pose.position;
            return (_game.HasCore ? PlacePortalAt(point) : PlaceCoreAt(point)) == PlacementResult.Ok;
        }

        int PickEnemy(Camera cam, Vector2 screenPoint)
        {
            var dpi = Screen.dpi;
            var radius = PickRadiusPoints * (dpi > 1f ? dpi / 160f : 1f);
            var best = -1;
            var bestDistance = radius * radius;
            var enemies = _game.Enemies;
            for (var i = 0; i < enemies.Count; i++)
            {
                var e = enemies[i];
                if (!e.Active) continue;
                var screen = cam.WorldToScreenPoint(e.Center);
                if (screen.z <= 0f) continue;
                var dx = screen.x - screenPoint.x;
                var dy = screen.y - screenPoint.y;
                var d = dx * dx + dy * dy;
                if (d >= bestDistance) continue;
                best = i;
                bestDistance = d;
            }

            return best;
        }

        // ---- Hints ----

        /// <summary>Sets the default hint when the situation changed; a placement message stays until then.</summary>
        void RefreshHint(bool force)
        {
            var phase = _game.Phase;
            var detail = HintDetail();
            if (!force && phase == _hintPhase && detail == _hintDetail) return;
            _hintPhase = phase;
            _hintDetail = detail;
            SetHint(DefaultHint());
        }

        int HintDetail()
        {
            switch (_game.Phase)
            {
                case DefensePhase.Setup:
                case DefensePhase.Ready:
                    return (_game.HasCore ? 1 : 0) + _game.PortalCount * 2;
                case DefensePhase.Wave:
                    return _game.Wave * 2 + (_game.WaitingCount > 0 ? 1 : 0);
                case DefensePhase.Intermission:
                    return Mathf.CeilToInt(_game.IntermissionLeft);
                default:
                    return _game.Wave;
            }
        }

        string DefaultHint()
        {
            switch (_game.Phase)
            {
                case DefensePhase.Setup:
                    return !_game.HasCore
                        ? $"Scan the {PlaySpace.Surface}, then tap open {PlaySpace.Surface} to place the Core."
                        : $"Tap the {PlaySpace.Surface} at least {PlaySpace.Centimeters(_config.MinPortalDistance)} cm from the Core to place a spawn portal.";
                case DefensePhase.Ready:
                    return _game.PortalCount < DefenseGame.MaxPortals
                        ? $"Buy towers, then tap Start. Tapping the {PlaySpace.Surface} adds a second portal."
                        : "Buy towers, then tap Start. Tap enemies to zap them; move real objects to block their way.";
                case DefensePhase.Wave:
                    return _game.WaitingCount > 0
                        ? "Real objects block every way to the Core, so enemies wait. Zap them, or open a path."
                        : $"Wave {_game.Wave} of {_game.WaveCount}: tap enemies to zap them before they reach the Core.";
                case DefensePhase.Intermission:
                    return $"Wave {_game.Wave} cleared. Next wave in {Mathf.CeilToInt(_game.IntermissionLeft)} s, or tap Next wave.";
                case DefensePhase.Won:
                    return $"All {_game.WaveCount} waves survived!";
                default:
                    return $"The Core fell in wave {_game.Wave}.";
            }
        }

        string PlacementMessage(PlacementResult result, string what)
        {
            switch (result)
            {
                case PlacementResult.NoSurface:
                    return $"The {PlaySpace.Surface} is not scanned yet. Move the phone slowly over it.";
                case PlacementResult.Blocked:
                    return $"A real object covers that spot. Put the {what} on open {PlaySpace.Surface}.";
                case PlacementResult.TooClose when what == "tower":
                    return $"Too close. Towers need {PlaySpace.Centimeters(_config.TowerSpacing)} cm from each other, the Core and the portals.";
                case PlacementResult.Full when what == "tower":
                    return "Every tower slot is used.";
                case PlacementResult.TooClose:
                    return $"Too close. Portals need {PlaySpace.Centimeters(_config.MinPortalDistance)} cm from the Core and {PlaySpace.Centimeters(_config.MinPortalSpacing)} cm from each other.";
                case PlacementResult.Full:
                    return "Both portals are placed. Tap Start.";
                case PlacementResult.NoCore:
                    return "Place the Core first.";
                case PlacementResult.AlreadyPlaced:
                    return "The Core is placed. Tap New layout to move it.";
                case PlacementResult.NoCoins:
                    return "Not enough coins. Kill enemies or clear a wave to earn more.";
                case PlacementResult.NotNow:
                    return what == "tower" ? "Place the Core and a portal first." : "The layout can change only before the first wave.";
                default:
                    return DefaultHint();
            }
        }

        void SetHint(string hint)
        {
            hint ??= string.Empty;
            if (string.Equals(hint, _hint, StringComparison.Ordinal)) return;
            _hint = hint;
            Changed?.Invoke();
        }

        // ---- Views ----

        void CreateViews()
        {
            _actors = new GameObject("DefenseActors").transform;
            _actors.SetParent(transform, false);

            var archetypes = _config.Archetypes;
            _freeEnemyViews = new List<EnemyView>[archetypes.Count];
            for (var a = 0; a < archetypes.Count; a++)
            {
                var peak = archetypes[a] != null ? _config.PeakCountOf(archetypes[a]) : 0;
                _freeEnemyViews[a] = new List<EnemyView>(Mathf.Max(peak, 4));
                for (var k = 0; k < peak; k++)
                {
                    var view = CreateEnemyView(archetypes[a]);
                    view.gameObject.SetActive(false);
                    _freeEnemyViews[a].Add(view);
                }
            }

            _enemyViews = new EnemyView[_config.MaxEnemies];
            _enemyViewGeneration = new int[_config.MaxEnemies];
            _boltViews = new GameObject[_config.MaxProjectiles];
            for (var i = 0; i < Mathf.Min(BoltPrewarm, _boltViews.Length); i++) _boltViews[i] = CreateBoltView();
            _towerViews = new GameObject[Mathf.Max(1, _config.MaxTowers)];
            _towerViewKind = new int[_towerViews.Length];

            for (var i = 0; i < BurstCount; i++) _bursts[i] = CreateBurstView();

            _coreView = Spawn(_corePrefab, "Core", PrimitiveType.Cylinder, new Vector3(0.06f, 0.04f, 0.06f));
            _coreBar = _coreView.GetComponentInChildren<DefenseHealthBar>(true);
            for (var i = 0; i < _portalViews.Length; i++) _portalViews[i] = Spawn(_portalPrefab, "Portal" + (i + 1), PrimitiveType.Cylinder, new Vector3(0.08f, 0.005f, 0.08f));

            for (var i = 0; i < _routeLines.Length; i++)
            {
                var go = new GameObject("Route" + (i + 1));
                go.transform.SetParent(_actors, false);
                var line = go.AddComponent<LineRenderer>();
                line.useWorldSpace = true;
                line.widthMultiplier = RouteWidth;
                line.positionCount = 0;
                line.numCapVertices = 2;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
                if (_routeMaterial != null) line.sharedMaterial = _routeMaterial;
                line.enabled = false;
                _routeLines[i] = line;
            }
        }

        GameObject Spawn(GameObject prefab, string name, PrimitiveType fallback, Vector3 fallbackScale)
        {
            GameObject go;
            if (prefab != null)
            {
                go = Instantiate(prefab, _actors);
            }
            else
            {
                // Without art the game still runs and stays visible: a plain primitive without a collider.
                go = GameObject.CreatePrimitive(fallback);
                Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(_actors, false);
                go.transform.localScale = fallbackScale;
            }

            go.name = name;
            go.SetActive(false);
            return go;
        }

        EnemyView CreateEnemyView(EnemyArchetype archetype)
        {
            var go = Spawn(archetype != null ? archetype.Prefab : null, "Enemy_" + (archetype != null ? archetype.Id : "unknown"), PrimitiveType.Sphere,
                Vector3.one * (archetype != null ? archetype.Radius * 2f : 0.04f));
            var view = go.GetComponent<EnemyView>();
            if (view == null) view = go.AddComponent<EnemyView>();
            view.Archetype = archetype;
            CreatedEnemyViews++;
            return view;
        }

        GameObject CreateTowerView(TowerKind kind)
        {
            var go = Spawn(kind != null ? kind.Prefab : null, "Tower_" + (kind != null ? kind.Id : "unknown"), PrimitiveType.Cylinder, new Vector3(0.03f, 0.02f, 0.03f));
            if (kind != null && kind.Prefab == null)
            {
                var renderer = go.GetComponent<Renderer>();
                if (renderer != null) renderer.material.color = kind.Color;
            }

            return go;
        }

        GameObject CreateBoltView() => Spawn(_boltPrefab, "Bolt", PrimitiveType.Sphere, Vector3.one * 0.015f);

        BurstView CreateBurstView()
        {
            var go = Spawn(_burstPrefab, "Burst", PrimitiveType.Cylinder, Vector3.one * 0.05f);
            var burst = go.GetComponent<BurstView>();
            if (burst == null)
            {
                burst = go.AddComponent<BurstView>();
                burst.Configure(go.GetComponentInChildren<Renderer>(), 0.3f);
            }

            return burst;
        }

        EnemyView AcquireEnemyView(EnemyArchetype archetype)
        {
            var index = IndexOf(archetype);
            if (index >= 0)
            {
                var free = _freeEnemyViews[index];
                if (free.Count > 0)
                {
                    var last = free[free.Count - 1];
                    free.RemoveAt(free.Count - 1);
                    if (last != null) return last;
                }
            }

            return CreateEnemyView(archetype);
        }

        void ReleaseEnemyView(int slot)
        {
            var view = _enemyViews[slot];
            _enemyViews[slot] = null;
            if (view == null) return;
            view.gameObject.SetActive(false);
            var index = IndexOf(view.Archetype);
            if (index >= 0) _freeEnemyViews[index].Add(view);
            else Destroy(view.gameObject);
        }

        int IndexOf(EnemyArchetype archetype)
        {
            var archetypes = _config.Archetypes;
            for (var i = 0; i < archetypes.Count; i++)
                if (ReferenceEquals(archetypes[i], archetype)) return i;
            return -1;
        }

        void SyncViews()
        {
            var cam = ViewCamera();
            var facing = cam != null ? cam.transform.rotation : Quaternion.identity;

            var enemies = _game.Enemies;
            for (var i = 0; i < enemies.Count; i++)
            {
                var e = enemies[i];
                var view = _enemyViews[i];
                if (!e.Active)
                {
                    if (view != null) ReleaseEnemyView(i);
                    continue;
                }

                if (view != null && _enemyViewGeneration[i] != e.Generation)
                {
                    ReleaseEnemyView(i);
                    view = null;
                }

                if (view == null)
                {
                    view = AcquireEnemyView(e.Archetype);
                    _enemyViews[i] = view;
                    _enemyViewGeneration[i] = e.Generation;
                    view.gameObject.SetActive(true);
                }

                view.Show(e.Position, e.Heading, e.HealthFraction, e.State == EnemyMoveState.Waiting, facing);
            }

            var projectiles = _game.Projectiles;
            for (var i = 0; i < projectiles.Count; i++)
            {
                var p = projectiles[i];
                var view = _boltViews[i];
                if (!p.Active)
                {
                    if (view != null && view.activeSelf) view.SetActive(false);
                    continue;
                }

                if (view == null) _boltViews[i] = view = CreateBoltView();
                view.transform.position = p.Position;
                if (!view.activeSelf) view.SetActive(true);
            }

            var towers = _game.Towers;
            for (var i = 0; i < towers.Count && i < _towerViews.Length; i++)
            {
                var t = towers[i];
                var view = _towerViews[i];
                if (!t.Active)
                {
                    SetActive(view, false);
                    continue;
                }

                if (view != null && _towerViewKind[i] != t.KindIndex)
                {
                    Destroy(view);
                    view = null;
                }

                if (view == null)
                {
                    _towerViews[i] = view = CreateTowerView(t.Kind);
                    _towerViewKind[i] = t.KindIndex;
                }

                view.transform.position = t.Position;
                SetActive(view, true);
            }

            SetActive(_coreView, _game.HasCore);
            if (_game.HasCore)
            {
                _coreView.transform.position = _game.CorePosition;
                if (_coreBar != null)
                {
                    _coreBar.Set(_game.CoreMaxHealth > 0f ? _game.CoreHealth / _game.CoreMaxHealth : 0f);
                    _coreBar.transform.rotation = facing;
                }
            }

            for (var i = 0; i < _portalViews.Length; i++)
            {
                var shown = i < _game.PortalCount;
                SetActive(_portalViews[i], shown);
                if (!shown) continue;
                var portal = _game.Portal(i);
                var toCore = _game.CorePosition - portal;
                toCore.y = 0f;
                _portalViews[i].transform.SetPositionAndRotation(portal, toCore.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(toCore) : Quaternion.identity);
            }
        }

        /// <summary>
        /// The route each portal's enemies will take, drawn on the desk: blue where a route exists, a red straight line
        /// when real objects block every way. Recomputed only when the navigation field or the layout changed.
        /// </summary>
        void SyncRoutes()
        {
            var field = _game.Field;
            var phase = _game.Phase;
            var show = field != null && field.IsReady && _game.HasLayout &&
                       (phase == DefensePhase.Ready || phase == DefensePhase.Wave || phase == DefensePhase.Intermission);
            if (!show)
            {
                for (var i = 0; i < _routeLines.Length; i++)
                    if (_routeLines[i] != null && _routeLines[i].enabled) _routeLines[i].enabled = false;
                _routeVersion = int.MinValue;
                return;
            }

            if (field.Version == _routeVersion && _routeLayout == _layoutStamp) return;
            _routeVersion = field.Version;
            _routeLayout = _layoutStamp;

            for (var p = 0; p < _routeLines.Length; p++)
            {
                var line = _routeLines[p];
                if (line == null) continue;
                if (p >= _game.PortalCount)
                {
                    line.enabled = false;
                    continue;
                }

                var route = _routes[p];
                var found = field.RequestPath(_game.Portal(p), _game.CorePosition, route) == PathResult.Found && route.Count > 1;
                if (!found)
                {
                    route.Clear();
                    route.Add(_game.Portal(p));
                    route.Add(_game.CorePosition);
                }

                line.positionCount = route.Count;
                for (var i = 0; i < route.Count; i++) line.SetPosition(i, route[i] + Vector3.up * RouteLift);
                var color = found ? RouteOpen : RouteBlocked;
                line.startColor = color;
                line.endColor = color;
                line.enabled = true;
                if (!found) route.Clear();
            }
        }

        void PlayBurst(Vector3 position, float size, Color color)
        {
            var burst = _bursts[_nextBurst];
            _nextBurst = (_nextBurst + 1) % _bursts.Length;
            if (burst != null) burst.Play(position, size, color);
        }

        static void SetActive(GameObject go, bool active)
        {
            if (go != null && go.activeSelf != active) go.SetActive(active);
        }

        // ---- Helpers ----

        bool Playing
        {
            get
            {
                var flow = Get<AppFlow>();
                return flow == null || flow.State == AppState.ModePlaying;
            }
        }

        static T Get<T>() where T : class => Services.Current.TryGet<T>(out var service) ? service : null;

        Camera ViewCamera()
        {
            var provider = Get<ICameraProvider>();
            var t = provider != null && provider.HasCamera ? provider.CameraTransform : null;
            if (t == null)
            {
                if (_camera == null || _cameraTransform != null)
                {
                    _camera = Camera.main;
                    _cameraTransform = null;
                }

                return _camera;
            }

            if (!ReferenceEquals(t, _cameraTransform) || _camera == null)
            {
                _cameraTransform = t;
                _camera = t.GetComponent<Camera>();
                if (_camera == null) _camera = Camera.main;
            }

            return _camera;
        }
    }
}
