using System;

namespace NeonRush.Core
{
    /// <summary>
    /// Difficulty ramp. Speed grows linearly with distance and is capped, so
    /// reaction time shrinks smoothly instead of in sudden steps. Row spacing
    /// tightens slightly at the same time, but never below a survivable gap.
    /// </summary>
    public static class SpeedCurve
    {
        public static float SpeedAtDistance(float distanceMetres)
        {
            float d = Math.Max(0f, distanceMetres);
            float speed = RunnerTuning.StartSpeed + d * RunnerTuning.SpeedGainPerMetre;
            return Math.Min(RunnerTuning.MaxSpeed, speed);
        }

        /// <summary>0 at the start, 1 once top speed is reached.</summary>
        public static float Difficulty01(float distanceMetres)
        {
            float speed = SpeedAtDistance(distanceMetres);
            float range = RunnerTuning.MaxSpeed - RunnerTuning.StartSpeed;
            return range <= 0f ? 1f : (speed - RunnerTuning.StartSpeed) / range;
        }

        public static float RowSpacingAtDistance(float distanceMetres)
        {
            float t = Difficulty01(distanceMetres);
            return RunnerTuning.RowSpacingStart +
                   (RunnerTuning.RowSpacingMin - RunnerTuning.RowSpacingStart) * t;
        }
    }
}
