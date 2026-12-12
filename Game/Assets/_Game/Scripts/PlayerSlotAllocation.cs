using System.Collections.Generic;

namespace OneBullet
{
    // A dedicated server is not a sixth player. Its first remote client owns slot zero.
    public static class PlayerSlotAllocation
    {
        public static int Choose(bool playerHost, bool serverId, IEnumerable<int> occupied)
        {
            var used = new HashSet<int>(occupied);
            if (playerHost && serverId) return used.Contains(0) ? -1 : 0;
            for (int slot = playerHost ? 1 : 0; slot < 5; slot++)
                if (!used.Contains(slot)) return slot;
            return -1;
        }
    }
}
