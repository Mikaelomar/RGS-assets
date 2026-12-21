// Pallets (port of the pallet parts of game/Game.ts and game/Boxes.ts): with the Pallet Jack or the Forklift
// upgrade big deliveries come on a wooden pallet. The pallet jack lets the player push a whole pallet of boxes
// (the forklift lifts one, see Forklift.cs). A pallet that is moved and the boxes resting on it are kinematic and
// move as one piece; set down they are physical again. Empty pallets go back with the next delivery truck.
using System.Collections.Generic;
using UnityEngine;

namespace Supermarket
{
    /// <summary>A pallet with the boxes resting on it, moved as one piece.</summary>
    public class PalletLoad
    {
        public BoxRT pallet;
        public readonly List<BoxRT> riders = new List<BoxRT>();
        /// <summary>Each box's pose in the pallet's frame (Unity space).</summary>
        public readonly List<Matrix4x4> local = new List<Matrix4x4>();
        /// <summary>From the pallet's bottom to the top of the highest box (meters).</summary>
        public float height;
    }

    public class Pallets : MonoBehaviour
    {
        /// <summary>How far the pallet jack lifts the pallet off the floor while pushing.</summary>
        const float JACK_LIFT = 0.03f;
        const float GAP = 0.85f; // from the player to the near edge of the pallet

        GameRoot g;
        PalletLoad pushing;
        float relYaw;   // the pallet's yaw relative to the player's (a multiple of 90 degrees)
        float nearHalf; // half the pallet's size towards the player
        Vector2 pushXZ; // where the pushed pallet is (web)
        float pushRy;
        float jackYaw;  // the handle's direction: follows the player's yaw, so the pallet swings around them
        Transform jack;
        float stuckT, grabT;
        static readonly Collider[] overlaps = new Collider[64];
        static readonly RaycastHit[] rays = new RaycastHit[16];

        public static Pallets Create(GameRoot g)
        {
            var go = new GameObject("Pallets");
            go.transform.SetParent(g.transform, false);
            var p = go.AddComponent<Pallets>();
            p.g = g;
            return p;
        }

        GameState S => g.state;

        public bool Pushing => pushing != null;
        /// <summary>The pushed pallet's position (web x, z): automatic doors open for it.</summary>
        public Vector2 PushXZ => pushXZ;
        public int PushedCount => pushing != null ? pushing.riders.Count : 0;

        // ------------------------------------------------------------------ physics helpers
        /// <summary>Height of the ground (floor, sidewalk, road) at a web point, ignoring loose objects.</summary>
        public static float GroundY(float x, float z)
        {
            int n = Physics.RaycastNonAlloc(WS.U(x, 0.4f, z), Vector3.down, rays, 1.2f, ~(1 << BoxSystem.HELD_LAYER), QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                var c = rays[i].collider;
                if (c == null || c.attachedRigidbody != null || c is CharacterController) continue;
                float y = rays[i].point.y;
                if (rays[i].normal.y < 0.6f || y > 0.12f) continue; // a furniture top is not the ground
                if (y > best) best = y;
            }
            if (!float.IsNegativeInfinity(best)) return best;
            var gr = GameRoot.I;
            return gr != null && gr.store != null && gr.store.IsIndoors(x, z) ? Data.layout.FLOOR_Y : 0;
        }

        /// <summary>True when a box (web center, half extents, Unity rotation) touches no wall, furniture or closed
        /// door. Loose boxes and people do not count: they are pushed aside.</summary>
        public static bool Free(Vector3 centerWeb, Vector3 half, Quaternion rotU, Collider ignore = null)
        {
            int n = Physics.OverlapBoxNonAlloc(WS.U(centerWeb), half, overlaps, rotU, ~(1 << BoxSystem.HELD_LAYER), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = overlaps[i];
                if (c == null || c == ignore || c.attachedRigidbody != null || c is CharacterController) continue;
                return false;
            }
            return true;
        }

        /// <summary>True when nothing at all (not a loose box, not the player) is inside the box.</summary>
        static bool Empty(Vector3 centerWeb, Vector3 half)
        {
            int n = Physics.OverlapBoxNonAlloc(WS.U(centerWeb), half, overlaps, Quaternion.identity, ~(1 << BoxSystem.HELD_LAYER), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (overlaps[i] != null) return false;
            return true;
        }

        /// <summary>A free spot for a new pallet near (x, z): moves aside when boxes already lie there.</summary>
        public bool FreeSpot(float x, float z, out Vector2 spot)
        {
            var offs = new[] { new Vector2(0, 0), new Vector2(1.4f, 0), new Vector2(-1.4f, 0), new Vector2(0, 1.2f), new Vector2(0, -1.2f),
                new Vector2(1.4f, 1.2f), new Vector2(-1.4f, 1.2f), new Vector2(1.4f, -1.2f), new Vector2(-1.4f, -1.2f), new Vector2(2.8f, 0), new Vector2(-2.8f, 0) };
            foreach (var o in offs)
            {
                float px = x + o.x, pz = z + o.y;
                float gy = GroundY(px, pz);
                if (Empty(new Vector3(px, gy + 0.6f, pz), new Vector3(0.62f, 0.55f, 0.52f)))
                {
                    spot = new Vector2(px, pz);
                    return true;
                }
            }
            spot = new Vector2(x, z);
            return false;
        }

        // ------------------------------------------------------------------ loads
        /// <summary>The boxes resting on a box, and the ones resting on those (web ridersOf).</summary>
        public List<BoxRT> RidersOf(BoxRT b)
        {
            var found = new List<BoxRT>();
            var queue = new Queue<BoxRT>();
            queue.Enqueue(b);
            var carry = g.interact != null ? g.interact.carry : null;
            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                if (cur.go == null) continue;
                var t = cur.go.transform;
                foreach (var o in g.boxes.items.Values)
                {
                    if (o == b || o.go == null || o.held || o.s.OnRack || o == carry || found.Contains(o)) continue;
                    var lp = t.InverseTransformPoint(o.go.transform.position);
                    if (Mathf.Abs(lp.y - cur.size.y) > 0.08f) continue;
                    if (Mathf.Abs(lp.x) > cur.size.x / 2 + 0.05f || Mathf.Abs(lp.z) > cur.size.z / 2 + 0.05f) continue;
                    found.Add(o);
                    queue.Enqueue(o);
                }
            }
            return found;
        }

        /// <summary>Takes a pallet and its boxes out of the physics simulation to move them together.</summary>
        public PalletLoad Pick(BoxRT pallet)
        {
            var l = new PalletLoad { pallet = pallet };
            var pt = pallet.go.transform;
            var inv = pt.worldToLocalMatrix;
            float top = pallet.size.y;
            foreach (var r in RidersOf(pallet))
            {
                l.riders.Add(r);
                l.local.Add(inv * r.go.transform.localToWorldMatrix);
                var tp = pt.InverseTransformPoint(r.go.transform.TransformPoint(new Vector3(0, r.size.y, 0)));
                top = Mathf.Max(top, tp.y);
            }
            l.height = top;
            Freeze(pallet);
            foreach (var r in l.riders) Freeze(r);
            return l;
        }

        static void Freeze(BoxRT b)
        {
            b.rb.isKinematic = true;
            b.rb.interpolation = RigidbodyInterpolation.None;
        }

        static void Unfreeze(BoxRT b)
        {
            if (b.go == null || b.held) return;
            b.rb.isKinematic = false;
            b.rb.interpolation = RigidbodyInterpolation.Interpolate;
            Phys.SetVelocity(b.rb, Vector3.zero);
            b.rb.angularVelocity = Vector3.zero;
            b.rb.WakeUp();
        }

        /// <summary>Puts the pallet at a pose (bottom center in web space, web yaw) with its boxes on it.</summary>
        public void Move(PalletLoad l, Vector3 posWeb, float ry)
        {
            var pt = l.pallet.go.transform;
            pt.SetPositionAndRotation(WS.U(posWeb), WS.Yaw(ry));
            var m = pt.localToWorldMatrix;
            for (int i = l.riders.Count - 1; i >= 0; i--)
            {
                var r = l.riders[i];
                if (r.go == null || r.held || !g.boxes.items.ContainsKey(r.s.uid))
                {
                    // an employee took the box, or it was thrown away
                    l.riders.RemoveAt(i);
                    l.local.RemoveAt(i);
                    continue;
                }
                var w = m * l.local[i];
                r.go.transform.SetPositionAndRotation(w.GetColumn(3), w.rotation);
            }
        }

        /// <summary>Physics takes over again (the pallet was set down).</summary>
        public void Drop(PalletLoad l)
        {
            if (l.pallet.go != null) Unfreeze(l.pallet);
            foreach (var r in l.riders) Unfreeze(r);
        }

        /// <summary>The pallet's size along the web x and z axes of a frame turned by rel (a multiple of 90 degrees).</summary>
        public static Vector2 Footprint(BoxRT pallet, float rel)
        {
            bool turned = Mathf.Abs(Mathf.Sin(rel)) > 0.7f;
            return turned ? new Vector2(pallet.size.z, pallet.size.x) : new Vector2(pallet.size.x, pallet.size.z);
        }

        /// <summary>Does the load fit at a pose (pallet bottom center x/z on the ground gy, yaw ry)?</summary>
        public static bool Fits(PalletLoad l, float x, float z, float bottom, float ry)
        {
            float h = Mathf.Max(0.2f, l.height) - 0.03f;
            var half = new Vector3(l.pallet.size.x / 2, h / 2, l.pallet.size.z / 2);
            return Free(new Vector3(x, bottom + 0.03f + h / 2, z), half, WS.Yaw(ry));
        }

        /// <summary>Is the box part of a pallet the player is moving right now (staff leave it alone)?</summary>
        public bool Moving(BoxRT b)
        {
            if (In(pushing, b)) return true;
            return g.forklift != null && In(g.forklift.Load, b);
        }

        static bool In(PalletLoad l, BoxRT b) => l != null && (l.pallet == b || l.riders.Contains(b));

        // ------------------------------------------------------------------ the pallet jack
        public void Grab(BoxRT p)
        {
            if (pushing != null || p == null || p.go == null) return;
            if (g.interact.carry != null)
            {
                Toasts.Show("Put down what you are carrying first", ToastKind.Info, 2.5f, "📦");
                return;
            }
            if (!S.HasUpgrade("palletjack"))
            {
                if (S.HasUpgrade("forklift")) Toasts.Show("Use your forklift to move pallets (or buy the Pallet Jack upgrade)", ToastKind.Info, 3, "🚜");
                else Toasts.Show("Buy the Pallet Jack upgrade (app → Upgrades) to move pallets", ToastKind.Info, 3, "🛻");
                GameAudio.Play("error");
                return;
            }
            if (g.forklift != null && In(g.forklift.Load, p)) return;
            var pl = g.player;
            float pyaw = WS.WebYaw(p.go.transform.eulerAngles.y);
            float rel = Mathf.DeltaAngle(pl.yaw * Mathf.Rad2Deg, pyaw * Mathf.Rad2Deg) * Mathf.Deg2Rad;
            relYaw = Mathf.Round(rel / (Mathf.PI / 2)) * (Mathf.PI / 2);
            nearHalf = Footprint(p, relYaw).y / 2;
            pushing = Pick(p);
            var w = p.WebPos;
            pushXZ = new Vector2(w.x, w.z);
            pushRy = pyaw;
            jackYaw = pl.yaw;
            stuckT = 0;
            grabT = 0.8f; // it glides in front of the player first
            ShowJack(true);
            GameAudio.Play("pickup");
            Haptics.Play("medium");
            int n = pushing.riders.Count;
            Toasts.Show(n > 0 ? $"Pallet jack: moving {n} box{(n == 1 ? "" : "es")}. Set it down where you want it." : "Pallet jack: moving an empty pallet.", ToastKind.Info, 2.5f, "🛻");
        }

        /// <summary>Sets the pushed pallet down where it is.</summary>
        public void Release(bool quiet = false)
        {
            if (pushing == null) return;
            var l = pushing;
            pushing = null;
            ShowJack(false);
            if (l.pallet.go == null) return;
            float gy = GroundY(pushXZ.x, pushXZ.y);
            Move(l, new Vector3(pushXZ.x, gy + 0.004f, pushXZ.y), pushRy);
            Drop(l);
            if (!quiet) GameAudio.Play("thud", l.pallet.WebPos, 0.6f);
        }

        public void Tick(float dt)
        {
            if (pushing == null) return;
            var l = pushing;
            if (l.pallet.go == null || !g.boxes.items.ContainsKey(l.pallet.s.uid))
            {
                pushing = null;
                ShowJack(false);
                return;
            }
            var pl = g.player;
            var pp = pl.WebPos;
            float dist = GAP + nearHalf;
            // the handle turns with the player (a little slower), so the pallet swings around them instead of
            // cutting through them
            float nextYaw = Mathf.MoveTowardsAngle(jackYaw * Mathf.Rad2Deg, pl.yaw * Mathf.Rad2Deg, 260f * dt) * Mathf.Deg2Rad;
            Vector2 Spot(float yaw) => new Vector2(pp.x - Mathf.Sin(yaw) * dist, pp.z - Mathf.Cos(yaw) * dist);
            var next = Vector2.MoveTowards(pushXZ, Spot(nextYaw), 7f * dt);
            float nextRy = Mathf.MoveTowardsAngle(pushRy * Mathf.Rad2Deg, (nextYaw + relYaw) * Mathf.Rad2Deg, 300f * dt) * Mathf.Deg2Rad;
            float gy = GroundY(next.x, next.y);
            bool moved = false;
            if (Fits(l, next.x, next.y, gy + JACK_LIFT, nextRy))
            {
                pushXZ = next;
                pushRy = nextRy;
                jackYaw = nextYaw;
                moved = true;
            }
            else
            {
                // it does not fit turned: follow the player's steps without turning
                var straight = Vector2.MoveTowards(pushXZ, Spot(jackYaw), 7f * dt);
                gy = GroundY(straight.x, straight.y);
                if (Fits(l, straight.x, straight.y, gy + JACK_LIFT, pushRy))
                {
                    moved = (straight - pushXZ).sqrMagnitude > 1e-8f;
                    pushXZ = straight;
                }
                else gy = GroundY(pushXZ.x, pushXZ.y);
            }
            Move(l, new Vector3(pushXZ.x, gy + JACK_LIFT, pushXZ.y), pushRy);
            PlaceJack(gy + JACK_LIFT);
            // stuck behind something while the player walked or turned away: let go of it
            float lag = (pushXZ - Spot(jackYaw)).magnitude;
            float turn = Mathf.Abs(Mathf.DeltaAngle(jackYaw * Mathf.Rad2Deg, pl.yaw * Mathf.Rad2Deg));
            stuckT = !moved && (lag > 0.7f || turn > 75f) ? stuckT + dt : 0;
            if (grabT > 0) grabT -= dt;
            else if (lag > 1.8f || stuckT > 2f)
            {
                Release();
                Toasts.Show("The pallet got stuck, so you set it down", ToastKind.Info, 2.5f, "🛻");
            }
        }

        // ------------------------------------------------------------------ the pallet jack model
        void ShowJack(bool on)
        {
            if (on && jack == null) BuildJack();
            if (jack != null) jack.gameObject.SetActive(on);
        }

        /// <summary>The jack's handle stands at the pallet's edge towards the player.</summary>
        void PlaceJack(float bottom)
        {
            if (jack == null) return;
            float ry = pushRy - relYaw; // web local +z points at the player
            var p = new Vector3(pushXZ.x, bottom - JACK_LIFT, pushXZ.y) + WS.Ry(ry) * new Vector3(0, 0, nearHalf);
            jack.SetPositionAndRotation(WS.U(p), WS.Yaw(ry));
        }

        void BuildJack()
        {
            var b = new MeshBuild();
            Color C(string h) => Data.HexLinear(h);
            var red = C("#c62828");
            var dark = C("#263238");
            var rubber = C("#141414");
            var steel = C("#b0bec5");
            // forks under the pallet
            foreach (var x in new[] { -0.27f, 0.27f })
            {
                b.BoxB(0.16f, 0.045f, 1.05f, red, x, 0.005f, -0.48f);
                b.Cyl(0.035f, 0.06f, rubber, new Vector3(x, 0.035f, -0.95f), Vector3.right, 8);
            }
            // pump unit and steering wheels at the pallet's edge
            b.BoxB(0.42f, 0.07f, 0.12f, red, 0, 0.005f, 0.04f);
            b.BoxB(0.26f, 0.2f, 0.16f, red, 0, 0.07f, 0.1f);
            b.Cyl(0.075f, 0.07f, rubber, new Vector3(-0.08f, 0.075f, 0.16f), Vector3.right, 12);
            b.Cyl(0.075f, 0.07f, rubber, new Vector3(0.08f, 0.075f, 0.16f), Vector3.right, 12);
            b.Cyl(0.03f, 0.22f, steel, new Vector3(0, 0.38f, 0.12f), Vector3.up, 10);
            // the handle leans towards the player
            var a = new Vector3(0, 0.46f, 0.14f);
            var e = new Vector3(0, 1.0f, 0.5f);
            b.Cyl(0.022f, (e - a).magnitude, dark, (a + e) / 2, e - a, 10);
            b.Cyl(0.02f, 0.36f, rubber, new Vector3(0, 1.06f, 0.54f), Vector3.right, 10);
            foreach (var x in new[] { -0.17f, 0.17f }) b.Cyl(0.018f, 0.14f, dark, new Vector3(x, 1.01f, 0.5f), e - a, 8);
            b.Box(0.36f, 0.03f, 0.03f, dark, 0, 0.96f, 0.47f);
            var go = b.Spawn(transform, "pallet_jack", Mats.Lit("pallet_jack", Color.white, null, null, 0.4f, 0.25f));
            jack = go.transform;
        }
    }
}
