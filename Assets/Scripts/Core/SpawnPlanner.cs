using System;

namespace NeonRush.Core
{
    public enum ObstacleKind
    {
        /// <summary>Full-height block. The only answer is another lane.</summary>
        Barrier = 0,
        /// <summary>Low block. Jump it (or change lane).</summary>
        Hurdle = 1,
        /// <summary>High block. Slide under it (or change lane).</summary>
        Overhead = 2,
    }

    /// <summary>One planned obstacle row: what sits in each lane, plus coins.</summary>
    public sealed class RowPlan
    {
        /// <summary>Obstacle per lane, or null for a free lane. Length = LaneCount.</summary>
        public ObstacleKind?[] Lanes { get; }
        /// <summary>Lane that carries a coin line, or -1 for none.</summary>
        public int CoinLane { get; }
        /// <summary>True when the coins arc over a hurdle, rewarding the jump.</summary>
        public bool CoinArc { get; }

        public RowPlan(ObstacleKind?[] lanes, int coinLane, bool coinArc)
        {
            Lanes = lanes;
            CoinLane = coinLane;
            CoinArc = coinArc;
        }

        public int BlockedLaneCount
        {
            get
            {
                int count = 0;
                foreach (ObstacleKind? lane in Lanes)
                    if (lane.HasValue) count++;
                return count;
            }
        }

        public bool HasFreeLane
        {
            get { return BlockedLaneCount < Lanes.Length; }
        }
    }

    /// <summary>
    /// Small deterministic RNG (xorshift32). Using our own generator instead
    /// of System.Random/UnityEngine.Random means a seed produces the exact
    /// same obstacle sequence in the Unity game, the EditMode tests and the
    /// JavaScript web demo — runs are reproducible and bugs are replayable.
    /// </summary>
    public sealed class SeededRng
    {
        private uint _state;

        public SeededRng(int seed)
        {
            _state = seed == 0 ? 0x9E3779B9u : (uint)seed;
        }

        public uint NextUInt()
        {
            uint x = _state;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _state = x;
            return x;
        }

        /// <summary>Uniform float in [0, 1).</summary>
        public float NextFloat()
        {
            return (NextUInt() >> 8) * (1f / 16777216f);
        }

        /// <summary>Uniform int in [0, exclusiveMax).</summary>
        public int NextInt(int exclusiveMax)
        {
            if (exclusiveMax <= 0) throw new ArgumentOutOfRangeException(nameof(exclusiveMax));
            return (int)(NextFloat() * exclusiveMax);
        }
    }

    /// <summary>
    /// Procedural obstacle-row generation with a hard fairness guarantee:
    /// every row leaves at least one lane completely free, so there is always
    /// a survivable path that needs no jump/slide timing. Difficulty raises
    /// the chance of blocking two lanes (never three) and mixes in
    /// jump/slide obstacles.
    /// </summary>
    public sealed class SpawnPlanner
    {
        private readonly SeededRng _rng;

        public SpawnPlanner(int seed)
        {
            _rng = new SeededRng(seed);
        }

        /// <param name="difficulty01">0 = gentle start, 1 = top speed.</param>
        public RowPlan PlanRow(float difficulty01)
        {
            float d = Math.Max(0f, Math.Min(1f, difficulty01));
            var lanes = new ObstacleKind?[RunnerTuning.LaneCount];

            // Occasional breather row with only coins, more common early on.
            if (_rng.NextFloat() < 0.12f - 0.07f * d)
            {
                return new RowPlan(lanes, _rng.NextInt(RunnerTuning.LaneCount), false);
            }

            // Block 1 lane early, increasingly 2 lanes later. Never 3:
            // the free lane is the fairness guarantee.
            float twoLaneChance = 0.15f + 0.65f * d;
            int blocked = _rng.NextFloat() < twoLaneChance ? 2 : 1;

            int freeLane = _rng.NextInt(RunnerTuning.LaneCount);
            int singleBlockedLane = _rng.NextInt(RunnerTuning.LaneCount);
            for (int lane = 0; lane < RunnerTuning.LaneCount; lane++)
            {
                if (blocked == 2 && lane == freeLane) continue;
                if (blocked == 1 && lane != singleBlockedLane) continue;
                lanes[lane] = PickKind(d);
            }

            // Coins: usually guide the player into the free lane; sometimes
            // arc over a hurdle so the jump is rewarded instead.
            int coinLane = -1;
            bool coinArc = false;
            float coinRoll = _rng.NextFloat();
            if (coinRoll < 0.55f)
            {
                coinLane = FirstFreeLane(lanes);
            }
            else if (coinRoll < 0.8f)
            {
                for (int lane = 0; lane < lanes.Length; lane++)
                {
                    if (lanes[lane] == ObstacleKind.Hurdle)
                    {
                        coinLane = lane;
                        coinArc = true;
                        break;
                    }
                }
                if (coinLane < 0) coinLane = FirstFreeLane(lanes);
            }

            return new RowPlan(lanes, coinLane, coinArc);
        }

        private ObstacleKind PickKind(float difficulty01)
        {
            float roll = _rng.NextFloat();
            // Barriers dominate early (teach lane switching); jump/slide
            // obstacles take over as difficulty rises.
            float barrierChance = 0.6f - 0.3f * difficulty01;
            if (roll < barrierChance) return ObstacleKind.Barrier;
            return roll < barrierChance + (1f - barrierChance) / 2f
                ? ObstacleKind.Hurdle
                : ObstacleKind.Overhead;
        }

        private static int FirstFreeLane(ObstacleKind?[] lanes)
        {
            for (int lane = 0; lane < lanes.Length; lane++)
                if (!lanes[lane].HasValue) return lane;
            return -1;
        }
    }
}
