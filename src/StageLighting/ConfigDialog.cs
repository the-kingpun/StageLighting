using System;
using System.Collections.Generic;
using System.Globalization;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;

namespace StageLighting
{
    /// <summary>The Light Configuration window. Changes show on the light straight away.</summary>
    internal class ConfigDialog : MonoBehaviour
    {
        private const float Width = 550f, RowHeight = 34f, Margin = 28f, TitleHeight = 66f, FooterHeight = 76f;
        private const float LabelWidth = 200f, ControlWidth = 220f, ValueWidth = 70f;
        private const float MaxPlayerDistance = 15f;
        private const float SaveSeconds = 0.1f;
        private static readonly Color BadInput = new Color(1f, 0.4f, 0.3f);

        private static ConfigDialog s_open;
        private static int s_closedFrame = -10;

        private class Row
        {
            public RectTransform Root;
            public Func<bool> Visible;
        }

        private readonly List<Row> m_rows = new List<Row>();
        private StageLight m_light;
        private LightSettings m_settings;
        private Action m_showSettings; // puts the current settings into the controls
        private bool m_showing;
        private bool m_unsaved;
        private float m_nextSave;
        private Image m_swatch;
        private Text m_fogText;

        /// <summary>True while open, and just after, so that the closing Escape doesn't open the menu.</summary>
        public static bool HoldsMenu => s_open != null || Time.frameCount - s_closedFrame <= 1;

        public static void Open(StageLight light)
        {
            Close();
            GameObject panel = GUIManager.Instance.CreateWoodpanel(GUIManager.CustomGUIFront.transform,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-Width / 2f - 60f, 0f), Width, 600f, true);
            s_open = panel.AddComponent<ConfigDialog>();
            s_open.m_light = light;
            s_open.m_settings = light.BeginConfiguring();
            s_open.Build();
            GUIManager.BlockInput(true);
        }

        public static void Close()
        {
            if (s_open != null)
            {
                DestroyImmediate(s_open.gameObject);
            }
        }

        private void OnDestroy()
        {
            if (m_light != null)
            {
                m_light.EndConfiguring();
            }
            s_open = null;
            s_closedFrame = Time.frameCount;
            GUIManager.BlockInput(false);
        }

        private void Update()
        {
            Player player = Player.m_localPlayer;
            if (m_light == null || player == null || player.IsDead() || player.IsTeleporting() || InventoryGui.IsVisible()
                || Vector3.Distance(player.transform.position, m_light.transform.position) > MaxPlayerDistance
                || (ZInput.GetKeyDown(KeyCode.Escape) && !Console.IsVisible()) || ZInput.GetButtonDown("JoyButtonB"))
            {
                Destroy(gameObject);
                return;
            }
            if (m_unsaved && Time.time >= m_nextSave)
            {
                m_unsaved = false;
                m_nextSave = Time.time + SaveSeconds;
                m_light.SaveSettings();
            }
            m_fogText.text = "now x" + Fog.StrengthAt(m_light.transform.position).ToString("0.0", CultureInfo.InvariantCulture);
        }

        private void Build()
        {
            Text title = AddText(transform, "Light Configuration", 24, GUIManager.Instance.ValheimOrange, TextAnchor.MiddleCenter);
            Place(title.rectTransform, 0f, 20f, Width, 36f);

            Func<bool> sliders = () => m_settings.ColorMode == ColorMode.Sliders;
            Func<bool> hex = () => m_settings.ColorMode == ColorMode.Hex;
            Func<bool> strobing = () => m_settings.Strobe != StrobeType.None;

            RectTransform mode = AddDropdown("Color mode", new[] { "Sliders", "Hex" },
                () => (int)m_settings.ColorMode, v => m_settings.SwitchColorMode((ColorMode)v));
            m_swatch = new GameObject("Swatch", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            m_swatch.transform.SetParent(mode, false);
            m_swatch.raycastTarget = false;
            Place(m_swatch.rectTransform, LabelWidth + ControlWidth + 16f, 5f, 44f, 24f);

            AddSlider("Red", 0f, 100f, "", () => m_settings.Red, v => m_settings.Red = v, sliders);
            AddSlider("Green", 0f, 100f, "", () => m_settings.Green, v => m_settings.Green = v, sliders);
            AddSlider("Blue", 0f, 100f, "", () => m_settings.Blue, v => m_settings.Blue = v, sliders);
            AddSlider("White", 0f, 100f, "", () => m_settings.White, v => m_settings.White = v, sliders);
            AddSlider("Amber", 0f, 100f, "", () => m_settings.Amber, v => m_settings.Amber = v, sliders);
            AddField("Hex value", 7, () => m_settings.HexText, text =>
            {
                bool ok = LightSettings.TryParseHex(text, out int color);
                if (ok) m_settings.HexColor = color;
                return ok;
            }, hex);

            AddSlider("Master dimmer", 0f, 100f, "%", () => m_settings.Dimmer, v => m_settings.Dimmer = v);
            AddDropdown("Strobe type", new[] { "None", "Strobe", "Pulse Down", "Pulse Up" },
                () => (int)m_settings.Strobe, v => m_settings.Strobe = (StrobeType)v);
            AddField("Speed (BPM)", 6, () => m_settings.Bpm.ToString("0.##", CultureInfo.InvariantCulture), text =>
            {
                bool ok = float.TryParse(text.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out float bpm)
                    && bpm >= LightSettings.MinBpm && bpm <= LightSettings.MaxBpm;
                if (ok) m_settings.Bpm = bpm;
                return ok;
            }, strobing);

            AddSlider("Beam distance", LightSettings.MinDistance, LightSettings.MaxDistance, " m", () => m_settings.Distance, v => m_settings.Distance = v);
            AddSlider("Cone angle", LightSettings.MinCone, LightSettings.MaxCone, "°", () => m_settings.Cone, v => m_settings.Cone = v);
            AddSlider("Light beam feathering", 0f, 100f, "", () => m_settings.Feather, v => m_settings.Feather = v);
            AddSlider("Beam visibility", 0f, 100f, "%", () => m_settings.BeamVisibility, v => m_settings.BeamVisibility = v);
            AddToggle("React to fog", () => m_settings.ReactToFog, v => m_settings.ReactToFog = v);

            var close = GUIManager.Instance.CreateButton("Close", transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 40f), 140f, 40f).GetComponent<Button>();
            close.onClick.AddListener(() => Destroy(gameObject));

            ShowSettings();
        }

        private void ShowSettings()
        {
            m_showing = true;
            m_showSettings();
            m_showing = false;
            m_swatch.color = m_settings.Color;
            Layout();
        }

        /// <summary>Stacks the rows that apply and fits the window around them.</summary>
        private void Layout()
        {
            float y = TitleHeight;
            foreach (Row row in m_rows)
            {
                bool visible = row.Visible == null || row.Visible();
                row.Root.gameObject.SetActive(visible);
                if (visible)
                {
                    Place(row.Root, Margin, y, Width - 2f * Margin, RowHeight);
                    y += RowHeight;
                }
            }
            ((RectTransform)transform).SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, y + FooterHeight);
        }

        private void Changed()
        {
            m_unsaved = true;
            m_swatch.color = m_settings.Color;
            m_light.ApplySettings();
        }

        private RectTransform AddRow(string label, Func<bool> visible)
        {
            var row = new GameObject(label, typeof(RectTransform)).GetComponent<RectTransform>();
            row.SetParent(transform, false);
            m_rows.Add(new Row { Root = row, Visible = visible });
            Text text = AddText(row, label, 18, Color.white, TextAnchor.MiddleLeft);
            Place(text.rectTransform, 0f, 0f, LabelWidth, RowHeight);
            return row;
        }

        private void AddSlider(string label, float min, float max, string unit, Func<float> get, Action<float> set, Func<bool> visible = null)
        {
            RectTransform row = AddRow(label, visible);
            var slider = DefaultControls.CreateSlider(GUIManager.Instance.ValheimControlResources).GetComponent<Slider>();
            slider.transform.SetParent(row, false);
            GUIManager.Instance.ApplySliderStyle(slider, new Vector2(18f, 8f));
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = true;
            Place((RectTransform)slider.transform, LabelWidth, 8f, ControlWidth, 18f);
            Text value = AddText(row, "", 18, Color.white, TextAnchor.MiddleRight);
            Place(value.rectTransform, LabelWidth + ControlWidth, 0f, ValueWidth, RowHeight);

            slider.onValueChanged.AddListener(v =>
            {
                value.text = v.ToString("0", CultureInfo.InvariantCulture) + unit;
                if (!m_showing)
                {
                    set(v);
                    Changed();
                }
            });
            m_showSettings += () =>
            {
                slider.value = get();
                value.text = slider.value.ToString("0", CultureInfo.InvariantCulture) + unit;
            };
        }

        private RectTransform AddDropdown(string label, string[] options, Func<int> get, Action<int> set)
        {
            RectTransform row = AddRow(label, null);
            var dropdown = GUIManager.Instance.CreateDropDown(row, Vector2.zero, Vector2.zero, Vector2.zero, 16, ControlWidth, 28f).GetComponent<Dropdown>();
            dropdown.AddOptions(new List<string>(options));
            Place((RectTransform)dropdown.transform, LabelWidth, 3f, ControlWidth, 28f);
            dropdown.onValueChanged.AddListener(v =>
            {
                if (!m_showing)
                {
                    set(v);
                    Changed();
                    ShowSettings(); // other rows may have to appear or change
                }
            });
            m_showSettings += () => dropdown.value = get();
            return row;
        }

        /// <param name="set">Returns false, and changes nothing, if the text is not a valid value.</param>
        private void AddField(string label, int maxLength, Func<string> get, Func<string, bool> set, Func<bool> visible)
        {
            RectTransform row = AddRow(label, visible);
            var field = GUIManager.Instance.CreateInputField(row, Vector2.zero, Vector2.zero, Vector2.zero, InputField.ContentType.Standard, null, 16, 110f, 28f).GetComponent<InputField>();
            field.characterLimit = maxLength;
            Place((RectTransform)field.transform, LabelWidth, 3f, 110f, 28f);
            Color normal = field.textComponent.color;
            field.onValueChanged.AddListener(text =>
            {
                if (m_showing)
                {
                    return;
                }
                bool ok = set(text);
                field.textComponent.color = ok ? normal : BadInput;
                if (ok)
                {
                    Changed();
                }
            });
            // On leaving the field, show the value in use instead of anything invalid.
            field.onEndEdit.AddListener(_ => ShowField());
            m_showSettings += ShowField;

            void ShowField()
            {
                bool before = m_showing;
                m_showing = true;
                field.text = get();
                field.textComponent.color = normal;
                m_showing = before;
            }
        }

        private void AddToggle(string label, Func<bool> get, Action<bool> set)
        {
            RectTransform row = AddRow(label, null);
            var toggle = GUIManager.Instance.CreateToggle(row, 26f, 26f).GetComponent<Toggle>();
            toggle.transform.localScale = Vector3.one;
            Transform placeholder = toggle.transform.Find("Label");
            if (placeholder != null)
            {
                Destroy(placeholder.gameObject);
            }
            Place((RectTransform)toggle.transform, LabelWidth, 4f, 26f, 26f);
            m_fogText = AddText(row, "", 16, new Color(1f, 1f, 1f, 0.6f), TextAnchor.MiddleLeft);
            Place(m_fogText.rectTransform, LabelWidth + 40f, 0f, 120f, RowHeight);
            toggle.onValueChanged.AddListener(v =>
            {
                if (!m_showing)
                {
                    set(v);
                    Changed();
                }
            });
            m_showSettings += () => toggle.isOn = get();
        }

        private static Text AddText(Transform parent, string content, int size, Color color, TextAnchor alignment)
        {
            var text = GUIManager.Instance.CreateText(content, parent, Vector2.zero, Vector2.zero, Vector2.zero,
                GUIManager.Instance.AveriaSerifBold, size, color, true, Color.black, 100f, 30f, false).GetComponent<Text>();
            text.alignment = alignment;
            text.raycastTarget = false;
            return text;
        }

        /// <summary>Positions by the top left corner, measured down from the parent's.</summary>
        private static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }
    }
}
