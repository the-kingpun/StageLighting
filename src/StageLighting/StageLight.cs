using System.Collections;
using System.Collections.Generic;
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

        public Transform m_yoke;
        public Transform m_head;
        public Light m_light;
        public Renderer m_lens;
        public LODGroup m_lodGroup;
        public Renderer[] m_parts;

        [Header("Settings")]
        public Color m_color = new Color(1f, 0.72f, 0.42f);
        [Range(0f, 1f)] public float m_dimmer = 1f;
        [Range(0f, 1f)] public float m_beamVisibility = 0.5f;
        public float m_beamDistance = 20f;
        public float m_coneAngle = 30f;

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

        private GameObject m_beam;
        private MeshRenderer m_beamRenderer;
        private Mesh m_beamMesh;
        private Vector3[] m_beamVertices;
        private Color[] m_beamColors;
        private readonly float[] m_edgeLengths = new float[EdgeRays];
        private readonly float[] m_newEdgeLengths = new float[EdgeRays];
        private float m_centerLength;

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
            ReadStoredAim();
            ApplyAim(m_targetPan, m_targetTilt);
            m_lens.sharedMaterial = Materials.NewGlow(LensColor);
            CreateBeam();
            KeepOwnModel();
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
                Color c = m_color * (1.5f * m_dimmer);
                c.a = 1f;
                return c;
            }
        }

        // A line of sight crosses each shell of the beam twice, once going in and once coming out.
        private Color BeamColor
        {
            get
            {
                Color c = m_color;
                c.a = MaxBeamOpacity * m_beamVisibility * m_dimmer / (2f * BeamShape.Shells);
                return c;
            }
        }

        public string GetHoverName() => Localization.instance.Localize("$piece_sl_parcan");

        public float GetHoverOffset() => 0f;

        public string GetHoverText()
        {
            string action = PrivateArea.CheckAccess(transform.position, 0f, false)
                ? "[<color=yellow><b>$KEY_Use</b></color>] $sl_aim"
                : "$piece_noaccess";
            return Localization.instance.Localize("$piece_sl_parcan\n" + action);
        }

        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            // Shift+Use is kept free for the settings dialog.
            if (hold || alt || user != Player.m_localPlayer || !m_nview.IsValid() || !PrivateArea.CheckAccess(transform.position))
            {
                return false;
            }
            TurretMode.Begin(this);
            return false;
        }

        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;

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
            AimMath.ToJoints(AimMath.Direction(pan, tilt), out float yokeRoll, out float headTilt);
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
            if (!m_nview.IsOwner())
            {
                m_nview.ClaimOwnership();
            }
            m_targetPan = m_pan;
            m_targetTilt = m_tilt;
            m_nview.GetZDO().Set(PanKey, m_pan);
            m_nview.GetZDO().Set(TiltKey, m_tilt);
        }

        private void ReadStoredAim()
        {
            ZDO zdo = m_nview.GetZDO();
            m_seenRevision = zdo.DataRevision;
            m_targetPan = zdo.GetFloat(PanKey);
            m_targetTilt = zdo.GetFloat(TiltKey);
        }

        // Follows another player's aiming smoothly.
        private void Update()
        {
            if (m_aiming || !m_nview.IsValid())
            {
                return;
            }
            if (m_nview.GetZDO().DataRevision != m_seenRevision)
            {
                ReadStoredAim();
            }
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
            float center = FreeDistance(origin, m_head.forward, m_beamDistance);
            bool changed = Mathf.Abs(center - m_centerLength) > 0.05f;

            float spread = Mathf.Tan(m_coneAngle * 0.5f * Mathf.Deg2Rad);
            float slope = Mathf.Sqrt(1f + spread * spread);
            for (int i = 0; i < EdgeRays; i++)
            {
                float a = i * 2f * Mathf.PI / EdgeRays;
                var side = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                Vector3 start = origin + m_head.TransformDirection(side * BeamShape.LensRadius);
                Vector3 direction = m_head.TransformDirection((side * spread + Vector3.forward) / slope);
                m_newEdgeLengths[i] = FreeDistance(start, direction, m_beamDistance * slope) / slope;
                changed |= Mathf.Abs(m_newEdgeLengths[i] - m_edgeLengths[i]) > 0.05f;
            }

            m_beam.transform.SetPositionAndRotation(origin, m_head.rotation);
            if (!changed)
            {
                return;
            }
            bool first = m_centerLength < 0f;
            m_centerLength = center;
            m_newEdgeLengths.CopyTo(m_edgeLengths, 0);
            BeamShape.Fill(m_beamVertices, m_beamColors, m_beamDistance, m_coneAngle, m_centerLength, m_edgeLengths);
            m_beamMesh.vertices = m_beamVertices;
            m_beamMesh.colors = m_beamColors;
            if (first)
            {
                m_beamMesh.triangles = s_beamTriangles;
            }
            m_beamMesh.RecalculateBounds();
        }

        // The rays start inside this light's own box collider, which a ray from inside never hits.
        private static float FreeDistance(Vector3 from, Vector3 direction, float max) =>
            Physics.Raycast(from, direction, out RaycastHit hit, max, s_solidMask, QueryTriggerInteraction.Ignore) ? hit.distance : max;
    }
}
