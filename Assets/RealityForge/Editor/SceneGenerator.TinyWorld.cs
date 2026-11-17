using System;
using RealityForge.Gameplay.TinyWorld;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace RealityForge.Editor
{
    /// <summary>Tiny World's part of the mode scene (S4-T03). Called from BuildModeShell with one dispatch line.</summary>
    public static partial class SceneGenerator
    {
        /// <summary>Tiny World: the controller and level in the scene, a hint line, the level status, Reset and Mark object.</summary>
        static void BuildTinyWorld(Transform hud)
        {
            var config = AssetDatabase.LoadAssetAtPath<TinyWorldConfig>(TinyWorldAssetGenerator.ConfigPath);
            if (config == null) throw new InvalidOperationException("Tiny World config missing. Run TinyWorldAssetGenerator.BuildAll first.");

            var controller = new GameObject("TinyWorld").AddComponent<TinyWorldController>();
            Set(controller, "_config", config);
            var mission = controller.gameObject.AddComponent<TinyWorldMission>();
            Set(mission, "_controller", controller);

            var holder = new GameObject("TinyWorldViewHolder", typeof(RectTransform));
            holder.transform.SetParent(hud, false);
            Stretch((RectTransform)holder.transform);
            var view = holder.AddComponent<TinyWorldView>();
            Set(view, "_controller", controller);
            Set(view, "_mission", mission);
            Set(view, "_hint", TinyWorldHintLine(holder.transform));
            var status = UiBuilder.Label(holder.transform, "LevelStatus", "", 40, TextAnchor.UpperLeft);
            Anchor(status.rectTransform, new Vector2(0f, 1f), new Vector2(40f, -140f), new Vector2(700f, 56f));
            status.raycastTarget = false;
            Set(view, "_status", status);

            // Bottom row, left of the shell's Reset AR button.
            Set(view, "_reset", BottomButton(holder.transform, "ResetWorld", "Reset", 40f, 240f, out _));

            // Mark object (S7-T02), right of the shell's Reset AR button.
            BuildMarkTool(hud, 800f, 300f);
        }

        /// <summary>The one-line hint above the bottom row.</summary>
        static Text TinyWorldHintLine(Transform parent)
        {
            var box = UiBuilder.Box(parent, "HintBox", new Vector2(1180f, 96f), new Color(0f, 0f, 0f, 0.55f));
            Anchor(box, new Vector2(0.5f, 0f), new Vector2(0f, 150f), new Vector2(1180f, 96f));
            box.GetComponent<Image>().raycastTarget = false;
            var hint = UiBuilder.Label(box, "Hint", "", 30, TextAnchor.MiddleCenter);
            Stretch(hint.rectTransform);
            hint.rectTransform.offsetMin = new Vector2(16f, 4f);
            hint.rectTransform.offsetMax = new Vector2(-16f, -4f);
            hint.resizeTextForBestFit = true;
            hint.resizeTextMinSize = 18;
            hint.resizeTextMaxSize = 30;
            hint.raycastTarget = false;
            return hint;
        }
    }
}
