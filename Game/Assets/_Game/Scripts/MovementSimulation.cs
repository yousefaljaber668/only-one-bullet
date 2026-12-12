using UnityEngine;

namespace OneBullet
{
    // Pure host-side rules for the isolated networking arena, not final map collision.
    public static class MovementSimulation
    {
        public const float ArenaLimit = 9f;
        public static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        public static Vector2 Sanitize(Vector2 input)
        {
            if (!IsFinite(input.x) || !IsFinite(input.y)) return Vector2.zero;
            return Vector2.ClampMagnitude(input, 1f);
        }
        public static Vector3 Step(Vector3 position, Vector2 input, float speed, float delta)
        {
            input = Sanitize(input);
            if (!IsFinite(speed) || !IsFinite(delta) || speed < 0 || delta < 0) return position;
            position += new Vector3(input.x, 0, input.y) * speed * Mathf.Min(delta, .05f);
            position.x = Mathf.Clamp(position.x, -ArenaLimit, ArenaLimit);
            position.z = Mathf.Clamp(position.z, -ArenaLimit, ArenaLimit);
            return position;
        }
    }
}
