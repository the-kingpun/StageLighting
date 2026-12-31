using UnityEngine;

namespace StageLighting
{
    /// <summary>
    /// Aim is stored as pan (degrees to the right of the light's mount direction) and tilt
    /// (degrees above level).
    /// </summary>
    internal static class AimMath
    {
        private static readonly float[] SnapAngles = { 0f, 26f, 45f, 90f, 135f, 154f, 180f };

        public static float WrapPan(float pan) => Mathf.Repeat(pan + 180f, 360f) - 180f;

        /// <summary>Nearest of 0, 26, 45 and 90 degrees, mirrored to every side.</summary>
        public static float Snap(float angle)
        {
            float size = Mathf.Abs(angle), best = SnapAngles[0];
            foreach (float candidate in SnapAngles)
            {
                if (Mathf.Abs(size - candidate) < Mathf.Abs(size - best))
                {
                    best = candidate;
                }
            }
            return angle < 0f ? -best : best;
        }

        public static Vector3 Direction(float pan, float tilt)
        {
            float p = pan * Mathf.Deg2Rad, t = tilt * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(p) * Mathf.Cos(t), Mathf.Sin(t), Mathf.Cos(p) * Mathf.Cos(t));
        }

        /// <summary>
        /// Splits a direction into the two joints of the fixture: the yoke rolling around Z and
        /// the head tilting around X inside it. The yoke never needs more than a quarter turn.
        /// </summary>
        public static void ToJoints(Vector3 direction, out float yokeRoll, out float headTilt)
        {
            float side = Mathf.Sqrt(direction.x * direction.x + direction.y * direction.y);
            float bend = Mathf.Atan2(side, direction.z) * Mathf.Rad2Deg;
            if (side < 1e-4f)
            {
                yokeRoll = 0f;
                headTilt = bend;
            }
            else if (direction.y >= 0f)
            {
                yokeRoll = Mathf.Atan2(-direction.x, direction.y) * Mathf.Rad2Deg;
                headTilt = -bend;
            }
            else
            {
                yokeRoll = Mathf.Atan2(direction.x, -direction.y) * Mathf.Rad2Deg;
                headTilt = bend;
            }
        }
    }
}
