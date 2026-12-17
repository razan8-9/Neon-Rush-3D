using System;

namespace NeonRush.Core
{
    /// <summary>Pure lane arithmetic: clamping, stepping and world X.</summary>
    public static class LaneMath
    {
        public static int ClampLane(int lane)
        {
            if (lane < 0) return 0;
            if (lane > RunnerTuning.LaneCount - 1) return RunnerTuning.LaneCount - 1;
            return lane;
        }

        /// <summary>Move one lane left (-1) or right (+1), clamped at the edges.</summary>
        public static int MoveLane(int currentLane, int direction)
        {
            int step = direction < 0 ? -1 : direction > 0 ? 1 : 0;
            return ClampLane(currentLane + step);
        }

        /// <summary>World-space X of a lane centre; the centre lane is X = 0.</summary>
        public static float LaneToX(int lane)
        {
            return (ClampLane(lane) - RunnerTuning.CenterLane) * RunnerTuning.LaneWidth;
        }

        /// <summary>Nearest lane index for a world X (used by near-miss checks).</summary>
        public static int XToNearestLane(float x)
        {
            int lane = (int)Math.Round(x / RunnerTuning.LaneWidth) + RunnerTuning.CenterLane;
            return ClampLane(lane);
        }
    }
}
