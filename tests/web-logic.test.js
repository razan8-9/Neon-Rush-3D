"use strict";
/* Logic tests for the web demo. Run with:  node tests/web-logic.test.js
   The pure rules are extracted from web/index.html (the same code the
   browser runs) and exercised headlessly — no DOM needed. */
const fs = require("fs");
const path = require("path");
const assert = require("assert");

const html = fs.readFileSync(path.join(__dirname, "..", "web", "index.html"), "utf8");
const match = html.match(/<script>([\s\S]*?)<\/script>/);
assert(match, "script block not found in web/index.html");
const tmp = path.join(__dirname, ".extracted-logic.js");
fs.writeFileSync(tmp, match[1]);
let core;
try {
  core = require(tmp);
} finally {
  fs.unlinkSync(tmp);
}
const {
  TUNING, moveLane, laneToX, speedAtDistance, difficulty01, SpawnPlanner,
  ObstacleKind, ObjectPool, ScoreTracker, PlayerMotion,
  isHit, isNearMiss, isCoinCollected, classifySwipe
} = core;

let passed = 0;
function test(name, fn) {
  fn();
  passed++;
  console.log("ok - " + name);
}

test("lanes clamp at the edges", () => {
  assert.strictEqual(moveLane(0, -1), 0);
  assert.strictEqual(moveLane(2, 1), 2);
  assert.strictEqual(moveLane(1, -1), 0);
  assert.strictEqual(laneToX(1), 0);
});

test("speed ramps monotonically and caps", () => {
  assert.strictEqual(speedAtDistance(0), TUNING.startSpeed);
  assert.strictEqual(speedAtDistance(1e6), TUNING.maxSpeed);
  let prev = 0;
  for (let d = 0; d <= 4000; d += 100) {
    assert(speedAtDistance(d) >= prev);
    prev = speedAtDistance(d);
    assert(difficulty01(d) >= 0 && difficulty01(d) <= 1);
  }
});

test("spawn fairness: every row leaves a free lane (40k rows)", () => {
  for (const difficulty of [0, 0.25, 0.5, 0.75, 1]) {
    const planner = new SpawnPlanner(12345);
    for (let i = 0; i < 8000; i++) {
      const row = planner.planRow(difficulty);
      const blocked = row.lanes.filter(Boolean).length;
      assert(blocked <= 2, "row blocked all 3 lanes at difficulty " + difficulty);
      if (row.coinArc) assert.strictEqual(row.lanes[row.coinLane], ObstacleKind.Hurdle);
    }
  }
});

test("seeded planner is deterministic", () => {
  const a = new SpawnPlanner(777), b = new SpawnPlanner(777);
  for (let i = 0; i < 500; i++)
    assert.deepStrictEqual(a.planRow(0.6), b.planRow(0.6));
});

test("object pool reuses instances and respects its cap", () => {
  const pool = new ObjectPool(() => ({}), null, null, 3, 3);
  assert.strictEqual(pool.createdCount, 3);
  const wave = [pool.acquire(), pool.acquire(), pool.acquire()];
  assert.strictEqual(pool.acquire(), null); // capped and exhausted
  wave.forEach(w => assert(pool.release(w)));
  assert.strictEqual(pool.release(wave[0]), false); // double release ignored
  for (let i = 0; i < 3; i++) assert(pool.acquire());
  assert.strictEqual(pool.createdCount, 3); // zero new allocations
});

test("jump clears hurdle height, slide expires, no double jump", () => {
  const motion = new PlayerMotion();
  assert(motion.tryJump());
  assert(!motion.tryJump());
  let peak = 0;
  while (motion.isAirborne) { motion.step(1 / 120); peak = Math.max(peak, motion.height); }
  assert(peak > TUNING.hurdleHeight);
  assert(motion.trySlide());
  motion.step(TUNING.slideDuration + 0.01);
  assert.strictEqual(motion.state, "Grounded");
});

test("collision rules per obstacle kind", () => {
  assert(isHit(ObstacleKind.Barrier, 0, 0, 2, true));
  assert(!isHit(ObstacleKind.Barrier, laneToX(0), laneToX(1), 0, false));
  assert(isHit(ObstacleKind.Hurdle, 0, 0, 0, false));
  assert(!isHit(ObstacleKind.Hurdle, 0, 0, TUNING.hurdleHeight + 0.1, false));
  assert(isHit(ObstacleKind.Overhead, 0, 0, 1.5, false));
  assert(!isHit(ObstacleKind.Overhead, 0, 0, 0, true));
  assert(isNearMiss(ObstacleKind.Barrier, 1, 0));
  assert(!isNearMiss(ObstacleKind.Barrier, 0, 2));
  assert(isCoinCollected(0, 0, 0, 0.6));
  assert(!isCoinCollected(laneToX(0), 0, laneToX(1), 0.6));
});

test("score combines distance, coins and near misses", () => {
  const score = new ScoreTracker();
  score.addDistance(123.9);
  score.addCoin(); score.addCoin(); score.addNearMiss();
  assert.strictEqual(score.score, 123 + 2 * TUNING.coinScore + TUNING.nearMissScore);
});

test("swipe classification", () => {
  assert.strictEqual(classifySwipe(120, 10), "Right");
  assert.strictEqual(classifySwipe(-120, -10), "Left");
  assert.strictEqual(classifySwipe(10, 120), "Up");
  assert.strictEqual(classifySwipe(-10, -120), "Down");
  assert.strictEqual(classifySwipe(5, 5), "None");
});

test("bot simulation: greedy free-lane player survives 3 km, pools stay flat", () => {
  // Headless run of the real spawn/pool/collision rules with a simple bot
  // that steers to the next row's free lane. If spawning were ever unfair
  // (all lanes blocked, rows too dense), the bot would crash.
  const planner = new SpawnPlanner(20261217);
  const pools = {};
  for (const kind of Object.values(ObstacleKind))
    pools[kind] = new ObjectPool(() => ({ kind }), null, null, 24, 24);
  const coinPool = new ObjectPool(() => ({}), null, null, 60, 60);
  const score = new ScoreTracker();
  const motion = new PlayerMotion();
  let lane = 1, playerX = 0, nextRowAt = TUNING.firstRowDistance;
  let obstacles = [], coins = [];
  const dt = 1 / 60;
  let createdAfterWarmup = null;

  for (let frame = 0; frame < 60 * 300 && score.distance < 3000; frame++) {
    const speed = speedAtDistance(score.distance);
    const travel = speed * dt;
    score.addDistance(travel);
    motion.step(dt);

    while (nextRowAt <= score.distance + 95) {
      const z = nextRowAt - score.distance;
      const plan = planner.planRow(difficulty01(nextRowAt));
      plan.lanes.forEach((kind, l) => {
        if (!kind) return;
        const o = pools[kind].acquire();
        if (o) { o.lane = l; o.x = laneToX(l); o.z = z; o.passed = false; obstacles.push(o); }
      });
      if (plan.coinLane >= 0) {
        const arc = [0.6, 1.25, 1.75, 1.25, 0.6];
        arc.forEach((h, i) => {
          const c = coinPool.acquire();
          if (c) {
            c.x = laneToX(plan.coinLane);
            c.height = plan.coinArc ? h : 0.6;
            c.z = z - 3.2 + i * 1.6;
            coins.push(c);
          }
        });
      }
      nextRowAt += core.rowSpacingAtDistance(nextRowAt);
    }

    // Bot: find the nearest row ahead, steer to a lane that is free there.
    const ahead = obstacles.filter(o => o.z > -0.5).sort((a, b) => a.z - b.z);
    if (ahead.length) {
      const rowZ = ahead[0].z;
      const blockedLanes = new Set(
        ahead.filter(o => Math.abs(o.z - rowZ) < 0.5).map(o => o.lane));
      if (blockedLanes.has(lane)) {
        const free = [0, 1, 2].filter(l => !blockedLanes.has(l));
        free.sort((a, b) => Math.abs(a - lane) - Math.abs(b - lane));
        lane = free[0];
      }
    }
    const targetX = laneToX(lane);
    const step = TUNING.laneChangeSpeed * dt;
    playerX += Math.max(-step, Math.min(step, targetX - playerX));

    for (let i = obstacles.length - 1; i >= 0; i--) {
      const o = obstacles[i];
      o.z -= travel;
      assert(!(Math.abs(o.z) < 0.55 &&
               isHit(o.kind, playerX, o.x, motion.height, motion.isSliding)),
             "bot crashed at " + Math.floor(score.distance) + " m");
      if (!o.passed && o.z < -0.6) {
        o.passed = true;
        if (isNearMiss(o.kind, lane, o.lane)) score.addNearMiss();
      }
      if (o.z < -7) { obstacles.splice(i, 1); pools[o.kind].release(o); }
    }
    for (let i = coins.length - 1; i >= 0; i--) {
      const c = coins[i];
      c.z -= travel;
      const got = Math.abs(c.z) < 0.75 &&
        isCoinCollected(playerX, motion.height, c.x, c.height);
      if (got) score.addCoin();
      if (got || c.z < -7) { coins.splice(i, 1); coinPool.release(c); }
    }

    if (score.distance > 300 && createdAfterWarmup === null) {
      createdAfterWarmup =
        Object.values(pools).reduce((n, p) => n + p.createdCount, 0) +
        coinPool.createdCount;
    }
  }

  assert(score.distance >= 3000, "bot only reached " + score.distance + " m");
  const createdAtEnd =
    Object.values(pools).reduce((n, p) => n + p.createdCount, 0) +
    coinPool.createdCount;
  assert.strictEqual(createdAtEnd, createdAfterWarmup,
    "pool allocated new instances during steady-state play");
  assert(score.coins > 0, "bot collected no coins");
  console.log("   bot: " + Math.floor(score.distance) + " m, score " + score.score +
              ", coins " + score.coins + ", near misses " + score.nearMisses +
              ", pooled instances created " + createdAtEnd);
});

console.log("\n" + passed + " tests passed");
