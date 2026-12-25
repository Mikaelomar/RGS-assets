// The drivable forklift (upgrade "forklift", port of game/Forklift.ts): lift whole pallets of boxes and move them
// fast between the delivery spot and the warehouse. Not allowed on the customer sales floor or the road. Parked it
// is a solid obstacle that people walk around; while driving it pushes loose boxes aside and stops for people.
// Its position is saved in the state as "forklift": { x, z, ry }.
using UnityEngine;

namespace Supermarket
{
    public class Forklift : MonoBehaviour
    {
        /// <summary>Where a new forklift is parked: on the sidewalk next to the delivery spot, facing it.</summary>
        public const float PARK_X = -10.4f, PARK_Z = 2.6f, PARK_RY = -Mathf.PI / 2;
        const float FORK_Z = -1.85f; // fork center in local coordinates (forward = -z)
        const float EYE_Y = 1.98f;
        const float MAX_FWD = 4.4f, MAX_REV = 2.0f;
        const float FORK_DOWN = 0.06f, FORK_UP = 0.32f;
        // the body in local web coordinates
        const float BODY_HW = 0.6f, BODY_Z0 = -1.28f, BODY_Z1 = 1.3f, BODY_Y0 = 0.1f, BODY_Y1 = 2.3f;

        GameRoot g;
        Transform root, carriage;
        Rigidbody rb;
        BoxCollider bodyCol, parkedCol;
        /// <summary>The player sits in the driver's seat.</summary>
        public bool driving;
        float x, z, ry, groundY, speed, forkY = FORK_DOWN, beepT, warnT, honkT, stuckT;
        PalletLoad load;
        bool lowering;
        float loadRel;             // the pallet's final yaw on the forks relative to the forklift (a multiple of 90 degrees)
        float loadLX, loadLZ, loadYaw; // where the pallet is on the forks right now (it slides into place)
        static readonly Collider[] hits = new Collider[16];

        public static Forklift Create(GameRoot g)
        {
            var go = new GameObject("Forklift");
            go.transform.SetParent(g.transform, false);
            var f = go.AddComponent<Forklift>();
            f.g = g;
            return f;
        }

        GameState S => g.state;
        public bool Owned => S.HasUpgrade("forklift");
        /// <summary>Owned and standing somewhere, nobody in it.</summary>
        public bool Parked => !driving && root != null && root.gameObject.activeSelf;
        public bool Carrying => load != null;
        public PalletLoad Load => load;
        /// <summary>Engine sound level (0 when nobody drives).</summary>
        public float EngineLevel => driving ? 0.22f + Mathf.Abs(speed) * 0.07f : 0;
        /// <summary>Box around the forklift for aiming at it (web space).</summary>
        public Bounds WebBounds => new Bounds(new Vector3(x, groundY + 1.15f, z), new Vector3(2.2f, 2.3f, 2.2f));
        public Vector3 WebPos => new Vector3(x, groundY, z);

        // ------------------------------------------------------------------ state
        /// <summary>After loading a game or buying the upgrade: puts the forklift where the save says.</summary>
        public void Sync()
        {
            if (driving)
            {
                // a save was loaded while driving: the save has the player's own position
                driving = false;
                g.player.Unseat();
            }
            load = null;
            lowering = false;
            speed = 0;
            if (!Owned)
            {
                if (S.raw.Has("forklift")) S.raw.Set("forklift", JNode.NullNode);
                if (root != null && root.gameObject.activeSelf)
                {
                    root.gameObject.SetActive(false);
                    parkedCol.enabled = false;
                    if (g.people != null) g.people.FurnitureChanged();
                }
                return;
            }
            var st = S.raw["forklift"];
            if (st.Has("x"))
            {
                x = st["x"].F(PARK_X);
                z = st["z"].F(PARK_Z);
                ry = st["ry"].F(PARK_RY);
            }
            else
            {
                x = PARK_X;
                z = PARK_Z;
                ry = PARK_RY;
                SaveState();
            }
            if (root == null) Build();
            root.gameObject.SetActive(true);
            forkY = FORK_DOWN;
            Place();
            SetParked(true);
        }

        public void SaveState()
        {
            if (!Owned) return;
            S.raw.Set("forklift", JNode.Obj().Set("x", JNode.Of(System.Math.Round(x, 3))).Set("z", JNode.Of(System.Math.Round(z, 3))).Set("ry", JNode.Of(System.Math.Round(ry, 4))));
        }

        /// <summary>Gets out at once without moving the player (before another save is loaded).</summary>
        public void LeaveSeat()
        {
            if (!driving) return;
            if (load != null) SetDownNow();
            driving = false;
            speed = 0;
            g.player.Unseat();
            SetParked(true);
            SaveState();
        }

        // ------------------------------------------------------------------ the model
        void Build()
        {
            root = new GameObject("forklift").transform;
            root.SetParent(transform, false);
            Color C(string h) => Data.HexLinear(h);
            Color Y = C("#f2b705"), D = C("#2f3439"), G = C("#4a5259"), K = C("#1b1b1b");
            var b = new MeshBuild();
            b.Box(1.1f, 0.42f, 2.0f, Y, 0, 0.47f, 0.15f);
            b.Box(1.14f, 0.72f, 0.55f, D, 0, 0.74f, 1.0f); // counterweight
            b.Box(0.92f, 0.22f, 0.95f, Y, 0, 0.79f, 0.4f);
            b.Box(0.5f, 0.1f, 0.46f, K, 0, 0.95f, 0.38f); // seat
            b.Box(0.5f, 0.46f, 0.1f, K, 0, 1.2f, 0.62f);
            b.Cyl(0.04f, 0.5f, D, new Vector3(0, 1.08f, -0.28f), WS.Rx(-0.35f) * Vector3.up, 8); // steering column
            b.TorusQ(0.17f, 0.025f, K, new Vector3(0, 1.36f, -0.38f), WS.Rx(-Mathf.PI / 2 + 0.5f), 6, 14);
            foreach (var p in new[] { new Vector2(-0.51f, -0.6f), new Vector2(0.51f, -0.6f), new Vector2(-0.51f, 0.82f), new Vector2(0.51f, 0.82f) })
                b.Box(0.06f, 1.4f, 0.06f, D, p.x, 1.5f, p.y); // overhead guard
            for (int i = 0; i < 5; i++) b.Box(1.08f, 0.04f, 0.05f, D, 0, 2.2f, -0.6f + i * 0.355f);
            b.Box(0.05f, 0.05f, 1.48f, D, -0.51f, 2.2f, 0.11f);
            b.Box(0.05f, 0.05f, 1.48f, D, 0.51f, 2.2f, 0.11f);
            foreach (var wx in new[] { -0.5f, 0.5f })
            {
                b.Cyl(0.32f, 0.26f, K, new Vector3(wx, 0.32f, -0.72f), Vector3.right, 14);
                b.Cyl(0.26f, 0.22f, K, new Vector3(wx, 0.26f, 0.86f), Vector3.right, 12);
                b.Cyl(0.14f, 0.27f, G, new Vector3(wx, 0.32f, -0.72f), Vector3.right, 10);
            }
            foreach (var mx in new[] { -0.36f, 0.36f }) b.Box(0.08f, 2.35f, 0.1f, G, mx, 1.2f, -1.2f); // mast
            b.Box(0.8f, 0.07f, 0.1f, G, 0, 2.35f, -1.2f);
            b.Box(0.8f, 0.07f, 0.1f, G, 0, 0.12f, -1.2f);
            // hazard stripes on the counterweight
            for (int i = 0; i < 4; i++) b.BoxQ(0.12f, 0.06f, 0.02f, Y, new Vector3(-0.4f + i * 0.27f, 0.62f, 1.285f), WS.Rz(0.6f));
            var body = b.Spawn(root, "body", Mats.Lit("forklift", Color.white, null, null, 0.45f, 0.15f));
            body.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            // the beacon on the roof (always lit)
            var bb = new MeshBuild();
            bb.Cyl(0.065f, 0.1f, C("#ff9100"), new Vector3(0, 2.28f, 0.6f), Vector3.up, 10);
            bb.Spawn(root, "beacon", Mats.Glow, false, false);
            // the carriage and the forks move up and down
            var c = new MeshBuild();
            var F = C("#3b4146");
            c.Box(0.9f, 0.42f, 0.06f, G, 0, 0.26f, -1.29f);
            for (int i = 0; i < 4; i++) c.Box(0.05f, 0.62f, 0.03f, D, -0.33f + i * 0.22f, 0.75f, -1.31f);
            c.Box(0.9f, 0.04f, 0.03f, D, 0, 1.06f, -1.31f);
            foreach (var fx in new[] { -0.3f, 0.3f })
            {
                c.Box(0.12f, 0.045f, 1.18f, F, fx, 0.0225f, -1.9f);
                c.Box(0.12f, 0.42f, 0.05f, F, fx, 0.22f, -1.33f);
            }
            carriage = c.Spawn(root, "carriage", Mats.Lit("forklift_steel", Color.white, null, null, 0.55f, 0.5f)).transform;
            // driving: a kinematic body that pushes loose boxes aside
            rb = root.gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.interpolation = RigidbodyInterpolation.None;
            bodyCol = root.gameObject.AddComponent<BoxCollider>();
            bodyCol.center = new Vector3(0, (0.03f + BODY_Y1) / 2, -(BODY_Z0 + BODY_Z1) / 2);
            bodyCol.size = new Vector3(BODY_HW * 2, BODY_Y1 - 0.03f, BODY_Z1 - BODY_Z0);
            // parked: a plain static obstacle (people's paths go around it)
            var pgo = new GameObject("forklift_parked");
            pgo.transform.SetParent(transform, false);
            parkedCol = pgo.AddComponent<BoxCollider>();
            parkedCol.center = bodyCol.center;
            parkedCol.size = bodyCol.size;
        }

        void Place()
        {
            groundY = Pallets.GroundY(x, z);
            root.SetPositionAndRotation(WS.U(x, groundY, z), WS.Yaw(ry));
            carriage.localPosition = new Vector3(0, forkY, 0);
        }

        void SetParked(bool on)
        {
            if (root == null) return;
            bodyCol.enabled = !on;
            parkedCol.transform.SetPositionAndRotation(root.position, root.rotation);
            parkedCol.enabled = on;
            if (g.people != null) g.people.FurnitureChanged();
        }

        Vector3 Local(float lx, float lz) => Local(x, z, ry, lx, lz);

        static Vector3 Local(float px, float pz, float pry, float lx, float lz)
        {
            float c = Mathf.Cos(pry), s = Mathf.Sin(pry);
            return new Vector3(px + lx * c + lz * s, 0, pz - lx * s + lz * c);
        }

        /// <summary>Points ahead of the forks: doors open for them while driving.</summary>
        public void AddDoorAgents(System.Collections.Generic.List<Vector2> into)
        {
            if (!driving) return;
            var a = Local(0, FORK_Z - 0.7f);
            var b = Local(0, FORK_Z - 2.2f);
            into.Add(new Vector2(a.x, a.z));
            into.Add(new Vector2(b.x, b.z));
        }

        Vector3 SeatPoint()
        {
            var p = Local(0, 0.3f);
            return new Vector3(p.x, groundY + EYE_Y - PlayerController.EYE, p.z);
        }

        // ------------------------------------------------------------------ getting in and out
        public void Enter()
        {
            if (!Parked) return;
            if (g.interact.carry != null || (g.pallets != null && g.pallets.Pushing))
            {
                Toasts.Show("Put down what you are carrying first", ToastKind.Info, 2.5f, "📦");
                return;
            }
            driving = true;
            speed = 0;
            beepT = 0;
            SetParked(false);
            g.player.yaw = ry;
            g.player.pitch = -0.18f;
            g.player.Seat(SeatPoint());
            Markers.Remove("forklift");
            GameAudio.Play("pickup");
            Toasts.Show(g.input.touchMode
                ? "Forklift: the joystick drives and steers. LIFT raises the forks, EXIT gets out."
                : "Forklift: W/S drive, A/D steer. E lifts or lowers the forks, Q gets out.", ToastKind.Info, 4, "🚜");
        }

        public void Exit(bool silent = false)
        {
            if (!driving) return;
            if (load != null) SetDownNow();
            driving = false;
            speed = 0;
            var p = ExitPoint();
            g.player.Unseat(p.x, p.z, ry, 0);
            SetParked(true);
            SaveState();
            if (!silent) GameAudio.Play("thud", null, 0.5f);
        }

        /// <summary>Where the driver steps out: the left side, else the right one, behind or in front.</summary>
        public Vector3 ExitPoint()
        {
            var spots = new[] { new Vector2(-1.05f, 0.2f), new Vector2(1.05f, 0.2f), new Vector2(0, 1.85f), new Vector2(-1.05f, -1.5f), new Vector2(1.05f, -1.5f) };
            foreach (var s in spots)
            {
                var p = Local(s.x, s.y);
                if (PlayerFits(p.x, p.z)) return p;
            }
            return Local(-1.05f, 0.2f);
        }

        bool PlayerFits(float px, float pz)
        {
            var b = g.player.bounds;
            if (px < b.x || px > b.y || pz < b.z || pz > b.w) return false;
            float gy = Pallets.GroundY(px, pz);
            int n = Physics.OverlapCapsuleNonAlloc(WS.U(px, gy + 0.35f, pz), WS.U(px, gy + 1.5f, pz), 0.32f, hits, ~(1 << BoxSystem.HELD_LAYER), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = hits[i];
                if (c == null || c == bodyCol || c == parkedCol || c is CharacterController) continue;
                if (load != null && c.attachedRigidbody != null && g.pallets.Moving(BoxOf(c))) continue;
                return false;
            }
            return true;
        }

        BoxRT BoxOf(Collider c)
        {
            foreach (var b in g.boxes.items.Values) if (b.col == c) return b;
            return null;
        }

        // ------------------------------------------------------------------ the forks
        /// <summary>LIFT / LOWER: picks up the pallet on the forks, or sets it down.</summary>
        public void ToggleForks()
        {
            if (load != null)
            {
                if (!lowering)
                {
                    lowering = true;
                    GameAudio.Play("drawer", Local(0, FORK_Z), 0.6f);
                    Haptics.Play("light");
                }
                return;
            }
            Lift();
        }

        void Lift()
        {
            var fork = Local(0, FORK_Z);
            BoxRT best = null;
            float bd = 0.85f;
            foreach (var b in g.boxes.items.Values)
            {
                if (b.held || b.Kind != "pallet" || b.go == null || b.rb.isKinematic) continue;
                var p = b.WebPos;
                float d = new Vector2(p.x - fork.x, p.z - fork.z).magnitude;
                if (d < bd && p.y < groundY + 0.5f)
                {
                    bd = d;
                    best = b;
                }
            }
            if (best == null)
            {
                GameAudio.Play("error");
                Toasts.Show("Drive the forks under a pallet first", ToastKind.Info, 2, "🚜");
                return;
            }
            // the pallet slides square onto the forks
            var bp = best.WebPos;
            float c = Mathf.Cos(ry), s = Mathf.Sin(ry), dx = bp.x - x, dz = bp.z - z;
            loadLX = dx * c - dz * s;
            loadLZ = dx * s + dz * c;
            float pyaw = WS.WebYaw(best.go.transform.eulerAngles.y);
            loadYaw = Mathf.DeltaAngle(ry * Mathf.Rad2Deg, pyaw * Mathf.Rad2Deg) * Mathf.Deg2Rad;
            loadRel = Mathf.Round(loadYaw / (Mathf.PI / 2)) * (Mathf.PI / 2);
            load = g.pallets.Pick(best);
            lowering = false;
            GameAudio.Play("drawer", fork, 0.7f);
            Haptics.Play("medium");
            g.tutorial?.Event("forklift");
        }

        float LoadBottom(float gy) => Mathf.Max(gy, groundY + forkY - 0.08f);

        /// <summary>The pallet on the forks follows them; once lowered all the way it is set down.</summary>
        void MoveLoad(float dt)
        {
            if (load == null) return;
            if (load.pallet.go == null || !g.boxes.items.ContainsKey(load.pallet.s.uid))
            {
                load = null;
                lowering = false;
                return;
            }
            loadLX = Mathf.MoveTowards(loadLX, 0, 1.6f * dt);
            loadLZ = Mathf.MoveTowards(loadLZ, FORK_Z - 0.02f, 1.6f * dt);
            loadYaw = Mathf.MoveTowardsAngle(loadYaw * Mathf.Rad2Deg, loadRel * Mathf.Rad2Deg, 140f * dt) * Mathf.Deg2Rad;
            var p = Local(loadLX, loadLZ);
            float gy = Pallets.GroundY(p.x, p.z);
            g.pallets.Move(load, new Vector3(p.x, LoadBottom(gy), p.z), ry + loadYaw);
            if (lowering && forkY <= FORK_DOWN + 0.002f)
            {
                g.pallets.Drop(load);
                GameAudio.Play("thud", new Vector3(p.x, 0, p.z), 0.6f);
                load = null;
                lowering = false;
            }
        }

        /// <summary>Puts the pallet straight down (getting out while carrying it).</summary>
        void SetDownNow()
        {
            if (load == null) return;
            forkY = FORK_DOWN;
            lowering = true;
            MoveLoad(0);
            if (load != null)
            {
                g.pallets.Drop(load);
                load = null;
            }
            lowering = false;
            if (carriage != null) carriage.localPosition = new Vector3(0, forkY, 0);
        }

        // ------------------------------------------------------------------ driving
        public void Tick(float dt)
        {
            if (root == null || !root.gameObject.activeSelf) return;
            float forkTarget = load != null && !lowering ? FORK_UP : FORK_DOWN;
            forkY = Mathf.MoveTowards(forkY, forkTarget, dt * 0.6f);
            if (!driving)
            {
                carriage.localPosition = new Vector3(0, forkY, 0);
                return;
            }
            var inp = g.input;
            float my = Mathf.Clamp(inp.move.y, -1, 1), mx = Mathf.Clamp(inp.move.x, -1, 1);
            float target = my >= 0 ? my * MAX_FWD : my * MAX_REV;
            float acc = Mathf.Abs(target) > Mathf.Abs(speed) ? 3.2f : 5.5f;
            speed = Mathf.MoveTowards(speed, target, acc * dt);
            // steering (inverted while reversing, like a real vehicle)
            float steer = -mx * 1.25f * Mathf.Clamp(Mathf.Abs(speed) / 1.2f, 0.35f, 1f) * (speed < -0.05f ? -1 : 1);
            float dRy = Mathf.Abs(speed) > 0.05f || Mathf.Abs(mx) > 0.2f ? steer * dt : 0;
            if (Mathf.Abs(speed) > 1e-4f || dRy != 0)
            {
                float nry = ry + dRy;
                float nx = x - Mathf.Sin(nry) * speed * dt, nz = z - Mathf.Cos(nry) * speed * dt;
                string why = null, w;
                bool ok = false;
                // try the full move, then sliding along a wall, then only turning or only moving
                if (Try(nx, nz, nry, out w)) ok = true;
                else
                {
                    why = w;
                    if (Try(nx, z, nry, out w) || Try(x, nz, nry, out w) || (dRy != 0 && Try(x, z, nry, out w)) || (dRy != 0 && Try(nx, nz, ry, out w))) ok = true;
                }
                stuckT = ok || why != null ? 0 : stuckT + dt;
                if (!ok && stuckT > 3f && Blocked(x, z, ry, out w) && w == null) TowBack();
                else if (!ok)
                {
                    if (why == "sales" && warnT <= 0)
                    {
                        Toasts.Show("Forklifts are not allowed on the sales floor", ToastKind.Bad, 1.8f, "⛔");
                        warnT = 3;
                    }
                    else if (why == "area" && warnT <= 0)
                    {
                        Toasts.Show("The forklift is only allowed in the warehouse and outside", ToastKind.Bad, 2, "⛔");
                        warnT = 3;
                    }
                    else if (why == "road" && warnT <= 0)
                    {
                        Toasts.Show("Forklifts stay off the road", ToastKind.Bad, 1.8f, "⛔");
                        warnT = 3;
                    }
                    else if (why == "person" && honkT <= 0)
                    {
                        GameAudio.Play("horn", Local(0, FORK_Z), 0.22f);
                        Toasts.Show("Careful! Someone is in the way", ToastKind.Info, 1.8f, "⚠");
                        honkT = 3;
                    }
                    else if (why == null && Mathf.Abs(speed) > 1.5f) GameAudio.Play("thud", null, 0.4f);
                    speed = 0;
                }
            }
            warnT -= dt;
            honkT -= dt;
            Place();
            MoveLoad(dt);
            g.player.SeatAt(SeatPoint());
            // the reversing beeper
            if (speed < -0.2f)
            {
                beepT -= dt;
                if (beepT <= 0)
                {
                    beepT = 0.7f;
                    GameAudio.Play("reverse", null, 0.25f);
                }
            }
            else beepT = 0;
        }

        /// <summary>Wedged in somewhere it cannot get out of: it is towed back to its parking spot.</summary>
        void TowBack()
        {
            stuckT = 0;
            if (load != null) SetDownNow();
            speed = 0;
            if (Blocked(PARK_X, PARK_Z, PARK_RY, out _)) return;
            x = PARK_X;
            z = PARK_Z;
            g.player.yaw += PARK_RY - ry;
            ry = PARK_RY;
            Toasts.Show("The forklift got stuck, so it was towed back to its parking spot", ToastKind.Info, 3.5f, "🚜");
        }

        /// <summary>Moves to the pose when it is free; the view turns with the forklift.</summary>
        bool Try(float nx, float nz, float nry, out string why)
        {
            if (Blocked(nx, nz, nry, out why)) return false;
            g.player.yaw += nry - ry;
            x = nx;
            z = nz;
            ry = nry;
            return true;
        }

        bool Blocked(float px, float pz, float pry, out string why)
        {
            why = null;
            var bounds = g.player.bounds;
            float frontZ = load != null ? FORK_Z - 0.62f : FORK_Z - 0.64f;
            var front = Local(px, pz, pry, 0, frontZ);
            var back = Local(px, pz, pry, 0, BODY_Z1);
            foreach (var q in new[] { new Vector2(px, pz), new Vector2(front.x, front.z), new Vector2(back.x, back.z) })
            {
                if (q.x < bounds.x + 0.3f || q.x > bounds.y - 0.3f || q.y < bounds.z + 0.3f || q.y > bounds.w) return true;
                if (q.y > Data.street.sidewalkZ1 - 0.3f) { why = "road"; return true; }
                string area = g.store.AreaAt(q.x, q.y);
                if (area == "sales") { why = "sales"; return true; }
                if (area != "outside" && area != "storage" && area != "storage2") { why = "area"; return true; }
            }
            if (PersonInWay(px, pz, pry, speed >= 0)) { why = "person"; return true; }
            float gy = Pallets.GroundY(px, pz);
            var rot = WS.Yaw(pry);
            // the body
            var bc = Local(px, pz, pry, 0, (BODY_Z0 + BODY_Z1) / 2);
            if (!Pallets.Free(new Vector3(bc.x, gy + (BODY_Y0 + BODY_Y1) / 2, bc.z), new Vector3(BODY_HW, (BODY_Y1 - BODY_Y0) / 2, (BODY_Z1 - BODY_Z0) / 2), rot, parkedCol)) return true;
            // the forks, or the pallet on them
            if (load != null)
            {
                var lp = Local(px, pz, pry, loadLX, loadLZ);
                float lgy = Pallets.GroundY(lp.x, lp.z);
                if (!Pallets.Fits(load, lp.x, lp.z, Mathf.Max(lgy, gy + forkY - 0.08f), pry + loadYaw)) return true;
            }
            else
            {
                var fc = Local(px, pz, pry, 0, -1.9f);
                if (!Pallets.Free(new Vector3(fc.x, gy + forkY + 0.03f, fc.z), new Vector3(0.36f, 0.025f, 0.6f), rot, parkedCol)) return true;
            }
            return false;
        }

        /// <summary>Somebody standing where the forklift is about to go (ahead when driving forward, behind when reversing).</summary>
        bool PersonInWay(float px, float pz, float pry, bool forward)
        {
            if (g.people == null || Mathf.Abs(speed) < 0.05f) return false;
            float c = Mathf.Cos(pry), s = Mathf.Sin(pry);
            float z0 = forward ? -2.9f : 0.2f, z1 = forward ? -0.2f : 1.95f;
            foreach (var a in g.people.agents)
            {
                if (a == null || a.hidden) continue;
                float dx = a.pos.x - px, dz = a.pos.z - pz;
                float lx = dx * c - dz * s, lz = dx * s + dz * c;
                if (Mathf.Abs(lx) < 0.95f && lz > z0 && lz < z1) return true;
            }
            return false;
        }
    }
}
