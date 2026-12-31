using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace StageLighting
{
    /// <summary>
    /// Runs one placed light: the spotlight itself, the glowing lenses and the visible beam.
    /// Public fields are filled in on the prefab and copied by Unity to every placed light.
    /// </summary>
    public class StageLight : MonoBehaviour
    {
        /// <summary>Distance from the pivot to the front of the lenses.</summary>
        public const float LensOffset = 0.25f;

        private const float BeamRefreshSeconds = 0.5f;
        private const float BeamVisibleDistance = 150f;
        private const float MaxBeamOpacity = 0.35f;
        private const int EdgeRays = 16;

        public Transform m_head;
        public Light m_light;
        public Renderer m_lens;
        public Material m_beamMaterial;

        [Header("Settings")]
        public Color m_color = new Color(1f, 0.72f, 0.42f);
        [Range(0f, 1f)] public float m_dimmer = 1f;
        [Range(0f, 1f)] public float m_beamVisibility = 0.5f;
        public float m_beamDistance = 20f;
        public float m_coneAngle = 30f;

        private static int[] s_beamTriangles;
        private static int s_solidMask;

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
            var nview = GetComponent<ZNetView>();
            if (nview == null || nview.GetZDO() == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                enabled = false;
                return;
            }
            Color glow = m_color * (1.5f * m_dimmer);
            glow.a = 1f;
            m_lens.sharedMaterial = new Material(m_lens.sharedMaterial) { color = glow };
            CreateBeam();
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

            // A line of sight crosses each shell twice, once going in and once coming out.
            Color c = m_color;
            c.a = MaxBeamOpacity * m_beamVisibility * m_dimmer / (2f * BeamShape.Shells);
            m_beamRenderer.sharedMaterial = new Material(m_beamMaterial) { color = c };
        }

        private IEnumerator RefreshBeam()
        {
            m_centerLength = -1f;
            yield return null;
            while (true)
            {
                Camera camera = Utils.GetMainCamera();
                bool near = camera != null && Vector3.Distance(camera.transform.position, transform.position) < BeamVisibleDistance;
                m_beamRenderer.enabled = near;
                if (near)
                {
                    UpdateBeam();
                }
                yield return new WaitForSeconds(BeamRefreshSeconds * Random.Range(0.8f, 1.2f));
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
