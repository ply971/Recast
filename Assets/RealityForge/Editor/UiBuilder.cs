using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace RealityForge.Editor
{
    /// <summary>Editor-only helpers that build uGUI hierarchies in code so scenes are reproducible.</summary>
    static class UiBuilder
    {
        public static readonly Color Background = new Color(0.04f, 0.07f, 0.12f, 1f);
        public static readonly Color Panel = new Color(0.08f, 0.12f, 0.2f, 0.96f);
        public static readonly Color Accent = new Color(0.09f, 0.55f, 0.55f, 1f);
        public static readonly Color AccentDark = new Color(0.06f, 0.35f, 0.38f, 1f);
        public static readonly Color Danger = new Color(0.65f, 0.2f, 0.2f, 1f);
        public static readonly Color Dim = new Color(0f, 0f, 0f, 0.6f);
        public static readonly Color TextColor = Color.white;

        static Font _font;
        static Font Font => _font != null ? _font : (_font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));

        public static Canvas CreateCanvas(string name, int sortingOrder)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            // Expand keeps the whole 1920x1080 design area on screen: a 20:9 phone gets extra width, a 4:3 tablet
            // extra height. Matching half width, half height cut the top and bottom of the settings panel off on a
            // 2400x1080 phone and pushed the Builder's last button off a tablet (S7-T07 quality tour).
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            return canvas;
        }

        public static RectTransform Stretch(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            go.GetComponent<Image>().color = color;
            return rt;
        }

        public static RectTransform Box(Transform parent, string name, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            rt.anchoredPosition = Vector2.zero;
            go.GetComponent<Image>().color = color;
            return rt;
        }

        public static RectTransform Column(Transform parent, string name, Vector2 size, float spacing, int padding)
        {
            var rt = Box(parent, name, size, Color.clear);
            var layout = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.padding = new RectOffset(padding, padding, padding, padding);
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            // Children get their LayoutElement preferred height. Without this, buttons kept the 100 unit default and
            // toggles Unity's 20, so the settings list overran its panel (found by the S7-T06 layout check).
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            return rt;
        }

        public static RectTransform Row(Transform parent, string name, float height, float spacing)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var layout = go.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = spacing;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;
            var element = go.GetComponent<LayoutElement>();
            element.preferredHeight = height;
            // A row forcing its children to expand reports itself as flexible; inside a column it would then swallow
            // all the spare height.
            element.flexibleHeight = 0f;
            return (RectTransform)go.transform;
        }

        public static Text Label(Transform parent, string name, string text, int size, TextAnchor anchor, float height = 0f)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.font = Font;
            t.text = text;
            t.fontSize = size;
            t.alignment = anchor;
            t.color = TextColor;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            if (height > 0f)
            {
                var le = go.AddComponent<LayoutElement>();
                le.preferredHeight = height;
            }
            return t;
        }

        public static Button Button(Transform parent, string name, string label, float height, Color color, int fontSize = 44)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.color = color;
            var button = go.GetComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.highlightedColor = new Color(1f, 1f, 1f, 1f) * 0.9f;
            colors.pressedColor = new Color(0.7f, 0.7f, 0.7f, 1f);
            colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.6f);
            button.colors = colors;
            go.GetComponent<LayoutElement>().preferredHeight = height;

            var text = Label(go.transform, "Label", label, fontSize, TextAnchor.MiddleCenter);
            var rt = text.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return button;
        }

        static DefaultControls.Resources Resources_()
        {
            return new DefaultControls.Resources
            {
                standard = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd"),
                background = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd"),
                inputField = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/InputFieldBackground.psd"),
                knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd"),
                checkmark = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Checkmark.psd"),
                dropdown = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/DropdownArrow.psd"),
                mask = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UIMask.psd"),
            };
        }

        /// <summary>A single-line text field. On a phone, tapping it opens the system keyboard.</summary>
        public static InputField InputField(Transform parent, string name, string placeholder, int fontSize, int characterLimit)
        {
            var go = DefaultControls.CreateInputField(Resources_());
            go.name = name;
            go.transform.SetParent(parent, false);
            var field = go.GetComponent<InputField>();
            foreach (var t in go.GetComponentsInChildren<Text>(true))
            {
                t.font = Font;
                t.fontSize = fontSize;
                t.alignment = TextAnchor.MiddleLeft;
            }

            field.textComponent.color = Color.black;
            ((Text)field.placeholder).text = placeholder;
            field.characterLimit = characterLimit;
            field.lineType = UnityEngine.UI.InputField.LineType.SingleLine;
            return field;
        }

        public static Toggle Toggle(Transform parent, string name, string label, float height)
        {
            var go = DefaultControls.CreateToggle(Resources_());
            go.name = name;
            go.transform.SetParent(parent, false);
            var text = go.GetComponentInChildren<Text>();
            text.font = Font;
            text.text = label;
            text.fontSize = 40;
            text.color = TextColor;
            text.alignment = TextAnchor.MiddleLeft;
            var labelRt = text.rectTransform;
            labelRt.anchorMin = new Vector2(0f, 0f);
            labelRt.anchorMax = new Vector2(1f, 1f);
            labelRt.offsetMin = new Vector2(80f, 0f);
            labelRt.offsetMax = Vector2.zero;
            var background = (RectTransform)go.transform.Find("Background");
            background.anchorMin = background.anchorMax = new Vector2(0f, 0.5f);
            background.pivot = new Vector2(0f, 0.5f);
            background.sizeDelta = new Vector2(60f, 60f);
            background.anchoredPosition = new Vector2(10f, 0f);
            var le = go.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            return go.GetComponent<Toggle>();
        }

        public static Slider Slider(Transform parent, string name, string label, float height, out Text valueLabel, float captionWidth = 420f)
        {
            var row = Row(parent, name + "Row", height, 20f);
            var caption = Label(row, "Caption", label, 40, TextAnchor.MiddleLeft);
            caption.gameObject.AddComponent<LayoutElement>().preferredWidth = captionWidth;
            var go = DefaultControls.CreateSlider(Resources_());
            go.name = name;
            go.transform.SetParent(row, false);
            var le = go.AddComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.preferredHeight = height;
            StyleSlider(go.transform, height);
            valueLabel = caption;
            return go.GetComponent<Slider>();
        }

        /// <summary>
        /// A thin dark track, an accent fill and a round knob. The default slider stretched to a tall row was a thick
        /// white bar with an oval handle (S7-T07 quality tour).
        /// </summary>
        static void StyleSlider(Transform slider, float height)
        {
            var knob = height * 0.6f;
            var background = (RectTransform)slider.Find("Background");
            background.anchorMin = new Vector2(0f, 0.42f);
            background.anchorMax = new Vector2(1f, 0.58f);
            background.GetComponent<Image>().color = new Color(0.25f, 0.3f, 0.36f);
            var fillArea = (RectTransform)slider.Find("Fill Area");
            fillArea.anchorMin = new Vector2(0f, 0.42f);
            fillArea.anchorMax = new Vector2(1f, 0.58f);
            fillArea.offsetMin = new Vector2(0f, 0f);
            fillArea.offsetMax = new Vector2(0f, 0f);
            var fill = (RectTransform)fillArea.Find("Fill");
            fill.sizeDelta = new Vector2(0f, 0f);
            fill.GetComponent<Image>().color = Accent;
            var handleArea = (RectTransform)slider.Find("Handle Slide Area");
            handleArea.anchorMin = new Vector2(0f, 0.2f);
            handleArea.anchorMax = new Vector2(1f, 0.8f);
            handleArea.offsetMin = new Vector2(knob * 0.5f, 0f);
            handleArea.offsetMax = new Vector2(-knob * 0.5f, 0f);
            var handle = (RectTransform)handleArea.Find("Handle");
            handle.sizeDelta = new Vector2(knob, 0f);
        }
    }
}
