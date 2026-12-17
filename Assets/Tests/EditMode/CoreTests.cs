using System.Collections.Generic;
using NeonRush.Core;
using NUnit.Framework;

namespace NeonRush.Tests
{
    public sealed class LaneMathTests
    {
        [Test]
        public void MoveLane_ClampsAtEdges()
        {
            Assert.AreEqual(0, LaneMath.MoveLane(0, -1));
            Assert.AreEqual(2, LaneMath.MoveLane(2, 1));
            Assert.AreEqual(0, LaneMath.MoveLane(1, -1));
            Assert.AreEqual(2, LaneMath.MoveLane(1, 1));
            Assert.AreEqual(1, LaneMath.MoveLane(1, 0));
        }

        [Test]
        public void LaneToX_CentreLaneIsZero_AndSpacingIsEven()
        {
            Assert.AreEqual(0f, LaneMath.LaneToX(1), 0.0001f);
            Assert.AreEqual(-RunnerTuning.LaneWidth, LaneMath.LaneToX(0), 0.0001f);
            Assert.AreEqual(RunnerTuning.LaneWidth, LaneMath.LaneToX(2), 0.0001f);
        }

        [Test]
        public void XToNearestLane_RoundTrips()
        {
            for (int lane = 0; lane < RunnerTuning.LaneCount; lane++)
                Assert.AreEqual(lane, LaneMath.XToNearestLane(LaneMath.LaneToX(lane)));
        }
    }

    public sealed class SpeedCurveTests
    {
        [Test]
        public void Speed_StartsAtStartSpeed_AndCapsAtMax()
        {
            Assert.AreEqual(RunnerTuning.StartSpeed, SpeedCurve.SpeedAtDistance(0f), 0.0001f);
            Assert.AreEqual(RunnerTuning.MaxSpeed, SpeedCurve.SpeedAtDistance(100000f), 0.0001f);
        }

        [Test]
        public void Speed_IsMonotonic_AndDifficultyStaysInRange()
        {
            float previous = 0f;
            for (float d = 0f; d <= 4000f; d += 100f)
            {
                float speed = SpeedCurve.SpeedAtDistance(d);
                Assert.GreaterOrEqual(speed, previous);
                previous = speed;
                float difficulty = SpeedCurve.Difficulty01(d);
                Assert.GreaterOrEqual(difficulty, 0f);
                Assert.LessOrEqual(difficulty, 1f);
                Assert.GreaterOrEqual(SpeedCurve.RowSpacingAtDistance(d),
                                      RunnerTuning.RowSpacingMin - 0.0001f);
            }
        }
    }

    public sealed class ScoreTrackerTests
    {
        [Test]
        public void Score_CombinesDistanceCoinsAndNearMisses()
        {
            var score = new ScoreTracker();
            score.AddDistance(123.9f);
            score.AddCoin();
            score.AddCoin();
            score.AddNearMiss();
            Assert.AreEqual(123 + 2 * RunnerTuning.CoinScore + RunnerTuning.NearMissScore,
                            score.Score);
        }

        [Test]
        public void Reset_ClearsEverything_AndNegativeDistanceIsIgnored()
        {
            var score = new ScoreTracker();
            score.AddDistance(-50f);
            score.AddCoin();
            score.Reset();
            Assert.AreEqual(0, score.Score);
            Assert.AreEqual(0f, score.DistanceMetres, 0.0001f);
        }
    }

    public sealed class ObjectPoolTests
    {
        private sealed class Widget { }

        [Test]
        public void Acquire_ReusesReleasedInstances_InsteadOfAllocating()
        {
            var pool = new ObjectPool<Widget>(() => new Widget(), prewarm: 3);
            Assert.AreEqual(3, pool.CreatedCount);

            var first = new List<Widget> { pool.Acquire(), pool.Acquire(), pool.Acquire() };
            Assert.AreEqual(3, pool.ActiveCount);
            foreach (Widget widget in first) Assert.IsTrue(pool.Release(widget));

            // Second wave must come entirely from the pool: no new allocations.
            for (int i = 0; i < 3; i++) Assert.IsNotNull(pool.Acquire());
            Assert.AreEqual(3, pool.CreatedCount);
        }

        [Test]
        public void Acquire_ReturnsNull_WhenCappedPoolIsExhausted()
        {
            var pool = new ObjectPool<Widget>(() => new Widget(), maxSize: 2);
            Assert.IsNotNull(pool.Acquire());
            Assert.IsNotNull(pool.Acquire());
            Assert.IsNull(pool.Acquire());
            Assert.AreEqual(2, pool.CreatedCount);
        }

        [Test]
        public void Release_IgnoresDoubleReleaseAndForeignObjects()
        {
            var pool = new ObjectPool<Widget>(() => new Widget());
            Widget widget = pool.Acquire();
            Assert.IsTrue(pool.Release(widget));
            Assert.IsFalse(pool.Release(widget));          // double release
            Assert.IsFalse(pool.Release(new Widget()));    // foreign object
            Assert.IsFalse(pool.Release(null));
            Assert.AreEqual(1, pool.InactiveCount);       // no duplicates crept in
        }

        [Test]
        public void Callbacks_FireOnAcquireAndRelease_AndReleaseAllEmptiesActive()
        {
            int acquired = 0, released = 0;
            var pool = new ObjectPool<Widget>(() => new Widget(),
                                              _ => acquired++, _ => released++);
            pool.Acquire();
            pool.Acquire();
            pool.ReleaseAll();
            Assert.AreEqual(2, acquired);
            Assert.AreEqual(2, released);
            Assert.AreEqual(0, pool.ActiveCount);
            Assert.AreEqual(2, pool.InactiveCount);
        }
    }

    public sealed class SpawnPlannerTests
    {
        [Test]
        public void EveryRow_LeavesAtLeastOneFreeLane_AtAllDifficulties()
        {
            // The core fairness guarantee: no row may block all three lanes.
            foreach (float difficulty in new[] { 0f, 0.25f, 0.5f, 0.75f, 1f })
            {
                var planner = new SpawnPlanner(12345);
                for (int i = 0; i < 2000; i++)
                {
                    RowPlan row = planner.PlanRow(difficulty);
                    Assert.IsTrue(row.HasFreeLane,
                                  "row blocked all lanes at difficulty " + difficulty);
                    Assert.LessOrEqual(row.BlockedLaneCount, 2);
                }
            }
        }

        [Test]
        public void SameSeed_ProducesSameSequence()
        {
            var a = new SpawnPlanner(777);
            var b = new SpawnPlanner(777);
            for (int i = 0; i < 200; i++)
            {
                RowPlan rowA = a.PlanRow(0.6f);
                RowPlan rowB = b.PlanRow(0.6f);
                Assert.AreEqual(rowA.CoinLane, rowB.CoinLane);
                for (int lane = 0; lane < RunnerTuning.LaneCount; lane++)
                    Assert.AreEqual(rowA.Lanes[lane], rowB.Lanes[lane]);
            }
        }

        [Test]
        public void CoinLane_IsAlwaysValid_AndArcCoinsSitOverHurdles()
        {
            var planner = new SpawnPlanner(20261217);
            for (int i = 0; i < 2000; i++)
            {
                RowPlan row = planner.PlanRow(0.8f);
                if (row.CoinLane < 0) continue;
                Assert.Less(row.CoinLane, RunnerTuning.LaneCount);
                if (row.CoinArc)
                    Assert.AreEqual(ObstacleKind.Hurdle, row.Lanes[row.CoinLane]);
            }
        }

        [Test]
        public void HigherDifficulty_BlocksTwoLanesMoreOften()
        {
            Assert.Greater(TwoLaneShare(1f), TwoLaneShare(0f) + 0.2f);
        }

        private static float TwoLaneShare(float difficulty)
        {
            var planner = new SpawnPlanner(99);
            int twoLane = 0;
            const int rows = 2000;
            for (int i = 0; i < rows; i++)
                if (planner.PlanRow(difficulty).BlockedLaneCount == 2) twoLane++;
            return (float)twoLane / rows;
        }
    }

    public sealed class PlayerMotionTests
    {
        [Test]
        public void Jump_RisesAboveHurdleHeight_AndLands()
        {
            var motion = new PlayerMotion();
            Assert.IsTrue(motion.TryJump());
            float peak = 0f;
            for (int i = 0; i < 240 && motion.IsAirborne; i++)
            {
                motion.Step(1f / 120f);
                peak = System.Math.Max(peak, motion.Height);
            }
            Assert.Greater(peak, RunnerTuning.HurdleHeight);
            Assert.AreEqual(VerticalState.Grounded, motion.State);
            Assert.AreEqual(0f, motion.Height, 0.0001f);
        }

        [Test]
        public void NoDoubleJump_ButSlideCanBeCancelledIntoJump()
        {
            var motion = new PlayerMotion();
            Assert.IsTrue(motion.TryJump());
            Assert.IsFalse(motion.TryJump());
            motion.Reset();
            Assert.IsTrue(motion.TrySlide());
            Assert.IsTrue(motion.IsSliding);
            Assert.IsTrue(motion.TryJump());
            Assert.IsTrue(motion.IsAirborne);
        }

        [Test]
        public void Slide_ExpiresAfterDuration()
        {
            var motion = new PlayerMotion();
            motion.TrySlide();
            motion.Step(RunnerTuning.SlideDuration + 0.01f);
            Assert.AreEqual(VerticalState.Grounded, motion.State);
        }

        [Test]
        public void AirSlide_FastFalls_AndLandsIntoSlide()
        {
            var motion = new PlayerMotion();
            motion.TryJump();
            motion.Step(0.2f);
            Assert.IsTrue(motion.TrySlide());
            for (int i = 0; i < 240 && motion.IsAirborne; i++)
                motion.Step(1f / 120f);
            Assert.IsTrue(motion.IsSliding);
        }
    }

    public sealed class CollisionRulesTests
    {
        [Test]
        public void Barrier_HitsInSameLane_MissesInOtherLane()
        {
            Assert.IsTrue(CollisionRules.IsHit(ObstacleKind.Barrier, 0f, 0f, 0f, false));
            Assert.IsTrue(CollisionRules.IsHit(ObstacleKind.Barrier, 0f, 0f, 2f, true));
            Assert.IsFalse(CollisionRules.IsHit(
                ObstacleKind.Barrier, LaneMath.LaneToX(0), LaneMath.LaneToX(1), 0f, false));
        }

        [Test]
        public void Hurdle_HitsGrounded_MissesWhenJumpClearsIt()
        {
            Assert.IsTrue(CollisionRules.IsHit(ObstacleKind.Hurdle, 0f, 0f, 0f, false));
            Assert.IsFalse(CollisionRules.IsHit(
                ObstacleKind.Hurdle, 0f, 0f, RunnerTuning.HurdleHeight + 0.1f, false));
        }

        [Test]
        public void Overhead_HitsStandingAndJumping_MissesWhenSliding()
        {
            Assert.IsTrue(CollisionRules.IsHit(ObstacleKind.Overhead, 0f, 0f, 0f, false));
            Assert.IsTrue(CollisionRules.IsHit(ObstacleKind.Overhead, 0f, 0f, 1.5f, false));
            Assert.IsFalse(CollisionRules.IsHit(ObstacleKind.Overhead, 0f, 0f, 0f, true));
        }

        [Test]
        public void NearMiss_OnlyForAdjacentBarrier()
        {
            Assert.IsTrue(CollisionRules.IsNearMiss(ObstacleKind.Barrier, 1, 0));
            Assert.IsTrue(CollisionRules.IsNearMiss(ObstacleKind.Barrier, 1, 2));
            Assert.IsFalse(CollisionRules.IsNearMiss(ObstacleKind.Barrier, 0, 2));
            Assert.IsFalse(CollisionRules.IsNearMiss(ObstacleKind.Hurdle, 1, 0));
        }

        [Test]
        public void Coin_CollectedWhenClose_NotFromNextLane()
        {
            Assert.IsTrue(CollisionRules.IsCoinCollected(0f, 0f, 0f, 0.6f));
            Assert.IsFalse(CollisionRules.IsCoinCollected(
                LaneMath.LaneToX(0), 0f, LaneMath.LaneToX(1), 0.6f));
        }
    }

    public sealed class SwipeClassifierTests
    {
        [Test]
        public void ClassifiesFourDirections_AndIgnoresSmallDrags()
        {
            Assert.AreEqual(SwipeDirection.Right, SwipeClassifier.Classify(120f, 10f));
            Assert.AreEqual(SwipeDirection.Left, SwipeClassifier.Classify(-120f, -10f));
            Assert.AreEqual(SwipeDirection.Up, SwipeClassifier.Classify(10f, 120f));
            Assert.AreEqual(SwipeDirection.Down, SwipeClassifier.Classify(-10f, -120f));
            Assert.AreEqual(SwipeDirection.None, SwipeClassifier.Classify(12f, -8f));
        }
    }
}
