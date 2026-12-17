using System;

namespace NeonRush.Core
{
    /// <summary>
    /// Pure collision / near-miss / pickup rules. The game moves the world
    /// past a stationary player, so an obstacle is dangerous only while its
    /// Z overlaps the player's Z; these helpers decide the rest.
    /// </summary>
    public static class CollisionRules
    {
        /// <summary>Do the player's and obstacle's X intervals overlap?</summary>
        public static bool LanesOverlap(float playerX, float obstacleX)
        {
            return Math.Abs(playerX - obstacleX) <
                   RunnerTuning.PlayerHalfWidth + RunnerTuning.ObstacleHalfWidth;
        }

        /// <summary>
        /// Would this obstacle hit the player right now (assuming Z overlap)?
        /// Barrier: always. Hurdle: unless the jump has cleared its height.
        /// Overhead: unless sliding — jumping into it still counts as a hit.
        /// </summary>
        public static bool IsHit(ObstacleKind kind, float playerX, float obstacleX,
                                 float playerHeight, bool isSliding)
        {
            if (!LanesOverlap(playerX, obstacleX)) return false;
            switch (kind)
            {
                case ObstacleKind.Barrier:
                    return true;
                case ObstacleKind.Hurdle:
                    return playerHeight < RunnerTuning.HurdleHeight;
                case ObstacleKind.Overhead:
                    return !isSliding;
                default:
                    return false;
            }
        }

        /// <summary>
        /// A near miss: a barrier sweeps past in the lane directly beside the
        /// player. Rewards threading close to danger without punishing the
        /// safe free-lane choice two lanes away.
        /// </summary>
        public static bool IsNearMiss(ObstacleKind kind, int playerLane, int obstacleLane)
        {
            return kind == ObstacleKind.Barrier &&
                   Math.Abs(playerLane - obstacleLane) == 1;
        }

        /// <summary>Coin pickup: close in X and reachable at the player's height.
        /// Ground coins sit at y=0.6, arc coins higher; the radius covers both
        /// a grounded run-through and the top of a jump.</summary>
        public static bool IsCoinCollected(float playerX, float playerHeight,
                                           float coinX, float coinHeight)
        {
            float dx = playerX - coinX;
            float dy = (playerHeight + 0.9f) - coinHeight; // player centre height
            return dx * dx + dy * dy <=
                   RunnerTuning.CoinCollectRadius * RunnerTuning.CoinCollectRadius;
        }
    }
}
