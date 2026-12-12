using UnityEngine;
namespace OneBullet
{
    [CreateAssetMenu(menuName = "One Bullet/Round Definition")]
    public sealed class RoundDefinition : ScriptableObject
    {
        [Min(1)] public int survivors = 4;
        [Min(1)] public int killers = 1;
        [Min(1)] public int ammunitionCount = 1;
        [Min(1)] public int downsToUnlockMagnet = 1;
        public Vector2 groundManualSeconds = new Vector2(2, 2);
        public Vector2 wallManualSeconds = new Vector2(5, 5);
        public Vector2 bodyManualSeconds = new Vector2(10, 10);
        public Vector2 groundMagnetSeconds = new Vector2(1, 1);
        public Vector2 wallMagnetSeconds = new Vector2(1, 1);
        public Vector2 bodyMagnetSeconds = new Vector2(2, 3);
        public bool survivorsCanInterruptManualRecovery = true;
        public bool internetRequired = true;
        public bool browserRequired = true;
        public CharacterDefinition[] characters;
        [TextArea] public string unresolvedRules = "Win condition, damage, revive/bleed-out, magnet range, interruption rules and duration-range selection remain undecided.";
    }
}
