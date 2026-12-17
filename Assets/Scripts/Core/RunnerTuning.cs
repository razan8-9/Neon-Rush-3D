namespace NeonRush.Core
{
    /// <summary>
    /// Single source of truth for gameplay tuning. Kept in the pure Core
    /// assembly (no UnityEngine reference) so the same numbers can be unit
    /// tested in EditMode and mirrored by the web demo.
    /// </summary>
    public static class RunnerTuning
    {
        public const int LaneCount = 3;
        public const int CenterLane = 1;
        public const float LaneWidth = 2.2f;

        public const float StartSpeed = 10f;      // metres per second
        public const float MaxSpeed = 30f;
        public const float SpeedGainPerMetre = 0.012f;

        public const float JumpVelocity = 8.5f;
        public const float Gravity = -22f;
        public const float SlideDuration = 0.65f;
        public const float LaneChangeSpeed = 14f; // lateral metres per second

        public const float FirstRowDistance = 35f;
        public const float RowSpacingStart = 17f;
        public const float RowSpacingMin = 12.5f;

        public const int CoinScore = 25;
        public const int NearMissScore = 50;
        public const int ScorePerMetre = 1;

        public const float HurdleHeight = 0.85f;  // jump must clear this
        public const float PlayerHalfWidth = 0.42f;
        public const float ObstacleHalfWidth = 0.85f;
        public const float CoinCollectRadius = 0.95f;
    }
}
