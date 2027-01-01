using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;

namespace StageLighting
{
    /// <summary>
    /// Aiming a light by looking along it. Only the local player's view and controls change; the
    /// aim itself is stored on the light. Driven by the camera update, see Patches.
    /// </summary>
    internal static class TurretMode
    {
        private const float MaxTilt = 90f;
        private const float MaxPlayerDistance = 15f;
        private const float LaserRange = 500f;
        private const float SaveSeconds = 0.1f;
        private static readonly Vector3 CameraOffset = new Vector3(0f, 0.45f, StageLight.LensOffset);
        private static readonly Color LaserColor = new Color(1f, 0.02f, 0.02f, 0.6f);
        private static readonly Color DotColor = new Color(2f, 0.05f, 0.05f, 1f);

        private static StageLight s_light;
        private static float s_pan, s_tilt;  // follows the mouse
        private static bool s_wasSnapping;
        private static int s_startFrame;
        private static float s_nextSave;
        private static float s_lastHealth;
        private static int s_laserMask;

        private static GameObject s_laser;
        private static LineRenderer s_line;
        private static Transform s_dot;
        private static Text s_readout;

        public static bool Active => s_light != null;

        public static void Begin(StageLight light)
        {
            End();
            s_light = light;
            light.GetAim(out s_pan, out s_tilt);
            s_wasSnapping = false;
            s_startFrame = Time.frameCount;
            s_nextSave = 0f;
            s_lastHealth = Player.m_localPlayer.GetHealth();
            light.SetAiming(true);
            CreateLaser();
            CreateReadout();
        }

        public static void End()
        {
            if (s_light != null)
            {
                s_light.SaveAim();
                s_light.SetAiming(false);
            }
            s_light = null;
            if (s_laser != null)
            {
                Object.Destroy(s_line.sharedMaterial);
                Object.Destroy(s_dot.GetComponent<Renderer>().sharedMaterial);
                Object.Destroy(s_laser);
            }
            if (s_readout != null)
            {
                Object.Destroy(s_readout.gameObject);
            }
        }

        /// <summary>Runs instead of the normal camera update. False hands the camera back.</summary>
        public static bool UpdateCamera(Transform camera, Camera lens)
        {
            if (!Active)
            {
                // The light may have been destroyed while aiming.
                if (s_laser != null || s_readout != null)
                {
                    End();
                }
                return false;
            }
            if (ShouldStop())
            {
                End();
                return false;
            }

            bool snapping = ReadAim(out float pan, out float tilt);
            s_light.ApplyAim(pan, tilt);
            if (Time.time >= s_nextSave)
            {
                s_nextSave = Time.time + SaveSeconds;
                s_light.SaveAim();
            }

            // No collision test: the view passes through anything around the light.
            Quaternion rotation = Mounting.LevelFrame(s_light.transform) * Quaternion.Euler(-tilt, pan, 0f);
            camera.SetPositionAndRotation(s_light.transform.position + rotation * CameraOffset, rotation);
            lens.nearClipPlane = 0.05f;

            UpdateLaser(rotation * Vector3.forward);
            s_readout.text = Readout(pan, tilt, snapping);
            return true;
        }

        private static bool ShouldStop()
        {
            Player player = Player.m_localPlayer;
            if (player == null || player.IsDead() || player.IsTeleporting() || GameCamera.InFreeFly()
                || Vector3.Distance(player.transform.position, s_light.transform.position) > MaxPlayerDistance
                || InventoryGui.IsVisible() || Minimap.IsOpen() || Menu.IsVisible())
            {
                return true;
            }
            // Being hit hands control back. Health lost to fading food is much slower than this.
            float health = player.GetHealth();
            bool hurt = health < s_lastHealth - 1f;
            s_lastHealth = health;
            if (hurt)
            {
                return true;
            }
            return Time.frameCount != s_startFrame && !Typing()
                && (ZInput.GetButtonDown("Use") || ZInput.GetButtonDown("JoyUse") || ZInput.GetKeyDown(KeyCode.Escape) || ZInput.GetButtonDown("JoyButtonB"));
        }

        private static bool Typing() => Console.IsVisible() || TextInput.IsVisible() || (Chat.instance != null && Chat.instance.HasFocus());

        private static bool ReadAim(out float pan, out float tilt)
        {
            bool snapping = false;
            if (!Typing())
            {
                Vector2 look = LookInput();
                s_pan = AimMath.WrapPan(s_pan + look.x);
                s_tilt = Mathf.Clamp(s_tilt + look.y, -MaxTilt, MaxTilt);
                snapping = ZInput.GetKey(KeyCode.LeftShift) || ZInput.GetKey(KeyCode.RightShift) || ZInput.GetButton("JoyAltPlace");
            }
            if (s_wasSnapping && !snapping)
            {
                // Carry on from the angle on screen rather than jumping back.
                s_pan = AimMath.Snap(s_pan);
                s_tilt = AimMath.Snap(s_tilt);
            }
            s_wasSnapping = snapping;
            pan = snapping ? AimMath.Snap(s_pan) : s_pan;
            tilt = snapping ? AimMath.Snap(s_tilt) : s_tilt;
            return snapping;
        }

        // Same speeds and inversion as looking around normally.
        private static Vector2 LookInput()
        {
            Vector2 look;
            if (ZInput.IsGamepadActive() && !ZInput.IsMouseActive())
            {
                look = new Vector2(ZInput.GetJoyRightStickX(), -ZInput.GetJoyRightStickY()) * (110f * Time.deltaTime * PlayerController.m_gamepadSens);
                if (PlayerController.m_invertCameraX) look.x = -look.x;
                if (PlayerController.m_invertCameraY) look.y = -look.y;
                return look;
            }
            look = ZInput.GetMouseDelta() * PlayerController.m_mouseSens;
            if (PlayerController.m_invertMouse) look.y = -look.y;
            return look;
        }

        private static string Readout(float pan, float tilt, bool snapping)
        {
            string side = Side(pan, "right", "left"), height = Side(tilt, "up", "down");
            return $"Pan {Mathf.Abs(pan):0.0}°{side}     Tilt {Mathf.Abs(tilt):0.0}°{height}\n" +
                   (snapping ? "Snapping to 0 / 26 / 45 / 90°" : "Hold Shift to snap") +
                   Localization.instance.Localize("     [$KEY_Use] Done");
        }

        private static string Side(float angle, string positive, string negative) =>
            Mathf.Abs(angle) < 0.05f ? "" : angle > 0f ? " " + positive : " " + negative;

        private static void CreateLaser()
        {
            s_laserMask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "piece_nonsolid", "terrain", "vehicle", "character", "character_net");
            s_laser = new GameObject("StageLighting_laser");
            s_line = s_laser.AddComponent<LineRenderer>();
            s_line.sharedMaterial = Materials.NewGlow(LaserColor);
            s_line.positionCount = 2;
            s_line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            s_line.receiveShadows = false;

            GameObject dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(dot.GetComponent<Collider>());
            var renderer = dot.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = Materials.NewGlow(DotColor);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            s_dot = dot.transform;
            s_dot.SetParent(s_laser.transform, false);
        }

        private static void UpdateLaser(Vector3 direction)
        {
            Vector3 start = s_light.transform.position + direction * StageLight.LensOffset;
            bool hit = Physics.Raycast(start, direction, out RaycastHit target, LaserRange, s_laserMask, QueryTriggerInteraction.Ignore);
            float distance = hit ? target.distance : LaserRange;
            s_line.SetPosition(0, start);
            s_line.SetPosition(1, start + direction * distance);

            // Thicker with distance, so the far end stays visible.
            s_line.startWidth = 0.01f;
            s_line.endWidth = Mathf.Max(0.01f, distance * 0.002f);
            s_dot.gameObject.SetActive(hit);
            s_dot.position = target.point;
            s_dot.localScale = Vector3.one * Mathf.Max(0.05f, distance * 0.008f);
        }

        private static void CreateReadout()
        {
            s_readout = GUIManager.Instance.CreateText("", GUIManager.CustomGUIFront.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -220f),
                GUIManager.Instance.AveriaSerifBold, 24, Color.white, true, Color.black, 700f, 80f, false).GetComponent<Text>();
            s_readout.alignment = TextAnchor.MiddleCenter;
            s_readout.raycastTarget = false;
        }
    }
}
