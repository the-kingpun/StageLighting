using BepInEx.Configuration;
using UnityEngine;

namespace StageLighting
{
    /// <summary>
    /// How much stronger or fainter beams look in the current weather. The game's fog only fades
    /// distant things and takes no light, so the beams follow its density instead.
    /// </summary>
    internal static class Fog
    {
        private const float Faintest = 0.3f, Strongest = 2.5f;

        private static ConfigEntry<float> s_normalDensity;

        public static void Init(ConfigFile config) =>
            s_normalDensity = config.Bind("Fog", "NormalDensity", 0.02f,
                new ConfigDescription("Fog density at which beams that react to fog have their normal strength. Lower values make them stronger in all weather.",
                    new AcceptableValueRange<float>(0.001f, 0.5f)));

        /// <summary>1 is the strength set by Beam Visibility.</summary>
        public static float StrengthAt(Vector3 position) =>
            // The Mistlands mist is made of particles and doesn't show in the fog density.
            ParticleMist.IsInMist(position) ? Strongest : StrengthOf(RenderSettings.fogDensity, s_normalDensity.Value);

        internal static float StrengthOf(float density, float normal) =>
            Mathf.Clamp(Mathf.Sqrt(Mathf.Max(0f, density) / normal), Faintest, Strongest);
    }
}
