using UnityEngine;
namespace OneBullet
{
    [CreateAssetMenu(menuName="One Bullet/Playable Match Settings")]
    public sealed class MatchSettings : ScriptableObject
    {
        public RoundDefinition round;
        public bool blackout;
        public float bulletDamage=100, bulletRange=24, hitRadius=.65f;
        public float meleeDamage=10, meleeRange=1.6f, meleeCooldown=1.8f;
        public float interactionRange=2, bleedSeconds=90, reviveSeconds=8, reviveHealth=30;
        public float missionSeconds=720, gateSeconds=45, escapeSeconds=120, leverSeconds=8;
        public float countdownSeconds=10, killerDelaySeconds=15;
        // Temporary engineering test positions, not the final factory art/layout.
        public Vector3[] partPositions={new Vector3(-6,1,-6),new Vector3(0,1,-6),new Vector3(6,1,-6)};
        public Vector3 generatorPosition=new Vector3(6,1,5), circuitPosition=new Vector3(3,1,5);
        public Vector3 cardPosition=new Vector3(-3,1,5), cardPanelPosition=new Vector3(0,1,7);
        public Vector3[] leverPositions={new Vector3(-2,1,8),new Vector3(2,1,8)};
        public Vector3 exitPosition=new Vector3(0,1,9), emergencyPosition=new Vector3(-8,1,5);
        public int circuitTargetMask=5;
        public float emergencyDelaySeconds=60;
    }
}
