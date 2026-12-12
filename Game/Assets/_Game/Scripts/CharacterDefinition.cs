using UnityEngine;
namespace OneBullet
{
    public enum CharacterRole { Survivor, Killer }
    [CreateAssetMenu(menuName = "One Bullet/Character Definition")]
    public sealed class CharacterDefinition : ScriptableObject
    {
        public string characterId;
        public string displayName;
        public CharacterRole role;
        public bool optional;
        [Min(1)] public float maxHealth;
        [Min(0)] public float moveSpeed;
        public string activeName;
        [Min(0)] public float cooldownSeconds;
        [Min(0)] public float durationSeconds;
        [Min(0)] public float radiusMeters;
        [Min(0)] public float distanceMeters;
        [Range(0, 1)] public float speedBonusFraction;
        [Range(0, 1)] public float slowFraction;
        [Min(0)] public float stunSeconds;
        [Min(0)] public float healAmount;
        [Min(0)] public float detectionRadiusMeters;
        [Min(0)] public float rescueRateBonusFraction;
        [Min(0)] public float objectiveRateBonusFraction;
        [Min(0)] public float healingBonusFraction;
        [Min(0)] public int startingMedkits;
        [Min(0)] public float alternativeDoorLockSeconds;
        [TextArea] public string passiveDescription;
        [TextArea] public string weaknessDescription;
        [TextArea] public string unresolvedRules;
        public string assetSourceUrl;
    }
}
