using RealityForge.Shell;
using UnityEngine;
using UnityEngine.UI;

namespace RealityForge.Editor
{
    /// <summary>The shared "Mark object" tool (S7-T02): a bottom button and a panel to size or delete the selected block.</summary>
    public static partial class SceneGenerator
    {
        public const string MarkedBlockMaterialPath = "Assets/RealityForge/Shell/Materials/MarkedBlock.mat";

        /// <summary>Adds the tool to a mode HUD. The toggle button sits in the bottom row at x.</summary>
        static MarkObjectTool BuildMarkTool(Transform hud, float x, float width)
        {
            var holder = new GameObject("MarkObjectTool", typeof(RectTransform));
            holder.transform.SetParent(hud, false);
            Stretch((RectTransform)holder.transform);
            var tool = holder.AddComponent<MarkObjectTool>();

            var toggle = BottomButton(holder.transform, "MarkObject", "Mark object", x, width, out var toggleLabel);
            Set(tool, "_toggle", toggle);
            Set(tool, "_toggleLabel", toggleLabel);

            var panel = UiBuilder.Box(holder.transform, "MarkPanel", new Vector2(520f, 490f), UiBuilder.Panel);
            Anchor(panel, new Vector2(1f, 0f), new Vector2(-40f, 260f), new Vector2(520f, 490f));
            var status = UiBuilder.Label(panel, "Status", "", 30, TextAnchor.UpperLeft);
            var srt = status.rectTransform;
            srt.anchorMin = new Vector2(0f, 1f);
            srt.anchorMax = new Vector2(1f, 1f);
            srt.pivot = new Vector2(0.5f, 1f);
            srt.anchoredPosition = new Vector2(0f, -12f);
            srt.sizeDelta = new Vector2(-32f, 104f);
            status.raycastTarget = false;
            status.resizeTextForBestFit = true;
            status.resizeTextMinSize = 26;
            status.resizeTextMaxSize = 30;
            Set(tool, "_status", status);

            Set(tool, "_wider", MarkButton(panel, "Wider", "Wider", 0, 0));
            Set(tool, "_narrower", MarkButton(panel, "Narrower", "Narrower", 0, 1));
            Set(tool, "_taller", MarkButton(panel, "Taller", "Taller", 1, 0));
            Set(tool, "_shorter", MarkButton(panel, "Shorter", "Shorter", 1, 1));
            Set(tool, "_delete", MarkButton(panel, "Delete", "Delete block", 2, 0, UiBuilder.Danger, wide: true));
            Set(tool, "_panel", panel.gameObject);
            Set(tool, "_material", ArAssetBuilder.LoadOrCreateMaterial(MarkedBlockMaterialPath, "Universal Render Pipeline/Unlit", new Color(1f, 0.6f, 0.1f, 0.35f), transparent: true));
            panel.gameObject.SetActive(false);
            return tool;
        }

        static Button MarkButton(RectTransform panel, string name, string label, int row, int column, Color? color = null, bool wide = false)
        {
            var b = UiBuilder.Button(panel, name, label, 110f, color ?? UiBuilder.AccentDark, 32);
            var width = wide ? 488f : 239f;
            Anchor((RectTransform)b.transform, new Vector2(0f, 1f), new Vector2(16f + column * 249f, -124f - row * 118f), new Vector2(width, 110f));
            return b;
        }
    }
}
