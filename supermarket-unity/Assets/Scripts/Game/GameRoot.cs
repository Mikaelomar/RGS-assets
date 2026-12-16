// Starts the game in any scene: loads the data exported from the web version, builds the world
// (city, store, furniture, stock), the player, the HUD and the people, and runs the clock and the day/night cycle.
using UnityEngine;
using UnityEngine.Rendering;

namespace Supermarket
{
    public class GameRoot : MonoBehaviour
    {
        public static GameRoot I;
        public GameState state;
        public DayNight dayNight;
        public City city;
        public Store store;
        public StockSystem stock;
        public FurnitureSystem furniture;
        public GameInput input;
        public PlayerController player;
        public Hud hud;
        /// <summary>Pedestrians, shoppers and the cashier (realistic Rocketbox characters).</summary>
        public PeopleDemo people;
        /// <summary>Fill the shelves with products so the store looks alive (until ordering works in the Unity version).</summary>
        public bool demoStock = true;
        float minuteAcc;
        ReflectionProbe probe;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (I != null) return;
            if (Object.FindFirstObjectByType<GameRoot>() != null) return;
            new GameObject("Supermarket").AddComponent<GameRoot>();
        }

        void Awake()
        {
            if (I != null && I != this) { Destroy(gameObject); return; }
            I = this;
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 0;
            QualitySettings.skinWeights = SkinWeights.FourBones; // the characters are skinned with up to 4 bones per vertex
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            if (Application.isMobilePlatform) Screen.orientation = ScreenOrientation.AutoRotation;
        }

        void Start()
        {
            Data.Load();
            if (!Data.loaded) { enabled = false; return; }
            DisableSceneDefaults();

            state = GameState.NewGame("SuperMart");
            dayNight = DayNight.Create(transform);
            city = City.Create(transform, dayNight);

            var storeGo = new GameObject("Store");
            storeGo.transform.SetParent(transform, false);
            store = storeGo.AddComponent<Store>();
            store.Rebuild(state);
            // exterior walls and the roof get darker at night like the rest of the city
            dayNight.RegisterOutdoor(Mats.Brick);
            dayNight.RegisterOutdoor(Mats.Plaster);
            dayNight.RegisterOutdoor(Mats.Roof);

            stock = StockSystem.Create(transform);
            furniture = FurnitureSystem.Create(transform, stock);
            if (demoStock) DemoStock();
            foreach (var f in state.furniture) furniture.Add(f);

            input = gameObject.AddComponent<GameInput>();
            player = PlayerController.Create(transform, input, state.player);
            hud = gameObject.AddComponent<Hud>();
            hud.Init(this, input);

            dayNight.Tick(state.minutes, player.transform.position, 0);
            SetupReflections();
            // after the reflection probe was rendered, so nobody is baked into the reflections
            people = PeopleDemo.Create(this);
        }

        /// <summary>A scene made with "New Scene" has its own camera and light: ours replace them.</summary>
        void DisableSceneDefaults()
        {
            foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None)) if (!cam.transform.IsChildOf(transform)) cam.gameObject.SetActive(false);
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (!l.transform.IsChildOf(transform)) l.gameObject.SetActive(false);
        }

        /// <summary>One reflection probe for the store so shiny metal and glass reflect the room (rendered once).</summary>
        void SetupReflections()
        {
            var go = new GameObject("Reflections");
            go.transform.SetParent(transform, false);
            go.transform.position = WS.U(8, 2.2f, -8);
            probe = go.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            probe.size = new Vector3(400, 60, 400);
            probe.resolution = 128;
            probe.hdr = false;
            probe.intensity = 0.8f;
            probe.RenderProbe();
        }

        /// <summary>Fills every shelf slot with products that belong there (milestone 1 preview of a stocked store).</summary>
        void DemoStock()
        {
            var byKind = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<ProductDef>>();
            foreach (var p in Data.products)
            {
                if (!string.IsNullOrEmpty(p.season)) continue;
                if (p.display == null) continue;
                foreach (var k in p.display)
                {
                    if (!byKind.TryGetValue(k, out var list)) byKind[k] = list = new System.Collections.Generic.List<ProductDef>();
                    list.Add(p);
                }
            }
            int pick = 0;
            foreach (var f in state.furniture)
            {
                if (f.slots == null || !Data.furnMap.TryGetValue(f.id, out var def)) continue;
                for (int i = 0; i < f.slots.Count && i < def.slots.Length; i++)
                {
                    var sd = def.slots[i];
                    if (!byKind.TryGetValue(sd.kind ?? "shelf", out var cands) || cands.Count == 0) continue;
                    var p = cands[(pick++ * 7) % cands.Count];
                    int cap = FurnitureSystem.Capacity(sd, p);
                    var slot = f.slots[i];
                    slot.pid = p.id;
                    slot.count = cap;
                    slot.batches.Clear();
                    slot.batches.Add(new Batch { n = cap, exp = state.day + (p.shelfLife > 0 ? p.shelfLife : 999) });
                }
            }
        }

        // ------------------------------------------------------------------ store open / clock (port of game/Sim.ts)
        public void ToggleOpen()
        {
            if (state.open) CloseStore(false);
            else OpenStore();
        }

        public bool OpenStore()
        {
            if (state.open) return false;
            if (state.phase == "night" || state.minutes >= state.closeHour * 60 - 30) return false;
            state.open = true;
            state.phase = "open";
            return true;
        }

        public void CloseStore(bool auto)
        {
            if (!state.open) return;
            state.open = false;
            state.phase = state.minutes >= state.closeHour * 60 ? "night" : "closing";
        }

        float ClockRate()
        {
            if (state.phase == "open") return Data.Cfg("minutesPerSecond", 1.45f);
            if (state.phase == "closing" || state.phase == "night") return state.open ? Data.Cfg("minutesPerSecond", 1.45f) : Data.Cfg("nightMinutesPerSecond", 3.5f);
            return 0;
        }

        /// <summary>Menu button for now: jumps the clock ahead three hours to see the day/night cycle.</summary>
        public void CycleDebugTime()
        {
            state.minutes = (state.minutes + 180) % (24 * 60);
        }

        public float XpFraction()
        {
            if (state.level >= Data.maxLevel || state.level >= Data.xpToNext.Length) return 1;
            int need = Data.xpToNext[state.level];
            return need > 0 ? Mathf.Clamp01(state.xp / (float)need) : 0;
        }

        void Update()
        {
            if (state == null) return;
            float dt = Time.deltaTime;
            float rate = ClockRate();
            if (rate > 0)
            {
                minuteAcc += rate * dt;
                while (minuteAcc >= 1)
                {
                    minuteAcc -= 1;
                    state.minutes += 1;
                    if (state.open && state.minutes >= state.closeHour * 60) CloseStore(true);
                    if (!state.open && state.phase == "closing" && state.minutes >= state.closeHour * 60) state.phase = "night";
                    if (state.minutes >= 26 * 60) NextDay();
                }
            }
            dayNight.Tick(state.minutes, player.transform.position, dt);
            store.doorAgents.Clear();
            store.doorAgents.Add(player.WebXZ);
            if (people != null) people.Tick(dt);
        }

        void NextDay()
        {
            state.day += 1;
            state.minutes = state.openHour * 60;
            state.phase = "prep";
            state.open = false;
        }

        void OnApplicationPause(bool paused)
        {
            if (paused && state != null && player != null)
            {
                var w = player.WebPos;
                state.player.x = w.x;
                state.player.z = w.z;
                state.player.yaw = player.yaw;
                state.player.pitch = player.pitch;
            }
        }
    }
}
