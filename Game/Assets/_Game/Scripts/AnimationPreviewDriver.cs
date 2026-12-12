using UnityEngine;

namespace OneBullet
{
    // Diagnostic scene only. Does not implement movement, combat or network state.
    public sealed class AnimationPreviewDriver : MonoBehaviour
    {
        public string[] states = { "Idle", "Walk", "Run", "Pickup", "Attack", "Hurt", "Down", "Crawl", "GetUp", "Carry", "Throw", "Shoot" };
        public float secondsPerState = 4f;
        Animator animator;
        int current = -1;
        void Awake() { animator = GetComponent<Animator>(); }
        void Update()
        {
            if (animator == null || animator.runtimeAnimatorController == null || states.Length == 0) return;
            int next = Mathf.FloorToInt(Time.timeSinceLevelLoad / Mathf.Max(secondsPerState, 1f)) % states.Length;
            if (next == current) return;
            current = next;
            animator.CrossFadeInFixedTime(states[current], .15f);
        }
    }
}
