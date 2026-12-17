using System;

namespace NeonRush.Core
{
    /// <summary>
    /// Run statistics and scoring. Score is derived, never accumulated by
    /// hand, so distance / coins / near-misses can never drift out of sync
    /// with the displayed total.
    /// </summary>
    public sealed class ScoreTracker
    {
        public float DistanceMetres { get; private set; }
        public int Coins { get; private set; }
        public int NearMisses { get; private set; }

        public int Score
        {
            get
            {
                return (int)Math.Floor(DistanceMetres) * RunnerTuning.ScorePerMetre
                       + Coins * RunnerTuning.CoinScore
                       + NearMisses * RunnerTuning.NearMissScore;
            }
        }

        public void AddDistance(float metres)
        {
            if (metres > 0f) DistanceMetres += metres;
        }

        public void AddCoin() { Coins++; }

        public void AddNearMiss() { NearMisses++; }

        public void Reset()
        {
            DistanceMetres = 0f;
            Coins = 0;
            NearMisses = 0;
        }
    }
}
