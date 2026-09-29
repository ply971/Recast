using System.Collections;
using System.Collections.Generic;
using UnityEngine.SceneManagement;

namespace RealityForge.Tests.PlayMode
{
    /// <summary>Leaves an empty world behind, so objects from one test's scenes never serve the next test.</summary>
    static class TestScenes
    {
        static int _counter;

        public static IEnumerator UnloadAll()
        {
            var empty = SceneManager.CreateScene("TestEmpty" + (++_counter));
            SceneManager.SetActiveScene(empty);

            var others = new List<Scene>();
            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var s = SceneManager.GetSceneAt(i);
                if (s != empty && s.isLoaded) others.Add(s);
            }

            foreach (var s in others)
            {
                var op = SceneManager.UnloadSceneAsync(s);
                if (op != null) yield return op;
            }
        }
    }
}
