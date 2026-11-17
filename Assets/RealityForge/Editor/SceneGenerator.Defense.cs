using System;
using RealityForge.Gameplay.Defense;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace RealityForge.Editor
{
    /// <summary>Reality Defense's part of the mode scene (S7-T03). Called from BuildModeShell with one dispatch line.</summary>
    public static partial class SceneGenerator
    {
        /// <summary>
        /// Reality Defense: the controller with its content and prefabs, a hint line, the status line, Start and New
        /// layout in the bottom row, the tower buttons on the left and Mark object.
        /// </summary>
        static void BuildDefense(Transform hud)
        {
            var config = AssetDatabase.LoadAssetAtPath<DefenseConfig>(DefenseAssetGenerator.ConfigPath);
            if (config == null) throw new InvalidOperationException("Defense content missing. Run DefenseAssetGenerator.BuildAll first.");

            var controller = new GameObject("Defense").AddComponent<DefenseController>();
            Set(controller, "_config", config);
            Set(controller, "_corePrefab", AssetDatabase.LoadAssetAtPath<GameObject>(DefenseAssetGenerator.CorePrefabPath));
            Set(controller, "_portalPrefab", AssetDatabase.LoadAssetAtPath<GameObject>(DefenseAssetGenerator.PortalPrefabPath));
            Set(controller, "_boltPrefab", AssetDatabase.LoadAssetAtPath<GameObject>(DefenseAssetGenerator.BoltPrefabPath));
            Set(controller, "_burstPrefab", AssetDatabase.LoadAssetAtPath<GameObject>(DefenseAssetGenerator.BurstPrefabPath));
            Set(controller, "_routeMaterial", AssetDatabase.LoadAssetAtPath<Material>(ArAssetBuilder.DebugLineMaterialPath));

            var holder = new GameObject("DefenseViewHolder", typeof(RectTransform));
            holder.transform.SetParent(hud, false);
            Stretch((RectTransform)holder.transform);
            var view = holder.AddComponent<DefenseView>();
            Set(view, "_controller", controller);
            Set(view, "_hint", TinyWorldHintLine(holder.transform));
            var status = UiBuilder.Label(holder.transform, "Status", "", 36, TextAnchor.UpperLeft);
            Anchor(status.rectTransform, new Vector2(0f, 1f), new Vector2(40f, -140f), new Vector2(1100f, 56f));
            status.raycastTarget = false;
            Set(view, "_status", status);

            // Bottom row, left of the shell's Reset AR button.
            Set(view, "_start", BottomButton(holder.transform, "StartWave", "Start", 40f, 240f, out var startLabel));
            Set(view, "_startLabel", startLabel);
            Set(view, "_newLayout", BottomButton(holder.transform, "NewLayout", "New layout", 290f, 220f, out _));

            // Tower buttons, a column on the left edge.
            var count = config.Towers.Count;
            var buttons = new UnityEngine.Object[count];
            var labels = new UnityEngine.Object[count];
            for (var i = 0; i < count; i++)
            {
                var kind = config.Towers[i];
                var b = UiBuilder.Button(holder.transform, "Tower_" + kind.Id, $"{kind.DisplayName} {kind.Cost}", 110f, UiBuilder.AccentDark, 32);
                Anchor((RectTransform)b.transform, new Vector2(0f, 0.5f), new Vector2(40f, 130f - i * 130f), new Vector2(300f, 110f));
                buttons[i] = b;
                labels[i] = b.GetComponentInChildren<Text>();
            }

            SetArray(view, "_towers", buttons);
            SetArray(view, "_towerLabels", labels);

            // Mark object (S7-T02), right of the shell's Reset AR button.
            BuildMarkTool(hud, 800f, 300f);
        }
    }
}
