using System;
using System.IO;
using UnityEngine;

namespace StageLighting
{
    public enum ColorMode { Sliders, Hex }

    public enum StrobeType { None, Strobe, PulseDown, PulseUp }

    /// <summary>
    /// Everything the settings dialog changes on a light. Position and aim are not part of it.
    /// Values are in the units the player sees.
    /// </summary>
    public class LightSettings
    {
        public const float MinDistance = 2f, MaxDistance = 60f;
        public const float MinCone = 5f, MaxCone = 90f;
        public const float MinBpm = 1f, MaxBpm = 600f;

        private const byte FormatVersion = 2; // 2 added feathering. New values go at the end.
        private static readonly Color AmberLed = new Color(1f, 0.5f, 0f);

        public ColorMode ColorMode = ColorMode.Sliders;
        public float Red = 58f, Green = 30f, Blue = 0f, White = 42f, Amber = 0f;
        public int HexColor = 0xFFB86B;
        public float Dimmer = 100f;
        public StrobeType Strobe = StrobeType.None;
        public float Bpm = 120f;
        public float Distance = 20f;
        public float Cone = 30f;
        public float Feather = 50f;
        public float BeamVisibility = 50f;
        public bool ReactToFog;

        /// <summary>
        /// The light's colour. Game lights only have red, green and blue, so white and amber are
        /// mixed into those. A mix that is brighter than possible keeps its hue.
        /// </summary>
        public Color Color
        {
            get
            {
                if (ColorMode == ColorMode.Hex)
                {
                    return new Color((HexColor >> 16 & 255) / 255f, (HexColor >> 8 & 255) / 255f, (HexColor & 255) / 255f);
                }
                float r = (Red + White + Amber * AmberLed.r) / 100f;
                float g = (Green + White + Amber * AmberLed.g) / 100f;
                float b = (Blue + White + Amber * AmberLed.b) / 100f;
                float over = Mathf.Max(1f, Mathf.Max(r, Mathf.Max(g, b)));
                return new Color(r / over, g / over, b / over);
            }
        }

        public string HexText => "#" + HexColor.ToString("X6");

        /// <summary>Changes the way colour is entered without changing the colour.</summary>
        public void SwitchColorMode(ColorMode mode)
        {
            if (mode == ColorMode)
            {
                return;
            }
            Color c = Color;
            if (mode == ColorMode.Hex)
            {
                HexColor = Channel(c.r) << 16 | Channel(c.g) << 8 | Channel(c.b);
            }
            else
            {
                Red = Mathf.Round(c.r * 100f);
                Green = Mathf.Round(c.g * 100f);
                Blue = Mathf.Round(c.b * 100f);
                White = Amber = 0f;
            }
            ColorMode = mode;
        }

        /// <summary>Reads RGB or RRGGBB, with or without a leading #.</summary>
        public static bool TryParseHex(string text, out int color)
        {
            color = 0;
            text = (text ?? "").Trim().TrimStart('#');
            if (text.Length == 3)
            {
                text = new string(new[] { text[0], text[0], text[1], text[1], text[2], text[2] });
            }
            if (text.Length != 6)
            {
                return false;
            }
            foreach (char c in text)
            {
                int digit = "0123456789abcdef".IndexOf(char.ToLowerInvariant(c));
                if (digit < 0)
                {
                    return false;
                }
                color = color << 4 | digit;
            }
            return true;
        }

        /// <summary>
        /// Brightness from 0 to 1 at a moment in world time. All players share that clock, so
        /// lights with the same speed stay in step for everyone.
        /// </summary>
        public float LevelAt(double seconds)
        {
            if (Strobe == StrobeType.None)
            {
                return Dimmer / 100f;
            }
            double beats = seconds * Bpm / 60.0;
            float phase = (float)(beats - Math.Floor(beats));
            float level = Strobe == StrobeType.Strobe ? (phase < 0.5f ? 1f : 0f)
                : Strobe == StrobeType.PulseDown ? 1f - phase : phase;
            return level * Dimmer / 100f;
        }

        public byte[] ToBytes()
        {
            using (var stream = new MemoryStream())
            using (var w = new BinaryWriter(stream))
            {
                w.Write(FormatVersion);
                w.Write((byte)ColorMode);
                foreach (float value in new[] { Red, Green, Blue, White, Amber })
                {
                    w.Write(value);
                }
                w.Write(HexColor);
                w.Write(Dimmer);
                w.Write((byte)Strobe);
                w.Write(Bpm);
                w.Write(Distance);
                w.Write(Cone);
                w.Write(BeamVisibility);
                w.Write(ReactToFog);
                w.Write(Feather);
                w.Flush();
                return stream.ToArray();
            }
        }

        /// <summary>Reads stored settings. Anything missing or damaged gives the defaults.</summary>
        public static LightSettings FromBytes(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes[0] < 1)
            {
                return new LightSettings();
            }
            try
            {
                using (var r = new BinaryReader(new MemoryStream(bytes)))
                {
                    int version = r.ReadByte();
                    var settings = new LightSettings
                    {
                        ColorMode = r.ReadByte() == 1 ? ColorMode.Hex : ColorMode.Sliders,
                        Red = Percent(r),
                        Green = Percent(r),
                        Blue = Percent(r),
                        White = Percent(r),
                        Amber = Percent(r),
                        HexColor = r.ReadInt32() & 0xFFFFFF,
                        Dimmer = Percent(r),
                        Strobe = (StrobeType)Mathf.Min(r.ReadByte(), (int)StrobeType.PulseUp),
                        Bpm = Clamped(r, MinBpm, MaxBpm),
                        Distance = Clamped(r, MinDistance, MaxDistance),
                        Cone = Clamped(r, MinCone, MaxCone),
                        BeamVisibility = Percent(r),
                        ReactToFog = r.ReadBoolean()
                    };
                    if (version >= 2)
                    {
                        settings.Feather = Percent(r);
                    }
                    return settings;
                }
            }
            catch (EndOfStreamException)
            {
                return new LightSettings();
            }
        }

        private static int Channel(float value) => (int)(Mathf.Clamp01(value) * 255f + 0.5f);

        private static float Percent(BinaryReader r) => Clamped(r, 0f, 100f);

        private static float Clamped(BinaryReader r, float min, float max)
        {
            float value = r.ReadSingle();
            return value >= min ? Mathf.Min(value, max) : min; // also catches NaN
        }
    }
}
