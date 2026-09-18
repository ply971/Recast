using System;
using RealityForge.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RealityForge.Bootstrap
{
    /// <summary>
    /// Swaps additive scenes: the main menu scene or exactly one mode scene at a time.
    /// The persistent Bootstrap scene holds the app services and is never unloaded.
    /// Each request unloads the current content first, then loads the next, so two modes never coexist.
    /// A request counter drops results of superseded requests.
    /// </summary>
    public sealed class SceneModeLoader : IModeLoader
    {
        public const string MenuScene = "MainMenu";

        public event Action<GameMode> Loaded;
        public event Action<GameMode, string> Failed;

        Scene _current;
        int _requestId;

        public static string SceneNameFor(GameMode mode)
        {
            switch (mode)
            {
                case GameMode.FreeBuilder: return "Mode_FreeBuilder";
                case GameMode.TinyWorld: return "Mode_TinyWorld";
                case GameMode.RealityDefense: return "Mode_RealityDefense";
                case GameMode.RealityPuzzle: return "Mode_RealityPuzzle";
                default: return MenuScene;
            }
        }

        public void LoadMode(GameMode mode) => Swap(mode, SceneNameFor(mode));

        public void LoadMenu() => Swap(GameMode.None, MenuScene);

        void Swap(GameMode mode, string sceneName)
        {
            var request = ++_requestId;

            if (!Application.CanStreamedLevelBeLoaded(sceneName))
            {
                Fail(request, mode, $"Scene '{sceneName}' is not in the build.");
                return;
            }

            var previous = _current;
            _current = default;

            if (previous.IsValid() && previous.isLoaded)
            {
                var unload = SceneManager.UnloadSceneAsync(previous);
                if (unload != null)
                {
                    unload.completed += _ => LoadNext(request, mode, sceneName);
                    return;
                }
            }

            LoadNext(request, mode, sceneName);
        }

        void LoadNext(int request, GameMode mode, string sceneName)
        {
            if (request != _requestId) return;

            var op = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Additive);
            if (op == null)
            {
                Fail(request, mode, $"Could not start loading '{sceneName}'.");
                return;
            }

            op.completed += _ =>
            {
                if (request != _requestId)
                {
                    // A newer request replaced this one while it loaded. Drop the stale scene.
                    var stale = SceneManager.GetSceneByName(sceneName);
                    if (stale.IsValid() && stale.isLoaded) SceneManager.UnloadSceneAsync(stale);
                    return;
                }

                var scene = SceneManager.GetSceneByName(sceneName);
                if (!scene.IsValid() || !scene.isLoaded)
                {
                    Fail(request, mode, $"Scene '{sceneName}' did not finish loading.");
                    return;
                }

                _current = scene;
                SceneManager.SetActiveScene(scene);
                if (mode != GameMode.None) Loaded?.Invoke(mode);
            };
        }

        void Fail(int request, GameMode mode, string error)
        {
            if (request != _requestId) return;
            Debug.LogError("[RealityForge] " + error);
            if (mode != GameMode.None) Failed?.Invoke(mode, error);
        }
    }
}
