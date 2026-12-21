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
        /// <summary>Settings: dragging (or moving the mouse) up looks down.</summary>
        public bool invertY;
        public bool touchMode;

        // joystick state for the HUD
        public bool joyActive;
        public Vector2 joyCenter, joyKnob; // GUI coordinates (y down)
        public float joyRadius = 60;

        /// <summary>Screen rects (GUI coordinates, y down) of on-screen buttons: touches starting there are not look/move.
        /// Filled by the UI while drawing (BlockRect) and used from the next frame on.</summary>
        public readonly List<Rect> uiRects = new List<Rect>();
        readonly List<Rect> nextUiRects = new List<Rect>();
        /// <summary>A full-screen UI (dialog, phone app, menu) is open: no walking or looking.</summary>
        public bool modal;
        /// <summary>The screen works like a touch panel (at the register): free cursor, no walking or looking.</summary>
        public bool capture;
        bool modalNext;
        /// <summary>Taps released this frame (GUI coordinates), for the HUD buttons.</summary>
        public readonly List<Vector2> taps = new List<Vector2>();

        // dragging on UI (scroll lists): finger or mouse that started over the UI
        int uiId = -2;
        Vector2 uiStart, uiLast, uiDelta;
        bool uiDragging;
        float wheel;
        Vector2 mouseGui;

        int joyId = -1, lookId = -1;
        Vector2 lookLast, lookDown;
        float lookDownT;
        bool clickLocked;
        /// <summary>A short tap on the look side of the screen this frame (touch).</summary>
        public bool worldTap;
        /// <summary>Keyboard / mouse buttons for the interaction system: E or left click (pointer locked) = action,
        /// Q / G or right click (pointer locked) = drop.</summary>
        public bool actionDown, actionPressed, dropPressed;
        int uiDownFrame = -1;
        bool uiNoTap;
        bool keyboardRun;
        bool axisOk = true;
        Vector3 lastMouse;

        /// <summary>Screen pixels per CSS pixel of the web version (phones ~3; less while the game renders below the
        /// screen's own resolution, see GraphicsQuality).</summary>
        public static float Dpr => Mathf.Max(1f, (Screen.dpi > 0 ? Screen.dpi : 160f) / 160f) * GraphicsQuality.ResScale;

        public bool Running => keyboardRun || runToggle;

        void Awake()
        {
            try
            {
                touchMode = Application.isMobilePlatform || (Input.touchSupported && Input.touchCount > 0);
                Input.simulateMouseWithTouches = false;
                Input.multiTouchEnabled = true;
            }
            catch (System.InvalidOperationException)
            {
                // only the new Input System is on: the classic Input class throws on every call
                Debug.LogError("Supermarket: the classic input is switched off. Set Project Settings → Player → Active Input Handling " +
                               "to \"Both\" (Supermarket → Setup Project does it) and restart Unity.");
                enabled = false;
            }
        }

        static Vector2 Gui(Vector2 screen) => new Vector2(screen.x, Screen.height - screen.y);

        bool OverUi(Vector2 gui)
        {
            foreach (var r in uiRects) if (r.Contains(gui)) return true;
            return false;
        }

        public void BlockRect(Rect r) => nextUiRects.Add(r);
        public void SetModal() => modalNext = true;

        /// <summary>Scroll amount (GUI pixels, positive = content follows the finger down) for a list in `screenRect`.</summary>
        public float ScrollIn(Rect screenRect)
        {
            float d = 0;
            if (uiId != -2 && uiDragging && screenRect.Contains(uiStart)) d += uiDelta.y;
            if (wheel != 0 && !touchMode && screenRect.Contains(mouseGui)) d += wheel * 60f * Mathf.Max(1f, Screen.height / 900f);
            return d;
        }

        bool UiStart(Vector2 g) => modal || capture || OverUi(g);

        /// <summary>True when the GUI point (y down) is on a panel the HUD drew last frame.</summary>
        public bool IsOverUi(Vector2 gui) => OverUi(gui);

        void UiDown(int id, Vector2 g)
        {
            uiId = id;
            uiStart = uiLast = g;
            uiDragging = false;
            uiNoTap = false;
            uiDownFrame = Time.frameCount;
        }

        /// <summary>The finger now on the screen will not tap anything when it lifts (a button press just opened a
        /// window, so the release must not hit what appeared under it).</summary>
        public void CancelUiTouch()
        {
            if (uiId != -2) uiNoTap = true;
        }

        /// <summary>A finger (or the mouse) went down inside the screen rect this frame.</summary>
        public bool UiPressedIn(Rect screenRect) => uiId != -2 && uiDownFrame == Time.frameCount && screenRect.Contains(uiStart);

        /// <summary>A finger (or the mouse) that went down inside the screen rect is still down.</summary>
        public bool UiHeldIn(Rect screenRect) => uiId != -2 && screenRect.Contains(uiStart);

        void UiMoveTo(Vector2 g)
        {
            Vector2 d = g - uiLast;
            uiLast = g;
            if (!uiDragging && (g - uiStart).magnitude > 12f * Dpr) uiDragging = true;
            if (uiDragging) uiDelta += d;
        }

        void UiUp(Vector2 g)
        {
            if (!uiDragging && !uiNoTap) taps.Add(g);
            uiId = -2;
            uiDragging = false;
        }

        void Update()
        {
            move = Vector2.zero;
            look = Vector2.zero;
            taps.Clear();
            uiDelta = Vector2.zero;
            worldTap = false;
            if (clickLocked && !Input.GetMouseButton(0)) clickLocked = false;
            uiRects.Clear();
            uiRects.AddRange(nextUiRects);
            nextUiRects.Clear();
            modal = modalNext;
            modalNext = false;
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
            wheel = 0;
            if (!touchMode)
            {
                Vector3 mp = Input.mousePosition;
                Vector2 gui = Gui(mp);
                mouseGui = gui;
                wheel = Input.mouseScrollDelta.y;
                if ((modal || capture) && Cursor.lockState == CursorLockMode.Locked)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
                bool locked = Cursor.lockState == CursorLockMode.Locked;
                if (!locked)
                {
                    if (Input.GetMouseButtonDown(0))
                    {
                        if (UiStart(gui)) UiDown(-1, gui);
                        else
                        {
                            Cursor.lockState = CursorLockMode.Locked;
                            Cursor.visible = false;
                            locked = true;
                            clickLocked = true; // this click only grabs the mouse
                        }
                    }
                    else if (uiId == -1)
                    {
                        if (Input.GetMouseButton(0)) UiMoveTo(gui);
                        if (Input.GetMouseButtonUp(0)) UiUp(gui);
                    }
                }
                else if (uiId == -1) { uiId = -2; uiDragging = false; }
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
                        if (UiStart(g))
                        {
                            if (uiId == -2) UiDown(t.fingerId, g);
                            break;
                        }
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
                            lookDown = g;
                            lookDownT = Time.unscaledTime;
                        }
                        break;
                    case TouchPhase.Moved:
                    case TouchPhase.Stationary:
                        if (t.fingerId == uiId) UiMoveTo(g);
                        else if (t.fingerId == joyId)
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
                        if (t.fingerId == uiId)
                        {
                            if (t.phase == TouchPhase.Ended) UiUp(g);
                            else { uiId = -2; uiDragging = false; }
                        }
                        else if (t.fingerId == joyId) { joyId = -1; joyActive = false; }
                        else if (t.fingerId == lookId)
                        {
                            lookId = -1;
                            if (t.phase == TouchPhase.Ended && (g - lookDown).magnitude < 14f * Dpr && Time.unscaledTime - lookDownT < 0.35f) worldTap = true;
                        }
                        break;
                }
            }
            if (invertY) look.y = -look.y;
            if (modal || capture)
            {
                // a dialog opened while walking (or the player stepped behind a register): let go of the stick and the look finger
                joyId = -1; joyActive = false; lookId = -1;
                move = Vector2.zero;
                look = Vector2.zero;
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

            // ---------------------------------------------------------------- action buttons (keyboard / mouse)
            bool pointer = !touchMode && Cursor.lockState == CursorLockMode.Locked && !clickLocked;
            actionDown = !modal && (Input.GetKey(KeyCode.E) || (pointer && Input.GetMouseButton(0)));
            actionPressed = !modal && (Input.GetKeyDown(KeyCode.E) || (pointer && Input.GetMouseButtonDown(0)));
            dropPressed = !modal && (Input.GetKeyDown(KeyCode.Q) || Input.GetKeyDown(KeyCode.G) || (pointer && Input.GetMouseButtonDown(1)));
        }

        /// <summary>True when a tap (touch released or mouse click) happened inside the rect this frame.</summary>
        public bool Tapped(Rect r)
        {
            foreach (var t in taps) if (r.Contains(t)) return true;
            return false;
        }
    }
}
