using HarmonyLib;
using UnityEngine;

namespace StageLighting
{
    /// <summary>
    /// Turns a light while it is being placed so that its back meets the surface: standing on
    /// tops and hanging from undersides. The game itself only turns pieces left and right.
    /// The light's collider is a cube, so turning it doesn't change where the game puts it.
    /// </summary>
    [HarmonyPatch]
    internal static class Mounting
    {
        /// <summary>
        /// Snap points in the order the game's snap keys go through them. All are at the back:
        /// choosing one by hand sets the way the light is mounted whatever it is placed against.
        /// </summary>
        public static readonly string[] SnapNames = { "Back (side mount)", "Back (standing)", "Back (hanging)" };

        private static readonly float[] Pitches = { 0f, -90f, 90f };
        private const float LevelSurface = 0.8f; // steeper than this counts as a side

        private static bool s_hit, s_turned;
        private static Vector3 s_point, s_normal;

        /// <summary>
        /// The light's upright frame: heading as placed, with up straight up. Aim is measured in
        /// it, so left, right, up and down mean the same however the light is mounted.
        /// </summary>
        public static Quaternion LevelFrame(Transform root) =>
            root.rotation * Quaternion.Inverse(Quaternion.Euler(PitchOf(root), 0f, 0f));

        /// <summary>Tilt that points straight away from the surface. Used until a light is aimed.</summary>
        public static float DefaultTilt(Transform root) => -PitchOf(root);

        private static float PitchOf(Transform root)
        {
            float up = root.forward.y;
            return up > 0.9f ? -90f : up < -0.9f ? 90f : 0f;
        }

        [HarmonyPatch(typeof(Player), "UpdatePlacementGhost"), HarmonyPrefix]
        private static void Begin() => s_hit = s_turned = false;

        [HarmonyPatch(typeof(Player), "PieceRayTest"), HarmonyPostfix]
        private static void RememberSurface(bool __result, Vector3 point, Vector3 normal, Heightmap heightmap)
        {
            s_hit = __result;
            s_point = point;
            s_normal = heightmap != null ? Vector3.up : normal;
        }

        // Before the game looks for snap points, so that it finds those near the turned back.
        [HarmonyPatch(typeof(Player), "FindClosestSnapPoints"), HarmonyPrefix]
        private static void TurnBeforeSnapping(Transform ghost, int ___m_manualSnapPoint) => Turn(ghost.gameObject, ___m_manualSnapPoint);

        // The game skips snapping while Shift is held.
        [HarmonyPatch(typeof(Player), "UpdatePlacementGhost"), HarmonyPostfix]
        private static void TurnWithoutSnapping(GameObject ___m_placementGhost, int ___m_manualSnapPoint) => Turn(___m_placementGhost, ___m_manualSnapPoint);

        private static void Turn(GameObject ghost, int manualSnapPoint)
        {
            if (!s_hit || s_turned || ghost == null || ghost.GetComponent<StageLight>() == null)
            {
                return;
            }
            s_turned = true;
            bool manual = manualSnapPoint >= 0 && manualSnapPoint < Pitches.Length;
            float pitch = manual ? Pitches[manualSnapPoint]
                : s_normal.y > LevelSurface ? Pitches[1]
                : s_normal.y < -LevelSurface ? Pitches[2] : Pitches[0];
            ghost.transform.rotation *= Quaternion.Euler(pitch, 0f, 0f);
            if (manual)
            {
                // With a chosen snap point the game puts that point on the surface.
                ghost.transform.position = s_point - ghost.transform.rotation * ParCan.BackPoint;
            }
        }
    }
}
