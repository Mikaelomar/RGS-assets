// First-person player (port of game/Player.ts): walking / running with collisions, head bob, the camera.
using UnityEngine;

namespace Supermarket
{
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        public const float EYE = 1.62f, RADIUS = 0.3f, WALK = 3f, RUN = 5f;
        public Camera cam;
        /// <summary>Draws only the carried box on top of the world, so it never sinks into walls or shelves.</summary>
        public Camera heldCam;
        /// <summary>Where a carried box sits: in front of the camera, slightly below the eyes and tilted.</summary>
        public Transform holder;
        public GameInput input;
        public CharacterController cc;
        /// <summary>Web-space yaw and pitch in radians (yaw 0 looks along web -z, i.e. into the store).</summary>
        public float yaw, pitch;
        public float speedMul = 1;
        public bool locked; // camera controlled elsewhere (menus, checkout)
        /// <summary>Sitting in a vehicle (the forklift): it moves the body, the player only looks around.</summary>
        public bool seated;
        public bool moving;
        /// <summary>Settings: the camera bobs and sways while walking (off for players who get motion sick).</summary>
        public bool headBob = true;
        Vector3 vel;
        float vy, bobPhase;
        int lastStep;
        // play area like the web version (web x0, x1, z0, z1)
        public Vector4 bounds = new Vector4(-60, 135, -52, 19.2f);

        /// <summary>Position in web space (x, y, z).</summary>
        public Vector3 WebPos => WS.FromU(transform.position);
        public Vector2 WebXZ { get { var p = WebPos; return new Vector2(p.x, p.z); } }

        public static PlayerController Create(Transform parent, GameInput input, PlayerPose pose)
        {
            var go = new GameObject("Player");
            go.transform.SetParent(parent, false);
            go.transform.position = WS.U(pose.x, pose.y + 0.05f, pose.z);
            var cc = go.AddComponent<CharacterController>();
            cc.radius = RADIUS;
            cc.height = 1.8f;
            cc.center = new Vector3(0, 0.9f, 0);
            cc.stepOffset = 0.3f;
            cc.slopeLimit = 50;
            cc.skinWidth = 0.02f;
            cc.minMoveDistance = 0;
            var p = go.AddComponent<PlayerController>();
            p.cc = cc;
            p.input = input;
            p.yaw = pose.yaw;
            p.pitch = pose.pitch;

            var camGo = new GameObject("Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(go.transform, false);
            camGo.transform.localPosition = new Vector3(0, EYE, 0);
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 600;
            cam.fieldOfView = 70;
            cam.clearFlags = CameraClearFlags.Skybox;
            camGo.AddComponent<AudioListener>();
            p.cam = cam;
            // the carried box lives on its own layer, drawn by an overlay camera after the world
            cam.cullingMask &= ~(1 << BoxSystem.HELD_LAYER);
            var hgo = new GameObject("HeldCamera");
            hgo.transform.SetParent(camGo.transform, false);
            var hc = hgo.AddComponent<Camera>();
            hc.clearFlags = CameraClearFlags.Depth;
            hc.cullingMask = 1 << BoxSystem.HELD_LAYER;
            hc.depth = cam.depth + 1;
            hc.nearClipPlane = 0.02f;
            hc.farClipPlane = 6;
            hc.useOcclusionCulling = false;
            hc.allowHDR = cam.allowHDR;
            p.heldCam = hc;
            p.holder = new GameObject("Holder").transform;
            p.holder.SetParent(camGo.transform, false);
            p.ApplyCamera(0);
            return p;
        }

        static float DampTo(float a, float b, float k, float dt) => a + (b - a) * (1 - Mathf.Exp(-k * dt));

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            if (locked) return;
            yaw -= input.look.x;
            if (seated)
            {
                pitch = Mathf.Clamp(pitch + input.look.y, -1.2f, 1.0f);
                moving = false;
                ApplyCamera(dt);
                return;
            }
            pitch = Mathf.Clamp(pitch + input.look.y, -1.45f, 1.45f);
            bool run = input.Running;
            float speed = (run ? RUN : WALK) * speedMul;
            // web forward = (-sin yaw, -cos yaw), right = (cos yaw, -sin yaw)
            float fx = -Mathf.Sin(yaw), fz = -Mathf.Cos(yaw);
            float rx = Mathf.Cos(yaw), rz = -Mathf.Sin(yaw);
            float tvx = (fx * input.move.y + rx * input.move.x) * speed;
            float tvz = (fz * input.move.y + rz * input.move.x) * speed;
            vel.x = DampTo(vel.x, tvx, 12, dt);
            vel.z = DampTo(vel.z, tvz, 12, dt);

            Vector3 before = transform.position;
            vy = cc.isGrounded ? -1f : vy - 18f * dt;
            // web velocity -> Unity (z mirrored)
            cc.Move(new Vector3(vel.x, vy, -vel.z) * dt);
            // keep inside the play area
            var w = WebPos;
            float cx = Mathf.Clamp(w.x, bounds.x, bounds.y), cz = Mathf.Clamp(w.z, bounds.z, bounds.w);
            if (cx != w.x || cz != w.z)
            {
                cc.enabled = false;
                transform.position = WS.U(cx, w.y, cz);
                cc.enabled = true;
            }
            if (transform.position.y < -5) // fell out of the world
            {
                cc.enabled = false;
                transform.position = WS.U(6.5f, 0.1f, 3.6f);
                cc.enabled = true;
            }
            Vector3 d = transform.position - before;
            float moved = new Vector2(d.x, d.z).magnitude;
            float spd = moved / Mathf.Max(dt, 1e-4f);
            moving = spd > 0.4f;
            if (moving)
            {
                bobPhase += dt * spd * 2.1f;
                int stepIdx = Mathf.FloorToInt(bobPhase / Mathf.PI);
                if (stepIdx != lastStep)
                {
                    lastStep = stepIdx;
                    GameAudio.Play("step", null, run ? 0.9f : 0.6f);
                }
            }
            else bobPhase = DampTo(bobPhase, Mathf.Round(bobPhase / Mathf.PI) * Mathf.PI, 6, dt);
            ApplyCamera(dt);
        }

        void ApplyCamera(float dt)
        {
            float k = headBob ? 1 : 0;
            float bob = Mathf.Sin(bobPhase * 2) * 0.03f * (moving ? 1f : 0.3f) * k;
            cam.transform.localPosition = new Vector3(0, EYE + bob, 0);
            // the body turns with the yaw, the camera pitches; web pitch up = Unity negative X rotation
            transform.rotation = WS.Yaw(yaw);
            cam.transform.localRotation = Quaternion.Euler(-pitch * Mathf.Rad2Deg, 0, Mathf.Sin(bobPhase) * 0.004f * Mathf.Rad2Deg * k);
            // carried box: web (sway, -0.52 + bob, -0.85) in camera space, tilted 0.32 rad towards the eyes
            if (holder != null)
            {
                holder.localPosition = new Vector3(Mathf.Sin(bobPhase) * 0.015f * k, -0.52f + Mathf.Abs(Mathf.Cos(bobPhase)) * 0.012f * k, 0.85f);
                holder.localRotation = Quaternion.Euler(-0.32f * Mathf.Rad2Deg, 0, 0);
            }
            if (heldCam != null) heldCam.fieldOfView = cam.fieldOfView;
        }

        /// <summary>Walking into loose boxes pushes them (light ones more than heavy ones).</summary>
        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            var rb = hit.collider.attachedRigidbody;
            if (rb == null || rb.isKinematic || hit.moveDirection.y < -0.3f) return;
            var dir = new Vector3(hit.moveDirection.x, 0, hit.moveDirection.z);
            if (dir.sqrMagnitude < 1e-4f) return;
            float push = Mathf.Clamp(5f / Mathf.Max(0.5f, rb.mass), 0.4f, 2.2f);
            var v = Phys.Velocity(rb);
            Phys.SetVelocity(rb, new Vector3(dir.x * push, v.y, dir.z * push));
        }

        /// <summary>Web-space forward direction on the ground (yaw only).</summary>
        public Vector3 WebForward => new Vector3(-Mathf.Sin(yaw), 0, -Mathf.Cos(yaw));

        /// <summary>Teleports the player (web coordinates).</summary>
        public void SetPose(float x, float z, float yawRad, float pitchRad = 0)
        {
            cc.enabled = false;
            transform.position = WS.U(x, 0.05f, z);
            cc.enabled = true;
            yaw = yawRad;
            pitch = pitchRad;
            vel = Vector3.zero;
            ApplyCamera(0);
        }

        /// <summary>Sits down in a vehicle at a seat (web space: the body's position, the eyes are EYE above it).</summary>
        public void Seat(Vector3 seatWeb)
        {
            seated = true;
            cc.enabled = false;
            vel = Vector3.zero;
            vy = 0;
            moving = false;
            SeatAt(seatWeb);
        }

        /// <summary>The vehicle moved: the body follows the seat.</summary>
        public void SeatAt(Vector3 seatWeb)
        {
            transform.position = WS.U(seatWeb);
            ApplyCamera(0);
        }

        /// <summary>Stands up where the player is (another pose is set right after).</summary>
        public void Unseat()
        {
            seated = false;
            cc.enabled = true;
        }

        /// <summary>Gets out of the vehicle onto the ground at (x, z).</summary>
        public void Unseat(float x, float z, float yawRad, float pitchRad)
        {
            seated = false;
            SetPose(x, z, yawRad, pitchRad);
        }

        /// <summary>Ray from the eye through the screen center (Unity space).</summary>
        public Ray Ray() => new Ray(cam.transform.position, cam.transform.forward);

        // ------------------------------------------------------------------ a fixed view (behind a register)
        bool viewOn;
        Vector3 viewPos;
        Quaternion viewRot;
        float viewBlend; // 0 = the player's own eyes, 1 = the fixed view

        /// <summary>Moves the camera to a fixed pose (Unity space) with a short blend; the body stays where it is.</summary>
        public void SetView(Vector3 pos, Quaternion rot)
        {
            viewOn = true;
            viewPos = pos;
            viewRot = rot;
        }

        /// <summary>Back to the player's own eyes.</summary>
        public void ClearView() => viewOn = false;

        void LateUpdate()
        {
            if (!viewOn && viewBlend <= 0) return;
            viewBlend = Mathf.MoveTowards(viewBlend, viewOn ? 1 : 0, Time.deltaTime / 0.35f);
            float k = viewBlend * viewBlend * (3 - 2 * viewBlend);
            ApplyCamera(0); // the own eye pose
            if (k <= 0) return;
            var t = cam.transform;
            t.SetPositionAndRotation(Vector3.Lerp(t.position, viewPos, k), Quaternion.Slerp(t.rotation, viewRot, k));
        }
    }
}
