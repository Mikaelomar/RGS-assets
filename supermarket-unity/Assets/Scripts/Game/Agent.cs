// A walking person: path following on the NavGrid, separation from other people and the player, simple
// stuck recovery, and the realistic character (HumanAnimator) placed and animated from the movement.
// Port of game/Agent.ts; positions and yaw are in WEB space.
using System.Collections.Generic;
using Supermarket.Characters;
using UnityEngine;

namespace Supermarket
{
    public class Agent
    {
        static int nextId = 1;
        public readonly int id = nextId++;
        public readonly HumanAnimator human;
        public Vector3 pos;
        public float yaw;
        public List<Vector2> path = new List<Vector2>();
        public int pathIdx;
        public float maxSpeed = 1.2f;
        public float speed;
        public bool staff;
        public bool arrived = true;
        public bool hidden;
        public float? faceYaw;
        public float radius = 0.26f;
        float stuckT;
        Vector3 lastPos;
        Vector2? goal;
        readonly float jitter;
        readonly System.Random rng;

        public Agent(HumanAnimator human, System.Random rng)
        {
            this.human = human;
            this.rng = rng;
            jitter = ((float)rng.NextDouble() - 0.5f) * 0.3f;
        }

        public Vector2? Destination => goal;
        public Vector2 XZ => new Vector2(pos.x, pos.z);

        public void Place(float x, float z, float webYaw)
        {
            pos = new Vector3(x, GroundY(x, z), z);
            lastPos = pos;
            yaw = webYaw;
            Sync(0);
        }

        /// <summary>Returns false if no path could be found.</summary>
        public bool GoTo(float x, float z, NavGrid nav)
        {
            var p = nav.Find(pos.x, pos.z, x, z, staff);
            goal = new Vector2(x, z);
            if (p == null)
            {
                path.Clear();
                arrived = true;
                return false;
            }
            path = p;
            pathIdx = 0;
            arrived = false;
            stuckT = 0;
            faceYaw = null;
            return true;
        }

        /// <summary>Walks straight to (x, z) without path finding (short moves, e.g. back behind a counter).</summary>
        public void WalkTo(float x, float z)
        {
            path = new List<Vector2> { new Vector2(x, z) };
            pathIdx = 0;
            goal = new Vector2(x, z);
            arrived = false;
            stuckT = 0;
            faceYaw = null;
        }

        public void Stop()
        {
            path.Clear();
            arrived = true;
        }

        static float GroundY(float x, float z)
        {
            var st = Data.street;
            if (z > st.roadZ0 && z < st.roadZ1) return st.roadY;
            return z < 0 ? Data.layout.FLOOR_Y : 0;
        }

        static float DampAngle(float a, float b, float k, float dt)
        {
            float d = Mathf.Repeat(b - a + Mathf.PI, Mathf.PI * 2) - Mathf.PI;
            return a + d * (1 - Mathf.Exp(-k * dt));
        }

        public void Update(float dt, NavGrid nav, List<Agent> others, Vector2 player)
        {
            float vx = 0, vz = 0;
            if (!arrived && path.Count > 0)
            {
                var t = path[pathIdx];
                bool last = pathIdx == path.Count - 1;
                float dx = t.x - pos.x, dz = t.y - pos.z;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                float reach = last ? 0.12f : 0.45f;
                if (d < reach)
                {
                    if (last)
                    {
                        arrived = true;
                        path.Clear();
                    }
                    else pathIdx++;
                }
                else
                {
                    dx /= d;
                    dz /= d;
                    float target = maxSpeed * (last ? Mathf.Min(1, d / 0.6f + 0.25f) : 1);
                    speed += (target - speed) * Mathf.Min(1, dt * 4);
                    vx = dx * speed;
                    vz = dz * speed;
                    if (!last && d > 2)
                    {
                        // lane keeping so crowds do not walk single file
                        vx += -dz * jitter * 0.3f;
                        vz += dx * jitter * 0.3f;
                    }
                }
            }
            if (arrived) speed += (0 - speed) * Mathf.Min(1, dt * 8);
            // separation
            float sx = 0, sz = 0;
            foreach (var o in others)
            {
                if (o == this || o.hidden) continue;
                float ox = pos.x - o.pos.x, oz = pos.z - o.pos.z;
                float d2 = ox * ox + oz * oz;
                if (d2 > 0.6f * 0.6f || d2 < 1e-6f) continue;
                float d = Mathf.Sqrt(d2);
                float push = (0.6f - d) / 0.6f;
                sx += ox / d * push;
                sz += oz / d * push;
            }
            float px = pos.x - player.x, pz = pos.z - player.y;
            float pd = Mathf.Sqrt(px * px + pz * pz);
            if (pd < 0.7f && pd > 1e-4f)
            {
                sx += px / pd * (0.7f - pd) * 2;
                sz += pz / pd * (0.7f - pd) * 2;
            }
            float sepK = arrived ? 0.6f : 1.1f;
            float nx = pos.x + (vx + sx * sepK) * dt;
            float nz = pos.z + (vz + sz * sepK) * dt;
            // separation must not push people into shelves or walls
            if ((sx != 0 || sz != 0) && !nav.Walkable(nx, nz, staff) && nav.Walkable(pos.x, pos.z, staff))
            {
                nx = pos.x + vx * dt;
                nz = pos.z + vz * dt;
            }
            pos.x = nx;
            pos.z = nz;
            pos.y = GroundY(nx, nz);
            // facing
            float mv = Mathf.Sqrt(vx * vx + vz * vz);
            if (mv > 0.15f) yaw = DampAngle(yaw, Mathf.Atan2(vx, vz), 10, dt);
            else if (faceYaw.HasValue) yaw = DampAngle(yaw, faceYaw.Value, 8, dt);
            // stuck detection
            if (!arrived)
            {
                float moved = Vector3.Distance(pos, lastPos);
                if (moved < 0.15f * dt) stuckT += dt;
                else stuckT = Mathf.Max(0, stuckT - dt);
                if (stuckT > 2.5f && goal.HasValue)
                {
                    stuckT = 0;
                    // a small sidestep, but never into a shelf or a wall (from there the way on could be through it)
                    for (int i = 0; i < 6; i++)
                    {
                        float jx = pos.x + ((float)rng.NextDouble() - 0.5f) * 0.4f;
                        float jz = pos.z + ((float)rng.NextDouble() - 0.5f) * 0.4f;
                        if (!nav.Walkable(jx, jz, staff)) continue;
                        pos.x = jx;
                        pos.z = jz;
                        break;
                    }
                    GoTo(goal.Value.x, goal.Value.y, nav);
                }
            }
            lastPos = pos;
            Sync(mv);
        }

        void Sync(float moveSpeed)
        {
            if (human == null) return;
            var t = human.transform;
            if (t.gameObject.activeSelf == hidden) t.gameObject.SetActive(!hidden);
            t.localPosition = WS.U(pos);
            t.localRotation = CharacterLibrary.FacingWebYaw(yaw);
            human.Locomote(moveSpeed);
        }
    }
}
