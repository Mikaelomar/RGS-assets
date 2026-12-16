// Unified input (port of core/Input.ts): keyboard + mouse on desktop, and on phones a virtual joystick
// (left side of the screen), drag-to-look (right side) and on-screen buttons drawn by the HUD.
// Uses the classic Input Manager (Project Settings > Player > Active Input Handling: "Input Manager (Old)" or "Both").
using System.Collections.Generic;
using UnityEngine;

namespace Supermarket
{
    [DefaultExecutionOrder(-100)] // before the player and the HUD read it
    public class GameInput : MonoBehaviour
    {
        /// <summary>x = right, y = forward, length up to 1.</summary>
        public Vector2 move;
        /// <summary>Look change this frame in radians (x = turn right, y = look up).</summary>
        public Vector2 look;
        public bool runToggle;
        public bool enabledMove = true;
        public float sensitivity = 1;
        public bool touchMode;

        // joystick state for the HUD
        public bool joyActive;
        public Vector2 joyCenter, joyKnob; // GUI coordinates (y down)
        public float joyRadius = 60;

        /// <summary>Screen rects (GUI coordinates, y down) of on-screen buttons: touches starting there are not look/move.</summary>
        public readonly List<Rect> uiRects = new List<Rect>();
        /// <summary>Taps released this frame (GUI coordinates), for the HUD buttons.</summary>
        public readonly List<Vector2> taps = new List<Vector2>();

        int joyId = -1, lookId = -1;
        Vector2 lookLast;
        bool keyboardRun;
        bool axisOk = true;
        Vector3 lastMouse;

        /// <summary>Points per CSS pixel of the web version (phones ~3).</summary>
        public static float Dpr => Mathf.Max(1f, (Screen.dpi > 0 ? Screen.dpi : 160f) / 160f);

        public bool Running => keyboardRun || runToggle;

        void Awake()
        {
            touchMode = Application.isMobilePlatform || (Input.touchSupported && Input.touchCount > 0);
            Input.simulateMouseWithTouches = false;
            Input.multiTouchEnabled = true;
        }

        static Vector2 Gui(Vector2 screen) => new Vector2(screen.x, Screen.height - screen.y);

        bool OverUi(Vector2 gui)
        {
            foreach (var r in uiRects) if (r.Contains(gui)) return true;
            return false;
        }

        void Update()
        {
            move = Vector2.zero;
            look = Vector2.zero;
            taps.Clear();
            joyRadius = 60 * Dpr;
            if (Input.touchCount > 0) touchMode = true;

            // ---------------------------------------------------------------- keyboard
            float kx = 0, ky = 0;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) ky += 1;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) ky -= 1;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) kx += 1;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) kx -= 1;
            keyboardRun = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            var kv = new Vector2(kx, ky);
            if (kv.sqrMagnitude > 1) kv.Normalize();
            move += kv;

            // ---------------------------------------------------------------- mouse (desktop / editor)
            if (!touchMode)
            {
                Vector3 mp = Input.mousePosition;
                Vector2 gui = Gui(mp);
                bool locked = Cursor.lockState == CursorLockMode.Locked;
                if (Input.GetMouseButtonUp(0) && !locked) taps.Add(gui);
                if (Input.GetMouseButtonDown(0) && !locked && !OverUi(gui))
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
                if (locked)
                {
                    float mx = 0, my = 0;
                    if (axisOk)
                    {
                        try { mx = Input.GetAxisRaw("Mouse X"); my = Input.GetAxisRaw("Mouse Y"); }
                        catch (System.ArgumentException) { axisOk = false; }
                    }
                    // Mouse X/Y are about 0.1 per pixel: 0.0026 rad per pixel like the web version
                    look += new Vector2(mx, my) * (0.026f * sensitivity);
                }
                else if (Input.GetMouseButton(1))
                {
                    var d = (Vector2)(mp - lastMouse);
                    look += d * (0.0026f * sensitivity);
                }
                lastMouse = mp;
            }

            // ---------------------------------------------------------------- touch
            for (int i = 0; i < Input.touchCount; i++)
            {
                var t = Input.GetTouch(i);
                Vector2 g = Gui(t.position);
                switch (t.phase)
                {
                    case TouchPhase.Began:
                        if (OverUi(g)) break;
                        if (g.x < Screen.width * 0.42f && joyId < 0 && enabledMove)
                        {
                            joyId = t.fingerId;
                            joyCenter = g;
                            joyKnob = g;
                            joyActive = true;
                        }
                        else if (lookId < 0)
                        {
                            lookId = t.fingerId;
                            lookLast = g;
                        }
                        break;
                    case TouchPhase.Moved:
                    case TouchPhase.Stationary:
                        if (t.fingerId == joyId)
                        {
                            Vector2 off = g - joyCenter;
                            float len = off.magnitude;
                            // the base follows the finger so the stick never "sticks" at the edge
                            if (len > joyRadius)
                            {
                                joyCenter += off * ((len - joyRadius) / len);
                                off = g - joyCenter;
                            }
                            joyKnob = joyCenter + off;
                        }
                        else if (t.fingerId == lookId)
                        {
                            Vector2 d = g - lookLast;
                            lookLast = g;
                            // GUI y grows downwards: dragging up looks up
                            look += new Vector2(d.x, -d.y) / Dpr * (0.0026f * 1.6f * sensitivity);
                        }
                        break;
                    case TouchPhase.Ended:
                    case TouchPhase.Canceled:
                        if (t.fingerId == joyId) { joyId = -1; joyActive = false; }
                        else if (t.fingerId == lookId) lookId = -1;
                        if (t.phase == TouchPhase.Ended) taps.Add(g);
                        break;
                }
            }
            if (joyActive && enabledMove)
            {
                Vector2 off = (joyKnob - joyCenter) / joyRadius;
                // GUI y is down: pushing the stick up walks forward
                var jv = new Vector2(off.x, -off.y);
                if (jv.magnitude < 0.12f) jv = Vector2.zero;
                move += Vector2.ClampMagnitude(jv, 1);
            }
            if (!enabledMove) move = Vector2.zero;
            if (move.sqrMagnitude > 1) move.Normalize();
        }

        /// <summary>True when a tap (touch released or mouse click) happened inside the rect this frame.</summary>
        public bool Tapped(Rect r)
        {
            foreach (var t in taps) if (r.Contains(t)) return true;
            return false;
        }
    }
}
