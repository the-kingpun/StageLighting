using System.IO;
using System.Reflection;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace StageLighting
{
    /// <summary>Builds the par can prefab and adds it to the hammer.</summary>
    internal static class ParCan
    {
        private const string PrefabName = "SL_ParCan";

        public static void Register()
        {
            var config = new PieceConfig
            {
                Name = "$piece_sl_parcan",
                Description = "$piece_sl_parcan_desc",
                PieceTable = PieceTables.Hammer,
                Category = PieceCategories.Furniture,
                Usage = new[] { PieceUsages.Lighting },
                CraftingStation = CraftingStations.Workbench,
                Icon = LoadIcon("parcan_icon.png"),
                Requirements = new[] { new RequirementConfig("Bronze", 1, 0, true), new RequirementConfig("Resin", 2, 0, true) }
            };
            CustomLocalization localization = LocalizationManager.Instance.GetLocalization();
            localization.AddTranslation("English", "piece_sl_parcan", "Par Can Light");
            localization.AddTranslation("English", "piece_sl_parcan_desc", "A stage light on a yoke. Mounts by its back.");

            var piece = new CustomPiece(PrefabName, true, config);
            Build(piece.PiecePrefab);
            PieceManager.Instance.AddPiece(piece);
            Plugin.Log.LogInfo("Added " + PrefabName);
        }

        // Jotunn hands us a 1x1x1 m cube with a matching box collider. The cube's own mesh is
        // replaced by the model and its collider is kept.
        private static void Build(GameObject root)
        {
            Material standard = root.GetComponent<MeshRenderer>().sharedMaterial;
            Object.DestroyImmediate(root.GetComponent<MeshRenderer>());
            Object.DestroyImmediate(root.GetComponent<MeshFilter>());

            var body = new Material(standard) { name = "SL_Body", color = new Color(0.045f, 0.045f, 0.05f) };
            body.SetFloat("_Glossiness", 0.45f);
            body.SetFloat("_Metallic", 0f);

            // Unlit and coloured per vertex. Part of every Unity build, so no asset bundle is needed.
            Shader glowShader = Shader.Find("Sprites/Default");
            if (glowShader == null)
            {
                Plugin.Log.LogWarning("Glow shader not found, lenses and beams will look wrong");
            }
            Material glow = glowShader != null ? new Material(glowShader) : new Material(standard);
            glow.name = "SL_Glow";

            ObjModel model;
            using (var reader = new StreamReader(Resource("parcan.obj")))
            {
                model = ObjModel.Parse(reader);
            }

            // The yoke rolls around Z and the head tilts around X: together they aim anywhere.
            Transform yoke = AddPart(root.transform, "yoke", model, body).transform;
            Transform head = AddPart(yoke, "head", model, body).transform;
            Renderer lens = AddPart(head, "lens", model, new Material(glow) { color = new Color(0.25f, 0.25f, 0.25f) });

            var snap = new GameObject("Back") { tag = "snappoint" };
            snap.transform.SetParent(root.transform, false);
            snap.transform.localPosition = new Vector3(0f, 0f, -0.5f);

            var lightObject = new GameObject("light");
            lightObject.transform.SetParent(head, false);
            var light = lightObject.AddComponent<Light>();
            var stageLight = root.AddComponent<StageLight>();
            light.type = LightType.Spot;
            light.color = stageLight.m_color;
            light.intensity = 3f * stageLight.m_dimmer;
            light.shadows = LightShadows.Soft;
            StageLight.ShapeSpotlight(light, stageLight.m_beamDistance, stageLight.m_coneAngle);
            var lod = lightObject.AddComponent<LightLod>();
            lod.m_lightDistance = 100f;
            lod.m_shadowDistance = 40f;

            stageLight.m_head = head;
            stageLight.m_light = light;
            stageLight.m_lens = lens;
            stageLight.m_beamMaterial = glow;

            var wear = root.AddComponent<WearNTear>();
            wear.m_materialType = WearNTear.MaterialType.Iron;
            wear.m_health = 400f;
            wear.m_noRoofWear = false;    // rain doesn't damage it
            wear.m_noSupportWear = false; // stays up wherever it is placed
            wear.m_burnable = false;
            wear.m_ashDamageImmune = true;
            wear.m_snowDamageImmune = true;
            wear.m_autoCreateFragments = false;
            CopyEffects(root.GetComponent<Piece>(), wear);

            int layer = LayerMask.NameToLayer("piece");
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer = layer;
            }
        }

        private static void CopyEffects(Piece piece, WearNTear wear)
        {
            GameObject source = PrefabManager.Instance.GetPrefab("iron_floor_1x1");
            if (source == null)
            {
                Plugin.Log.LogWarning("iron_floor_1x1 not found, the light will have no build sounds");
                return;
            }
            piece.m_placeEffect = source.GetComponent<Piece>().m_placeEffect;
            wear.m_hitEffect = source.GetComponent<WearNTear>().m_hitEffect;
            wear.m_destroyedEffect = source.GetComponent<WearNTear>().m_destroyedEffect;
        }

        private static MeshRenderer AddPart(Transform parent, string name, ObjModel model, Material material)
        {
            var part = new GameObject(name);
            part.transform.SetParent(parent, false);
            part.AddComponent<MeshFilter>().sharedMesh = model.ToMesh(name);
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return renderer;
        }

        private static Sprite LoadIcon(string name)
        {
            using (var bytes = new MemoryStream())
            using (Stream stream = Resource(name))
            {
                stream.CopyTo(bytes);
                var texture = new Texture2D(2, 2);
                texture.LoadImage(bytes.ToArray());
                return Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f));
            }
        }

        private static Stream Resource(string name) => Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
    }
}
