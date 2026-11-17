using System;
using System.Collections.Generic;
using RealityForge.Core;
using UnityEngine;

namespace RealityForge.Gameplay.TinyWorld
{
    /// <summary>
    /// The Tiny World level in the scene (S7-T02). Once the player has put down the robot and the flag, energy cells
    /// appear between them. The robot fetches the nearest cell, then the next, then walks to the flag. Real objects and
    /// marked blocks are in the way; moving them opens shorter routes. Reaching the flag ends the level with stars for
    /// finishing, for every cell and for beating par, and shows the results panel.
    /// </summary>
    [DefaultExecutionOrder(120)]
    public sealed class TinyWorldMission : MonoBehaviour
    {
        const float ResultsDelaySeconds = 1.5f;
        const float DetourMatchDistance = 0.1f;

        [SerializeField] TinyWorldController _controller;

        readonly List<GameObject> _cells = new List<GameObject>(8);
        TinyWorldLevel _level;
        float _finishedAt = -1f;
        bool _resultsShown;

        public TinyWorldLevel Level => _level;

        /// <summary>Raised when the status line (cells, time) may have changed.</summary>
        public event Action Changed;

        /// <summary>Seconds from reaching the flag to the results panel. Tests shorten it.</summary>
        public float ResultsDelay { get; set; } = ResultsDelaySeconds;

        public string Status
        {
            get
            {
                if (_level == null || _level.Phase == TinyWorldPhase.Setup) return string.Empty;
                return "Energy " + _level.Collected + "/" + _level.PickupTotal + "   " + TinyWorldLevel.FormatTime(_level.Elapsed);
            }
        }

        public void SetController(TinyWorldController controller)
        {
            Unhook();
            _controller = controller;
            Hook();
        }

        void OnEnable()
        {
            var config = _controller != null ? _controller.Config : null;
            _level = new TinyWorldLevel(config != null ? config.Level : null);
            _level.PickupCollected += OnCollected;
            _finishedAt = -1f;
            _resultsShown = false;
            Hook();
        }

        void OnDisable()
        {
            Unhook();
            if (_level != null) _level.PickupCollected -= OnCollected;
            for (var i = 0; i < _cells.Count; i++)
                if (_cells[i] != null) Destroy(_cells[i]);
            _cells.Clear();
        }

        /// <summary>Back to setup: cells removed, a fresh level, taps place the robot and flag again.</summary>
        public void ResetLevel()
        {
            if (_level != null) _level.PickupCollected -= OnCollected;
            for (var i = 0; i < _cells.Count; i++)
                if (_cells[i] != null) Destroy(_cells[i]);
            _cells.Clear();
            var config = _controller != null ? _controller.Config : null;
            _level = new TinyWorldLevel(config != null ? config.Level : null);
            _level.PickupCollected += OnCollected;
            _finishedAt = -1f;
            _resultsShown = false;
            if (_controller != null) _controller.PlacementEnabled = true;
            Changed?.Invoke();
        }

        void Hook()
        {
            if (_controller == null || !isActiveAndEnabled) return;
            _controller.RobotArrived += OnArrived;
            _controller.DetourReached += OnDetourReached;
        }

        void Unhook()
        {
            if (_controller == null) return;
            _controller.RobotArrived -= OnArrived;
            _controller.DetourReached -= OnDetourReached;
        }

        void Update()
        {
            if (_controller == null || _level == null) return;
            switch (_level.Phase)
            {
                case TinyWorldPhase.Setup:
                    if (_controller.HasRobot && _controller.HasGoal) Begin();
                    break;
                case TinyWorldPhase.Playing:
                    var before = Mathf.FloorToInt(_level.Elapsed);
                    _level.Tick(Time.deltaTime, _controller.RobotPosition);
                    if (Mathf.FloorToInt(_level.Elapsed) != before) Changed?.Invoke();
                    AnimateCells();
                    break;
                case TinyWorldPhase.Finished:
                    if (!_resultsShown && Time.time - _finishedAt >= ResultsDelay) ShowResults();
                    break;
            }
        }

        void Begin()
        {
            _level.Begin(_controller.RobotPosition, _controller.GoalPosition, _controller.IsFree);
            _controller.PlacementEnabled = false;
            SpawnCells();
            Log.Info(LogCategory.Game, "tiny world level started with " + _level.PickupTotal + " energy cells");
            Route();
            Changed?.Invoke();
        }

        /// <summary>Sends the robot to the nearest cell left, or to the flag when none is left.</summary>
        void Route()
        {
            var next = _level.NextPickup(_controller.RobotPosition);
            if (next >= 0) _controller.SendRobotTo(_level.Pickups[next]);
            else _controller.CancelDetour();
        }

        void OnCollected(int index)
        {
            if (index < _cells.Count && _cells[index] != null) _cells[index].SetActive(false);
            Log.Info(LogCategory.Game, "tiny world energy " + _level.Collected + "/" + _level.PickupTotal);
            Route();
            Changed?.Invoke();
        }

        void OnDetourReached(Vector3 point)
        {
            if (_level.Phase != TinyWorldPhase.Playing) return;

            // The arrive radius can be wider than the pickup radius; arriving at a cell collects it.
            var index = _level.PickupNear(point, DetourMatchDistance);
            if (!_level.Collect(index)) Route();
        }

        void OnArrived()
        {
            if (_level.Phase != TinyWorldPhase.Playing) return;
            _level.ReachFlag();
            _finishedAt = Time.time;
            Log.Info(LogCategory.Game, $"tiny world finished in {_level.Elapsed:F1}s with {_level.Collected}/{_level.PickupTotal} energy, {_level.Stars} stars");
            Changed?.Invoke();
        }

        void ShowResults()
        {
            _resultsShown = true;
            Sounds.Play(SoundId.Win);
            // Words, not "***": the bundled font has no star glyph on every phone (S7-T07 quality tour).
            var stars = _level.Stars + (_level.Stars == 1 ? " star" : " stars") + " of 3";
            var details = stars + "\nEnergy  " + _level.Collected + "/" + _level.PickupTotal + "\nTime  " + TinyWorldLevel.FormatTime(_level.Elapsed)
                          + "  (par " + TinyWorldLevel.FormatTime(_level.Rules.ParSeconds) + ")";
            if (Services.Current.TryGet(out ModeResults results)) results.Set("The robot made it!", details);
            if (Services.Current.TryGet(out AppFlow flow)) flow.ShowResults();
        }

        void SpawnCells()
        {
            var config = _controller.Config;
            for (var i = 0; i < _level.PickupTotal; i++)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "EnergyCell" + i;
                Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(transform, false);
                go.transform.localScale = Vector3.one * 0.03f;
                go.transform.position = _level.Pickups[i] + Vector3.up * 0.03f;
                if (config != null && config.PickupMaterial != null) go.GetComponent<Renderer>().sharedMaterial = config.PickupMaterial;
                _cells.Add(go);
            }
        }

        void AnimateCells()
        {
            var bob = Mathf.Sin(Time.time * 3f) * 0.008f;
            for (var i = 0; i < _cells.Count; i++)
            {
                var c = _cells[i];
                if (c == null || !c.activeSelf) continue;
                c.transform.position = _level.Pickups[i] + Vector3.up * (0.03f + bob);
                c.transform.Rotate(0f, 90f * Time.deltaTime, 0f);
            }
        }
    }
}
