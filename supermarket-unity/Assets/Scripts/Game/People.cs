// The people layer shared by everybody who walks around: the walkable grid, spawning and removing the realistic
// characters, the list of agents that keep their distance from each other, and the pedestrians on both sidewalks
// (some stop to text or to look at the shop windows). Customers (CustomerSystem) and the checkout
// (CheckoutSystem) spawn their people here.
using System.Collections.Generic;
using Supermarket.Characters;
using UnityEngine;

namespace Supermarket
{
    public class People : MonoBehaviour
    {
        enum Phase { Walk, Pause }

        sealed class Pedestrian
        {
            public Agent agent;
            public AvatarDef def;
            public Phase phase;
            public float timer, exitX, exitZ, pauseX = float.NaN;
        }

        /// <summary>How many people walk past on the sidewalks in the daytime (a couple at night).</summary>
        public int maxPedestrians = 7;
        public NavGrid nav;
        /// <summary>Everybody walking (pedestrians, customers, staff): they keep their distance from each other.</summary>
        public readonly List<Agent> agents = new List<Agent>();
        /// <summary>Called after furniture was added, moved or removed (the checkout re-reads its counters).</summary>
        public event System.Action Changed;

        GameRoot g;
        public readonly System.Random rng = new System.Random();
        readonly List<Pedestrian> pedestrians = new List<Pedestrian>();
        readonly Dictionary<Agent, AvatarDef> avatars = new Dictionary<Agent, AvatarDef>();
        readonly HashSet<string> inUse = new HashSet<string>();
        float pedestrianT = 1.5f;

        // sidewalk stretches where a pedestrian may stop (away from the entrances at x = 12 and 44)
        static readonly Vector2[] pauseRanges = { new Vector2(-24, 4), new Vector2(18, 38), new Vector2(50, 70) };

        public static People Create(GameRoot g)
        {
            var go = new GameObject("People");
            go.transform.SetParent(g.transform, false);
            var p = go.AddComponent<People>();
            p.g = g;
            p.nav = new NavGrid(g.store);
            CharacterLibrary.Load();
            // the street is not empty when the game starts
            for (int i = 0; i < 4; i++) p.SpawnPedestrian(true);
            return p;
        }

        public float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        public bool Chance(float p) => rng.NextDouble() < p;
        public T Pick<T>(IList<T> list) => list[rng.Next(list.Count)];

        /// <summary>Call after furniture is added, moved or removed: rebuilds the walkable grid.</summary>
        public void FurnitureChanged()
        {
            nav.MarkDirty();
            Changed?.Invoke();
        }

        /// <summary>Removes every pedestrian and starts over (after loading another game).</summary>
        public void ResetAll()
        {
            foreach (var p in pedestrians) Despawn(p.agent);
            pedestrians.Clear();
            pedestrianT = 1.5f;
            nav.MarkDirty();
            for (int i = 0; i < 4; i++) SpawnPedestrian(true);
        }

        // ------------------------------------------------------------------ characters
        /// <summary>A character for the role ("customer", "staff", ...) that nobody else is wearing right now if possible.</summary>
        public AvatarDef PickAvatar(string role)
        {
            inUse.Clear();
            foreach (var d in avatars.Values) if (d != null) inUse.Add(d.id);
            return CharacterLibrary.Pick(role, rng, null, inUse);
        }

        /// <summary>An avatar for an employee of the right gender: the role's own characters first (staff, security,
        /// bakery), then the other staff characters, then customer characters that nobody is wearing right now.</summary>
        public AvatarDef PickAvatarFor(string role, string gender)
        {
            inUse.Clear();
            foreach (var d in avatars.Values) if (d != null) inUse.Add(d.id);
            foreach (var r in new[] { role, "staff", "customer" })
            {
                var def = CharacterLibrary.Pick(r, rng, gender, inUse);
                if (def != null && !inUse.Contains(def.id)) return def;
            }
            return CharacterLibrary.Pick("customer", rng, gender, inUse) ?? CharacterLibrary.Pick("customer", rng, null, inUse);
        }

        /// <summary>True when somebody in the world is wearing this character right now.</summary>
        public bool AvatarInUse(string id)
        {
            foreach (var d in avatars.Values) if (d != null && d.id == id) return true;
            return false;
        }

        /// <summary>Puts a character into the world at a web-space position, facing a web yaw.</summary>
        public Agent SpawnAgent(AvatarDef def, float x, float z, float yaw, float speed, bool staff)
        {
            var human = CharacterLibrary.Spawn(def, transform);
            human.idleState = Chance(0.5f) ? "idle" : "idle2";
            float s = def != null && def.gender == "m" ? R(0.96f, 1.04f) : R(0.95f, 1.03f);
            human.transform.localScale = new Vector3(s, s, s);
            var a = new Agent(human, rng) { staff = staff, maxSpeed = speed };
            a.Place(x, z, yaw);
            agents.Add(a);
            avatars[a] = def;
            return a;
        }

        public void Despawn(Agent a)
        {
            if (a == null) return;
            Bubbles.Remove(a);
            agents.Remove(a);
            avatars.Remove(a);
            if (a.human != null) Destroy(a.human.gameObject);
        }

        /// <summary>Head height of an agent in Unity space (for people looking at each other).</summary>
        public static Vector3 HeadOf(Agent a) => WS.U(a.pos) + Vector3.up * (1.6f * a.human.transform.localScale.y);

        /// <summary>The player's eyes when they are close to the agent (people glance at you).</summary>
        public Vector3? PlayerEye(Agent a, float maxD)
        {
            if (g.player == null || g.player.cam == null || g.checkout != null && g.checkout.PlayerAtRegister) return null;
            var eye = g.player.cam.transform.position;
            var me = WS.U(a.pos);
            float dx = eye.x - me.x, dz = eye.z - me.z;
            return dx * dx + dz * dz < maxD * maxD ? eye : (Vector3?)null;
        }

        // ------------------------------------------------------------------ pedestrians
        void SpawnPedestrian(bool midway)
        {
            var def = PickAvatar("customer");
            if (def == null) return;
            bool east = Chance(0.5f);
            bool far = Chance(0.3f);
            // store side between the shop front and the lamp posts (z 4.5); far side between the lamps and the trees
            float z = far ? R(16.5f, 17.3f) : R(1.4f, 3.9f);
            float x = midway ? R(-28, 76) : east ? R(-52, -34) : R(84, 106);
            float speed = def.gender == "m" ? R(1.0f, 1.3f) : R(1.05f, 1.35f);
            var p = new Pedestrian
            {
                def = def,
                phase = Phase.Walk,
                exitX = east ? R(86, 108) : R(-54, -36),
                exitZ = far ? Mathf.Clamp(z + R(-0.3f, 0.3f), 16.45f, 17.35f) : Mathf.Clamp(z + R(-0.4f, 0.4f), 1.3f, 4.0f),
            };
            p.agent = SpawnAgent(def, x, z, east ? Mathf.PI / 2 : -Mathf.PI / 2, speed, false);
            if (!p.agent.GoTo(p.exitX, p.exitZ, nav)) { Despawn(p.agent); return; }
            if (!far && Chance(0.3f))
            {
                var r = pauseRanges[rng.Next(pauseRanges.Length)];
                float px = R(r.x, r.y);
                if (px > Mathf.Min(x, p.exitX) + 4 && px < Mathf.Max(x, p.exitX) - 4) p.pauseX = px;
            }
            if (Chance(0.2f)) CarriedProp.Of(p.agent.human).Set(PropKind.Bag, Pick(BagColors));
            pedestrians.Add(p);
        }

        /// <summary>The store's shopping bags.</summary>
        public static readonly string[] BagColors = { "#d32f2f", "#ffffff", "#1e88e5" };

        // ------------------------------------------------------------------ update
        /// <summary>Called by GameRoot every frame (after the player was added to the door sensors).</summary>
        public void Tick(float dt)
        {
            if (dt <= 0) return;
            dt = Mathf.Min(dt, 0.1f);
            var playerXZ = g.player != null ? g.player.WebXZ : new Vector2(9999, 9999);
            float hour = g.state.minutes / 60f; // runs past 24:00 until the next day starts
            bool day = hour >= 7 && hour < 22;
            pedestrianT -= dt;
            if (pedestrianT <= 0)
            {
                pedestrianT = R(2f, 5f);
                if (pedestrians.Count < (day ? maxPedestrians : 2)) SpawnPedestrian(false);
            }
            for (int i = pedestrians.Count - 1; i >= 0; i--)
            {
                var p = pedestrians[i];
                p.agent.Update(dt, nav, agents, playerXZ);
                if (Step(p, dt))
                {
                    pedestrians.RemoveAt(i);
                    Despawn(p.agent);
                }
            }
        }

        /// <summary>The doors open for the people walking through them: the staff open every door, customers only the
        /// doors meant for them. Pedestrians just walking past on the sidewalk do not open the entrance.</summary>
        public void AddDoorAgents(List<Vector2> staffInto, List<Vector2> publicInto)
        {
            foreach (var a in agents)
            {
                if (a.hidden) continue;
                if (a.staff) staffInto.Add(a.XZ);
                else if (!IsPedestrian(a)) publicInto.Add(a.XZ);
            }
        }

        bool IsPedestrian(Agent a)
        {
            foreach (var p in pedestrians) if (p.agent == a) return true;
            return false;
        }

        /// <summary>Advances a pedestrian; returns true when they should be removed.</summary>
        bool Step(Pedestrian p, float dt)
        {
            var a = p.agent;
            var h = a.human;
            p.timer -= dt;
            h.LookAt(PlayerEye(a, 2.6f));
            switch (p.phase)
            {
                case Phase.Walk:
                    if (!float.IsNaN(p.pauseX) && Mathf.Abs(a.pos.x - p.pauseX) < 0.5f)
                    {
                        p.pauseX = float.NaN;
                        a.Stop();
                        a.faceYaw = a.pos.z < 10 ? Mathf.PI : 0; // towards the shop windows
                        p.phase = Phase.Pause;
                        p.timer = R(3f, 7f);
                        h.Play(Chance(0.5f) ? "phone" : "look", 0.35f);
                        return false;
                    }
                    return a.arrived;
                case Phase.Pause:
                    if (p.timer <= 0)
                    {
                        p.phase = Phase.Walk;
                        if (!a.GoTo(p.exitX, p.exitZ, nav)) return true;
                    }
                    return false;
            }
            return false;
        }
    }
}
