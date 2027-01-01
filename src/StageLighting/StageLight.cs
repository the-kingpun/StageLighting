using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace StageLighting
{
    /// <summary>
    /// Runs one placed light: the spotlight itself, the glowing lenses and the visible beam.
    /// Public fields are filled in on the prefab and copied by Unity to every placed light.
    /// </summary>
    public class StageLight : MonoBehaviour, Hoverable, Interactable
    {
        /// <summary>Distance from the pivot to the front of the lenses.</summary>
        public const float LensOffset = 0.25f;

        private const float BeamRefreshSeconds = 0.5f;
        private const float BeamVisibleDistance = 150f;
        private const float MaxBeamOpacity = 0.35f;
        private const int EdgeRays = 16;
        private const float FollowDegreesPerSecond = 120f;
        private const string PanKey = "SL_pan";
        private const string TiltKey = "SL_tilt";
        internal const string SettingsKey = "SL_settings";
        internal const string GroupKey = "SL_group";
        private const float FullIntensity = 3f;

        public Transform m_yoke;
        public Transform m_head;
        public Light m_light;
        public Renderer m_lens;
        public LODGroup m_lodGroup;
        public Renderer[] m_parts;

        // The game fades lights in and out by distance and remembers their full range here.
        private static readonly AccessTools.FieldRef<LightLod, float> s_fullRange =
            AccessTools.FieldRefAccess<LightLod, float>("m_baseRange");

        private static readonly List<StageLight> s_loaded = new List<StageLight>();
        private static int[] s_beamTriangles;
        private static int s_solidMask;
        private static bool s_reportedSubstitute;
        private static readonly List<LODGroup> s_foundGroups = new List<LODGroup>();
        private static readonly List<MeshRenderer> s_foundRenderers = new List<MeshRenderer>();

        private ZNetView m_nview;
        private float m_pan, m_tilt;             // as shown
        private float m_targetPan, m_targetTilt; // as stored
        private uint m_seenRevision = uint.MaxValue;
        private bool m_aiming;

        private LightSettings m_settings = new LightSettings();
        private byte[] m_storedSettings;
        private bool m_configuring;
        private int m_group;          // link group, or 0 for none
        private bool m_joining;       // waiting to hear which settings the new group has
        private bool m_groupOutdated; // lights that are not loaded still have to get the settings
        private Color m_color;
        private float m_level;             // brightness right now, from the dimmer and strobe
        private float m_fogStrength = 1f;  // moves towards the target, as weather changes slowly
        private float m_fogTarget = 1f;
        private bool m_beamChanged;
        private float m_shapedDistance = -1f, m_shapedCone = -1f, m_shapedFeather = -1f;
        private readonly float[] m_shellWeights = new float[BeamShape.Shells];
        private float m_shellPeak = 1f; // the strongest weight, moved from the mesh to the material

        private GameObject m_beam;
        private MeshRenderer m_beamRenderer;
        private Mesh m_beamMesh;
        private Vector3[] m_beamVertices;
        private Color[] m_beamColors;
        private readonly float[] m_edgeLengths = new float[EdgeRays];
        private readonly float[] m_newEdgeLengths = new float[EdgeRays];
        private float m_centerLength = -1f;
        private bool m_hasTriangles;

        private void Awake()
        {
            // The build preview has no network data. It stays dark.
            m_nview = GetComponent<ZNetView>();
            if (Materials.HasScreen)
            {
                Materials.RepairShared();
            }
            if (!Materials.HasScreen || m_nview == null || m_nview.GetZDO() == null)
            {
                enabled = false;
                return;
            }
            ReadStored();
            ApplyAim(m_targetPan, m_targetTilt);
            m_lens.sharedMaterial = Materials.NewGlow(LensColor);
            CreateBeam();
            ApplySettings();
            m_fogStrength = m_fogTarget;
            KeepOwnModel();
            s_loaded.Add(this);
        }

        private void OnEnable()
        {
            if (m_beam != null)
            {
                m_beam.SetActive(true);
                StartCoroutine(RefreshBeam());
            }
        }

        private void OnDisable()
        {
            if (m_beam != null)
            {
                m_beam.SetActive(false);
            }
        }

        private void OnDestroy()
        {
            s_loaded.Remove(this);
            if (m_beam != null)
            {
                Destroy(m_lens.sharedMaterial);
                Destroy(m_beamRenderer.sharedMaterial);
                Destroy(m_beamMesh);
                Destroy(m_beam);
            }
        }

        private Color LensColor
        {
            get
            {
                Color c = Color.Lerp(new Color(0.04f, 0.04f, 0.04f), m_color * 1.5f, m_level);
                c.a = 1f;
                return c;
            }
        }

        // A line of sight crosses each shell of the beam twice, once going in and once coming out.
        private Color BeamColor
        {
            get
            {
                // Dark colours make a faint beam. Drawn as they are, they would darken what is behind.
                float peak = m_color.maxColorComponent;
                Color c = peak > 0f ? m_color / peak : Color.black;
                c.a = MaxBeamOpacity * peak * m_settings.BeamVisibility / 100f * m_level * m_fogStrength * m_shellPeak / 2f;
                return c;
            }
        }

        public string GetHoverName() => Localization.instance.Localize("$piece_sl_parcan");

        public float GetHoverOffset() => 0f;

        public string GetHoverText()
        {
            string action = PrivateArea.CheckAccess(transform.position, 0f, false)
                ? "[<color=yellow><b>$KEY_Use</b></color>] $sl_aim\n[<color=yellow><b>$KEY_AltPlace + $KEY_Use</b></color>] $sl_configure"
                : "$piece_noaccess";
            return Localization.instance.Localize("$piece_sl_parcan\n" + action);
        }

        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            if (hold || user != Player.m_localPlayer || !m_nview.IsValid() || !PrivateArea.CheckAccess(transform.position))
            {
                return false;
            }
            if (alt)
            {
                ConfigDialog.Open(this);
            }
            else
            {
                TurretMode.Begin(this);
            }
            return false;
        }

        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;

        /// <summary>The settings in use. The dialog changes these directly.</summary>
        internal LightSettings Settings => m_settings;

        internal int Group => m_group;

        /// <summary>Until EndConfiguring, changes by other players are not picked up.</summary>
        internal void BeginConfiguring()
        {
            m_configuring = true;
            AskAboutGroup();
        }

        internal void EndConfiguring()
        {
            SaveSettings();
            SendToWholeGroup();
            m_configuring = false;
            m_seenRevision = uint.MaxValue; // look again for changes that were ignored meanwhile
        }

        /// <summary>Stores the settings in the world, here and on the loaded lights of the group.</summary>
        internal void SaveSettings()
        {
            byte[] bytes = m_settings.ToBytes();
            if (!Store(bytes) || m_group == 0 || m_joining)
            {
                return;
            }
            m_groupOutdated = true;
            foreach (StageLight light in s_loaded)
            {
                if (light != this && light.m_group == m_group)
                {
                    light.Store(bytes);
                }
            }
        }

        /// <summary>Shows the settings on the loaded lights of the group, without storing them yet.</summary>
        internal void ShowOnGroup()
        {
            if (m_group == 0 || m_joining)
            {
                return;
            }
            byte[] bytes = m_settings.ToBytes();
            foreach (StageLight light in s_loaded)
            {
                if (light != this && light.m_group == m_group)
                {
                    light.m_settings = LightSettings.FromBytes(bytes);
                    light.ApplySettings();
                }
            }
        }

        /// <summary>
        /// Links this light with a group, or with none for 0. A group that has lights already
        /// passes its settings on to this one. The answer may take a moment.
        /// </summary>
        internal void JoinGroup(int group)
        {
            if (group == m_group || !m_nview.IsValid())
            {
                return;
            }
            SaveSettings();
            SendToWholeGroup();
            Own();
            m_group = group;
            m_nview.GetZDO().Set(GroupKey, group);
            m_joining = group != 0;
            AskAboutGroup();
        }

        /// <summary>The server's answer about this light's group.</summary>
        internal static void GroupAnswered(ZDOID id, int group, int others, byte[] settings)
        {
            StageLight light = s_loaded.Find(l => l.m_nview.IsValid() && l.m_nview.GetZDO().m_uid == id);
            if (light == null || light.m_group != group)
            {
                return; // gone, or moved on to another group
            }
            if (light.m_joining)
            {
                light.m_joining = false;
                if (others > 0)
                {
                    light.ReplaceSettings(settings);
                    light.Store(light.m_settings.ToBytes());
                }
            }
            ConfigDialog.GroupAnswered(light, others);
        }

        /// <summary>Takes over a whole set of settings and shows them. Does not store them.</summary>
        internal void ReplaceSettings(byte[] bytes)
        {
            m_settings = LightSettings.FromBytes(bytes);
            ApplySettings();
        }

        /// <summary>Turns the light and stores that.</summary>
        internal void SetAim(float pan, float tilt)
        {
            ApplyAim(pan, tilt);
            SaveAim();
            UpdateBeam();
        }

        private void AskAboutGroup()
        {
            if (m_group != 0 && m_nview.IsValid())
            {
                LinkGroups.Ask(m_nview.GetZDO().m_uid, m_group);
            }
        }

        private void SendToWholeGroup()
        {
            if (m_groupOutdated && m_group != 0)
            {
                LinkGroups.Send(m_group, m_settings.ToBytes());
            }
            m_groupOutdated = false;
        }

        private void Own()
        {
            if (!m_nview.IsOwner())
            {
                m_nview.ClaimOwnership();
            }
        }

        /// <summary>True if the settings are different from what was stored.</summary>
        private bool Store(byte[] bytes)
        {
            if (!m_nview.IsValid() || SameBytes(bytes, m_storedSettings ?? new LightSettings().ToBytes()))
            {
                return false;
            }
            Own();
            m_storedSettings = bytes;
            m_nview.GetZDO().Set(SettingsKey, bytes);
            return true;
        }

        /// <summary>Shows the current settings on the light.</summary>
        internal void ApplySettings()
        {
            m_color = m_settings.Color;
            m_light.color = m_color;
            ShapeSpotlight(m_light, m_settings.Distance, m_settings.Cone);
            s_fullRange(m_light.GetComponent<LightLod>()) = m_light.range;
            if (!m_light.enabled)
            {
                m_light.range = 0f; // faded out by distance, and will fade in from nothing
            }
            UpdateFogTarget();
            UpdateBeamShape();
            UpdateGlow();
        }

        // Rebuilding the beam takes time, so it only happens when its shape changes.
        private void UpdateBeamShape()
        {
            if (m_shapedDistance == m_settings.Distance && m_shapedCone == m_settings.Cone && m_shapedFeather == m_settings.Feather)
            {
                return;
            }
            m_shapedDistance = m_settings.Distance;
            m_shapedCone = m_settings.Cone;
            m_shapedFeather = m_settings.Feather;
            m_light.cookie = Feathering.Cookie(m_settings.Feather);
            Feathering.ShellWeights(m_settings.Feather, m_shellWeights);
            m_shellPeak = Mathf.Max(m_shellWeights);
            for (int i = 0; i < m_shellWeights.Length; i++)
            {
                m_shellWeights[i] /= m_shellPeak;
            }
            m_beamChanged = true;
            if (m_centerLength >= 0f)
            {
                UpdateBeam();
            }
        }

        private void UpdateFogTarget() =>
            m_fogTarget = m_settings.ReactToFog ? Fog.StrengthAt(transform.position) : 1f;

        private void UpdateGlow()
        {
            m_level = m_settings.LevelAt(ZNet.instance != null ? ZNet.instance.GetTimeSeconds() : 0.0);
            m_light.intensity = FullIntensity * m_level;
            SetColor(m_lens.sharedMaterial, LensColor);
            SetColor(m_beamRenderer.sharedMaterial, BeamColor);
        }

        private static void SetColor(Material material, Color color)
        {
            if (material.color != color)
            {
                material.color = color;
            }
        }

        internal static bool SameBytes(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length)
            {
                return a == b;
            }
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i])
                {
                    return false;
                }
            }
            return true;
        }

        internal void GetAim(out float pan, out float tilt)
        {
            pan = m_targetPan;
            tilt = m_targetTilt;
        }

        /// <summary>Hides the beam from the player who is aiming, because they look through it.</summary>
        internal void SetAiming(bool aiming)
        {
            m_aiming = aiming;
            m_beamRenderer.enabled = !aiming;
            if (!aiming)
            {
                UpdateBeam();
            }
        }

        internal void ApplyAim(float pan, float tilt)
        {
            m_pan = pan;
            m_tilt = tilt;
            Vector3 direction = Mounting.LevelFrame(transform) * AimMath.Direction(pan, tilt);
            AimMath.ToJoints(transform.InverseTransformDirection(direction), out float yokeRoll, out float headTilt);
            m_yoke.localRotation = Quaternion.Euler(0f, 0f, yokeRoll);
            m_head.localRotation = Quaternion.Euler(headTilt, 0f, 0f);
        }

        /// <summary>Stores the current aim in the world and sends it to other players.</summary>
        internal void SaveAim()
        {
            if (!m_nview.IsValid())
            {
                return;
            }
            Own();
            m_targetPan = m_pan;
            m_targetTilt = m_tilt;
            m_nview.GetZDO().Set(PanKey, m_pan);
            m_nview.GetZDO().Set(TiltKey, m_tilt);
        }

        /// <summary>Reads what is stored. True if the settings are different from before.</summary>
        private bool ReadStored()
        {
            ZDO zdo = m_nview.GetZDO();
            m_seenRevision = zdo.DataRevision;
            if (!m_aiming)
            {
                m_targetPan = zdo.GetFloat(PanKey);
                m_targetTilt = zdo.GetFloat(TiltKey, Mounting.DefaultTilt(transform));
            }
            m_group = LinkGroups.GroupOf(zdo);
            byte[] bytes = zdo.GetByteArray(SettingsKey);
            if (m_configuring || SameBytes(bytes, m_storedSettings))
            {
                return false;
            }
            m_storedSettings = bytes;
            m_settings = LightSettings.FromBytes(bytes);
            return true;
        }

        private void Update()
        {
            if (!m_nview.IsValid())
            {
                return;
            }
            if (m_nview.GetZDO().DataRevision != m_seenRevision && ReadStored())
            {
                ApplySettings();
            }
            m_fogStrength = Mathf.MoveTowards(m_fogStrength, m_fogTarget, Time.deltaTime);
            UpdateGlow();
            if (!m_aiming)
            {
                FollowStoredAim();
            }
        }

        // Follows another player's aiming smoothly.
        private void FollowStoredAim()
        {
            if (m_pan != m_targetPan || m_tilt != m_targetTilt)
            {
                float step = FollowDegreesPerSecond * Time.deltaTime;
                float pan = Mathf.MoveTowardsAngle(m_pan, m_targetPan, step);
                bool arrived = Mathf.Abs(Mathf.DeltaAngle(pan, m_targetPan)) < 0.01f;
                ApplyAim(arrived ? m_targetPan : pan, Mathf.MoveTowards(m_tilt, m_targetTilt, step));
                UpdateBeam();
            }
        }

        /// <summary>
        /// Puts the spotlight's tip behind the lens, so that its pool of light is as wide as the
        /// visible beam. The shadow near plane keeps the fixture and its wall from blocking it.
        /// </summary>
        internal static void ShapeSpotlight(Light light, float beamDistance, float coneAngle)
        {
            float setback = BeamShape.LensRadius / Mathf.Tan(coneAngle * 0.5f * Mathf.Deg2Rad);
            light.transform.localPosition = new Vector3(0f, 0f, LensOffset - setback);
            light.range = beamDistance + setback;
            light.spotAngle = coneAngle;
            light.shadowNearPlane = setback + 0.05f;
        }

        private void CreateBeam()
        {
            if (s_beamTriangles == null)
            {
                s_beamTriangles = BeamShape.Triangles();
                s_solidMask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain");
            }
            int count = BeamShape.Shells * BeamShape.Segments * BeamShape.Rings;
            m_beamVertices = new Vector3[count];
            m_beamColors = new Color[count];
            m_beamMesh = new Mesh { name = "StageLighting_beam" };
            m_beamMesh.MarkDynamic();

            // Not a child of the light: the game recolours every renderer under a build piece when
            // the hammer points at it, which would turn the beam into a solid cone.
            m_beam = new GameObject("StageLighting_beam");
            m_beam.AddComponent<MeshFilter>().sharedMesh = m_beamMesh;
            m_beamRenderer = m_beam.AddComponent<MeshRenderer>();
            m_beamRenderer.shadowCastingMode = ShadowCastingMode.Off;
            m_beamRenderer.receiveShadows = false;

            m_beamRenderer.sharedMaterial = Materials.NewGlow(BeamColor);
        }

        private IEnumerator RefreshBeam()
        {
            m_centerLength = -1f;
            yield return null;
            while (true)
            {
                KeepOwnModel();
                UpdateFogTarget();
                Camera camera = Utils.GetMainCamera();
                bool near = camera != null && Vector3.Distance(camera.transform.position, transform.position) < BeamVisibleDistance;
                m_beamRenderer.enabled = near && !m_aiming;
                if (near)
                {
                    Materials.RepairShared();
                    Materials.RepairGlow(m_lens.sharedMaterial, LensColor);
                    Materials.RepairGlow(m_beamRenderer.sharedMaterial, BeamColor);
                    UpdateBeam();
                }
                yield return new WaitForSeconds(BeamRefreshSeconds * Random.Range(0.8f, 1.2f));
            }
        }

        /// <summary>
        /// One level of detail that is never swapped or culled. Tells mods that generate simplified
        /// distant models that this object already has its own.
        /// </summary>
        internal static void SetUpLod(LODGroup group, Renderer[] parts)
        {
            group.SetLODs(new[] { new LOD(0f, parts) });
            group.RecalculateBounds();
        }

        /// <summary>
        /// Performance mods can swap distant build pieces for a merged copy of the prefab. That copy
        /// can't show where this light is aimed or that it is lit, so it is switched off again.
        /// </summary>
        private void KeepOwnModel()
        {
            bool substituted = m_lodGroup != null && m_lodGroup.lodCount != 1;
            if (substituted)
            {
                SetUpLod(m_lodGroup, m_parts);
            }
            GetComponentsInChildren(true, s_foundGroups);
            foreach (LODGroup group in s_foundGroups)
            {
                if (group != m_lodGroup && group.enabled)
                {
                    group.enabled = false;
                    substituted = true;
                }
            }
            GetComponentsInChildren(true, s_foundRenderers);
            foreach (MeshRenderer renderer in s_foundRenderers)
            {
                bool own = System.Array.IndexOf(m_parts, renderer) >= 0;
                if (renderer.enabled != own)
                {
                    renderer.enabled = own;
                    substituted = true;
                }
            }
            if (substituted && !s_reportedSubstitute)
            {
                s_reportedSubstitute = true;
                Plugin.Log.LogInfo("Another mod replaced a light's model for viewing at a distance. Using the original.");
            }
        }

        /// <summary>Shortens the beam where it meets walls and ground, and rebuilds it if that changed.</summary>
        private void UpdateBeam()
        {
            Vector3 origin = m_head.TransformPoint(0f, 0f, LensOffset);
            float center = FreeDistance(origin, m_head.forward, m_settings.Distance);
            bool changed = m_beamChanged || Mathf.Abs(center - m_centerLength) > 0.05f;

            float spread = Mathf.Tan(m_settings.Cone * 0.5f * Mathf.Deg2Rad);
            float slope = Mathf.Sqrt(1f + spread * spread);
            for (int i = 0; i < EdgeRays; i++)
            {
                float a = i * 2f * Mathf.PI / EdgeRays;
                var side = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                Vector3 start = origin + m_head.TransformDirection(side * BeamShape.LensRadius);
                Vector3 direction = m_head.TransformDirection((side * spread + Vector3.forward) / slope);
                m_newEdgeLengths[i] = FreeDistance(start, direction, m_settings.Distance * slope) / slope;
                changed |= Mathf.Abs(m_newEdgeLengths[i] - m_edgeLengths[i]) > 0.05f;
            }

            m_beam.transform.SetPositionAndRotation(origin, m_head.rotation);
            if (!changed)
            {
                return;
            }
            m_beamChanged = false;
            m_centerLength = center;
            m_newEdgeLengths.CopyTo(m_edgeLengths, 0);
            BeamShape.Fill(m_beamVertices, m_beamColors, m_settings.Distance, m_settings.Cone, m_shellWeights, m_centerLength, m_edgeLengths);
            m_beamMesh.vertices = m_beamVertices;
            m_beamMesh.colors = m_beamColors;
            if (!m_hasTriangles)
            {
                m_hasTriangles = true;
                m_beamMesh.triangles = s_beamTriangles;
            }
            m_beamMesh.RecalculateBounds();
        }

        // The rays start inside this light's own box collider, which a ray from inside never hits.
        private static float FreeDistance(Vector3 from, Vector3 direction, float max) =>
            Physics.Raycast(from, direction, out RaycastHit hit, max, s_solidMask, QueryTriggerInteraction.Ignore) ? hit.distance : max;
    }
}
