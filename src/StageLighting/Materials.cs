using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace StageLighting
{
    /// <summary>
    /// The materials shared by all lights. Logging out makes the game unload asset bundles together
    /// with the shaders in them, which leaves our long-lived materials without a shader (bright
    /// pink). So lights check their materials as they appear and put the shader back.
    /// </summary>
    internal static class Materials
    {
        private const string BodyShader = "Standard";
        private const string GlowShader = "Sprites/Default"; // unlit, coloured per vertex
        private const string MissingShader = "Hidden/InternalErrorShader";

        private static Material s_body;
        private static Material s_darkLens;

        /// <summary>False on a dedicated server, which needs no materials.</summary>
        public static bool HasScreen => SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;

        /// <summary>Black painted metal.</summary>
        public static Material Body
        {
            get
            {
                if (s_body == null && HasScreen)
                {
                    s_body = new Material(FindBodyShader()) { name = "SL_Body" };
                    SetUpBody();
                }
                return s_body;
            }
        }

        /// <summary>A lens that is switched off, as on the build preview.</summary>
        public static Material DarkLens
        {
            get
            {
                if (s_darkLens == null && HasScreen)
                {
                    s_darkLens = NewGlow(new Color(0.25f, 0.25f, 0.25f));
                }
                return s_darkLens;
            }
        }

        public static Material NewGlow(Color color) => new Material(FindShader(GlowShader)) { name = "SL_Glow", color = color };

        public static void RepairShared()
        {
            if (LostShader(Body))
            {
                Body.shader = FindBodyShader();
                SetUpBody();
            }
            RepairGlow(DarkLens, new Color(0.25f, 0.25f, 0.25f));
        }

        public static void RepairGlow(Material material, Color color)
        {
            if (LostShader(material))
            {
                material.shader = FindShader(GlowShader);
                material.color = color;
            }
        }

        private static void SetUpBody()
        {
            s_body.color = new Color(0.045f, 0.045f, 0.05f);
            s_body.SetFloat("_Glossiness", 0.45f);
            s_body.SetFloat("_Metallic", 0f);
        }

        private static bool LostShader(Material material)
        {
            bool lost = !Works(material.shader);
            if (lost)
            {
                Plugin.Log.LogInfo($"Restoring the shader of {material.name}");
            }
            return lost;
        }

        private static bool Works(Shader shader) => shader != null && shader.name != MissingShader;

        // Unity's own primitives come with the standard material.
        private static Shader FindBodyShader()
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Shader shader = cube.GetComponent<MeshRenderer>().sharedMaterial.shader;
            Object.DestroyImmediate(cube);
            return Works(shader) ? shader : FindShader(BodyShader);
        }

        private static Shader FindShader(string name)
        {
            Shader shader = Shader.Find(name);
            if (!Works(shader))
            {
                shader = Resources.FindObjectsOfTypeAll<Shader>().FirstOrDefault(s => s.name == name);
            }
            if (shader == null)
            {
                Plugin.Log.LogWarning($"Shader {name} not found");
                shader = Shader.Find(MissingShader);
            }
            return shader;
        }
    }
}
