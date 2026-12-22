// Starts the game in any scene: loads the data exported from the web version, builds the world
// (city, store, furniture, shelves, boxes), the player, the HUD and the people, and runs the economy, the clock,
// the day cycle, deliveries, the player's interactions, the manager app and the autosave (port of game/Game.ts).
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Rendering;

namespace Supermarket
{
    public class GameRoot : MonoBehaviour
    {
        public static GameRoot I;
        public GameState state;
        public Settings settings;
        public Economy eco;
        public DayNight dayNight;
        public City city;
        public Store store;
        public StockSystem stock;
        public FurnitureSystem furniture;
        public ShelfSystem shelves;
        public BoxSystem boxes;
        public OrderSystem orders;
        public Interaction interact;
        /// <summary>Assembling flat-packs and moving, turning or selling furniture.</summary>
        public BuildMode build;
        public PhoneApp app;
        public GameInput input;
        public PlayerController player;
        public Hud hud;
        /// <summary>Everybody who walks around (realistic Rocketbox characters) and the pedestrians.</summary>
        public People people;
        /// <summary>The shoppers: arriving, shopping, queueing, paying, complaining, stealing.</summary>
        public CustomerSystem customers;
        /// <summary>Checkout counters, self-checkouts, the queues and the player's register.</summary>
        public CheckoutSystem checkout;
        public StaffSystem staff;
        public Expansion expansion;
        public Tutorial tutorial;
        public Missions missions;
        public CleaningSystem cleaning;
        /// <summary>Electricity, temperatures, breakdowns and outages.</summary>
        public PowerSystem power;
        /// <summary>The weather and random events (festivals, leaks, inspections...).</summary>
        public EventSystem events;
        /// <summary>Rain, snow and the winter look of the street.</summary>
        public Weather weather;
        /// <summary>The bakery oven: bread baked in the store.</summary>
        public Bakery bakery;
        /// <summary>Delivery pallets and the pallet jack.</summary>
        public Pallets pallets;
        /// <summary>The drivable forklift (upgrade).</summary>
        public Forklift forklift;
        float seasonT;
        bool? winterShown;
        /// <summary>Simulation paused (a dialog or a full-screen menu is open).</summary>
        public bool Paused => (input != null && input.modal) || Ads.Busy;
        public bool endingDay;
        readonly List<int> levelQueue = new List<int>();
        float autosaveT = 75;
        ReflectionProbe probe;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            // the game is in English: numbers keep a decimal point whatever the phone's language ("2.4 / 5", not "2,4")
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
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
            settings = SaveSystem.LoadSettings();
            // before the store is built (the Christmas decorations) and the first frame is drawn
            Season.enabled = settings.seasonal;
            Haptics.enabled = settings.vibration;
            GraphicsQuality.Set(settings.quality);
            GraphicsQuality.Dropped += OnQualityDropped;
            GameAudio.Init(transform, settings.sfx, settings.music);
            GameAudio.Music(true);

            var saved = SaveSystem.Read("auto");
            bool fresh = saved == null;
            state = saved ?? GameState.NewGame("SuperMart");
            Uid.Set(state.nextUid);
            eco = new Economy(this);
            eco.LevelUp += lv => levelQueue.Add(lv);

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
            shelves = ShelfSystem.Create(this);
            foreach (var f in state.furniture)
            {
                var rt = furniture.Add(f);
                if (rt != null) shelves.Attach(rt);
            }
            boxes = BoxSystem.Create(this);
            foreach (var b in state.boxes) boxes.Add(b);
            orders = OrderSystem.Create(this);
            orders.Load();

            input = gameObject.AddComponent<GameInput>();
            input.sensitivity = settings.sensitivity;
            input.invertY = settings.invertY;
            player = PlayerController.Create(transform, input, state.player);
            player.cam.fieldOfView = settings.fov;
            player.headBob = settings.headBob;
            hud = gameObject.AddComponent<Hud>();
            hud.Init(this, input);
            app = new PhoneApp(this);
            interact = new Interaction(this);
            interact.RestoreCarry();
            build = new BuildMode(this);
            pallets = Pallets.Create(this);
            forklift = Forklift.Create(this);
            forklift.Sync();

            dayNight.Tick(state.minutes, player.transform.position, 0);
            SetupReflections();
            // after the reflection probe was rendered, so nobody is baked into the reflections
            Ads.Init();
            people = People.Create(this);
            customers = new CustomerSystem(this);
            checkout = new CheckoutSystem(this);
            checkout.Sync();
            checkout.RegisterLeft += OnRegisterLeft;
            cleaning = CleaningSystem.Create(this);
            staff = new StaffSystem(this);
            expansion = new Expansion(this);
            tutorial = new Tutorial(this);
            missions = new Missions(this);
            weather = Weather.Create(transform, (x, z) => !store.IsIndoors(x, z));
            power = new PowerSystem(this);
            events = new EventSystem(this);
            bakery = new Bakery(this);
            power.Load();
            events.Load();
            Marketing.Recompute(state);
            RefreshMarketingVisuals();
            if (!fresh) Toasts.Show($"Welcome back! Day {state.day} · {state.Weekday}", ToastKind.Info, 3.5f);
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

        // ------------------------------------------------------------------ store open / close
        public void ToggleOpen()
        {
            if (state.open) eco.CloseStore(false);
            else eco.OpenStore();
        }

        public float XpFraction() => eco != null ? eco.XpFraction() : 0;

        /// <summary>The street billboard shows the store's ad while that campaign runs.</summary>
        public void RefreshMarketingVisuals()
        {
            bool on = Marketing.BillboardRunning(state);
            store.SetBillboard(on ? state.storeName : null, $"{state.openHour}:00-{state.closeHour}:00");
        }

        /// <summary>The "End day" button is offered once the store is closed for the evening.</summary>
        public bool CanEndDay => !state.open && (state.phase == "closing" || state.phase == "night") && !endingDay;

        // ------------------------------------------------------------------ frame
        void Update()
        {
            if (state == null) return;
            // frame-rate watch for the AUTO graphics quality (not while an ad covers the game)
            if (Ads.Busy) GraphicsQuality.ResetMeasure();
            else GraphicsQuality.Tick(Time.unscaledDeltaTime);
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            Ads.Tick(dt);
            Toasts.Tick(dt);
            Floaties.Tick(dt);
            Markers.Tick(dt);
            if (!Paused) Bubbles.Tick(dt);
            app.Tick();
            if (!Paused)
            {
                if (player.moving)
                {
                    float drain = (input.Running ? Data.Cfg("energyRunDrain", 0.12f) : 0);
                    state.energy = Mathf.Max(0, state.energy - dt * drain);
                }
                var carry = interact.carry;
                player.speedMul = (state.energy < 15 ? 0.7f : 1f) * (carry != null ? (carry.Kind == "furniture" ? 0.75f : 0.9f) : 1f) * (pallets.Pushing ? 0.72f : 1f);
                eco.Update(dt);
                expansion.Tick();
                tutorial.Tick(dt);
                missions.Tick(dt);
                events.Tick(dt);
                orders.Tick(dt);
                interact.Tick(dt);
                pallets.Tick(dt);
                forklift.Tick(dt);
                // level-up dialogs at a calm moment
                if (levelQueue.Count > 0 && !Dialogs.Open && !endingDay)
                {
                    int from = levelQueue[0], to = levelQueue[levelQueue.Count - 1];
                    levelQueue.Clear();
                    ShowLevelUp(to, from);
                }
                autosaveT -= dt;
                if (autosaveT <= 0)
                {
                    autosaveT = 75;
                    Save("auto", true);
                }
            }
            player.locked = Paused || (checkout != null && checkout.PlayerAtRegister);
            city.blockers.Clear();
            orders.AddBlockers(city.blockers);
            dayNight.Tick(state.minutes, player.transform.position, dt);
            power.Tick();
            var camWeb = WS.FromU(player.cam.transform.position);
            weather.Tick(dt, camWeb, dayNight.rain, dayNight.snow, store.IsIndoors(camWeb.x, camWeb.z));
            if ((seasonT -= dt) <= 0)
            {
                seasonT = 2;
                CheckSeason();
            }
            UpdateAudio();
            store.SetOpenSign(state.open);
            store.doorAgents.Clear();
            store.publicDoorAgents.Clear();
            store.doorAgents.Add(player.WebXZ);
            if (pallets.Pushing) store.doorAgents.Add(pallets.PushXZ);
            forklift.AddDoorAgents(store.doorAgents);
            if (people != null) people.AddDoorAgents(store.doorAgents, store.publicDoorAgents);
            if (!Paused)
            {
                if (people != null) people.Tick(dt);
                if (customers != null) customers.Tick(dt);
                if (staff != null) staff.Tick(dt);
                if (checkout != null) checkout.Tick(dt);
                if (cleaning != null) cleaning.Tick(dt);
            }
        }

        /// <summary>The Christmas season (20 November - 6 January by the device's calendar): the winter look, and once
        /// per season a greeting and a free Christmas tree at the delivery spot (web checkSeason).</summary>
        void CheckSeason()
        {
            bool xmas = Season.Current() == "christmas";
            if (winterShown != xmas)
            {
                winterShown = xmas;
                weather.SetWinter(xmas, dayNight);
            }
            if (!xmas && state.weather == "snow")
            {
                state.weather = "cloudy";
                dayNight.snow = 0;
            }
            if (!xmas || !state.tutorialDone || Paused || Dialogs.Open || app.IsOpen || endingDay) return;
            if (checkout != null && checkout.PlayerAtRegister) return;
            var now = System.DateTime.Now;
            string key = "christmas-" + (now.Month == 1 ? now.Year - 1 : now.Year);
            var seen = state.raw["seasonsSeen"];
            if (seen.kind != JNode.Kind.Array)
            {
                seen = JNode.Arr();
                state.raw.Set("seasonsSeen", seen);
            }
            foreach (var v in seen.Items) if (v.S() == key) return;
            seen.Add(JNode.Of(key));
            // the free tree comes as a flat-pack box
            var ds = Data.layout.deliverySpot;
            var p = new Vector3(ds.x + 0.9f, 1.2f, ds.y + 0.2f);
            AddBox(new BoxState { uid = Uid.Next(), pid = "apple", count = 0, exp = 0, x = p.x, y = p.y, z = p.z, ry = 0.3f, kind = "furniture", furn = "xmas_tree" }, Vector3.zero);
            Markers.Add("xmasgift", new Vector3(p.x, 1.9f, p.z), "🎁", 90, true);
            state.weather = "snow";
            dayNight.snow = 1;
            dayNight.rain = 0;
            var d = new Dialog { title = "SEASON'S GREETINGS", badge = "🎄", subtitle = "The Christmas season has started in town!", accent = UiKit.Red };
            d.text = "• A free Christmas tree was delivered to your delivery spot. Carry it inside and build it!\n"
                + "• Christmas specials in the Market: gingerbread, chocolate boxes, candy canes, stollen, a winter berry drink and more.\n"
                + "• Christmas shoppers: about 15% more customers until 6 January.\n"
                + "• Snowy days bring more dirt inside. Keep the mop ready!";
            d.Button("MERRY CHRISTMAS!", UiKit.Green);
            Dialogs.Show(d);
            GameAudio.Play("success");
        }

        float birdT = 3;

        /// <summary>Where the player hears from, and the ambience: the music from the store's speakers, rain, birds in
        /// the town (the passing cars sound from City) and the hum of the nearest cooler.</summary>
        void UpdateAudio()
        {
            var p = player.WebPos;
            GameAudio.SetListener(p.x, p.z, player.yaw);
            bool outside = !store.IsIndoors(p.x, p.z);
            GameAudio.OutdoorGain = outside ? 1 : 0.12f;
            GameAudio.MusicPlace(outside ? 0.35f : 1);
            GameAudio.SetLoop("rain", dayNight.rain * (outside ? 0.6f : 0.2f));
            // small birds sing in the trees on dry days
            bool dry = state.weather != "rain" && state.weather != "snow";
            if (outside && dry && state.minutes >= 6 * 60 && state.minutes < 19 * 60 && (birdT -= Time.deltaTime) <= 0)
            {
                birdT = Random.Range(2.5f, 8f);
                float a = Random.value * Mathf.PI * 2, d = Random.Range(6f, 16f);
                GameAudio.Play("bird", new Vector3(p.x + Mathf.Cos(a) * d, 0, p.z + Mathf.Sin(a) * d), Random.Range(0.3f, 0.6f), 30);
            }
            float hum = 0;
            if (furniture.powerOn)
                foreach (var f in furniture.items.Values)
                {
                    if (f.hidden || !f.def.coolTarget.HasValue || f.s.broken) continue;
                    float d = Vector3.Distance(Interaction.FurnBounds(f).center, new Vector3(p.x, 0, p.z));
                    hum = Mathf.Max(hum, Mathf.Clamp01(1 - d / 6));
                }
            GameAudio.SetLoop("hum", hum * 0.25f);
        }

        /// <summary>The player stepped away from the register: a natural break (an ad may be shown).</summary>
        void OnRegisterLeft(int served)
        {
            if (served > 0) NaturalBreak("register");
        }

        /// <summary>A calm moment between activities (end of a register shift, the day summary...).</summary>
        public void NaturalBreak(string reason)
        {
            Ads.Break(reason);
        }

        // ------------------------------------------------------------------ dialogs
        void ShowLevelUp(int level, int fromLevel)
        {
            var d = new Dialog { title = "LEVEL UP!", badge = "LEVEL " + level, subtitle = Data.LevelTitle(level), accent = UiKit.Green };
            var unlocks = new List<(string kind, string name)>();
            for (int l = fromLevel; l <= level; l++) unlocks.AddRange(Economy.UnlocksAt(l));
            int reward = 0;
            for (int l = fromLevel; l <= level; l++) reward += Economy.LevelReward(l);
            d.Row("Bonus cash", "+" + Util.Money(reward, 0), UiKit.Green, true);
            if (unlocks.Count > 0)
            {
                d.Header("New unlocks");
                for (int i = 0; i < unlocks.Count && i < 18; i++) d.Row(unlocks[i].name, unlocks[i].kind);
            }
            else d.text = "Keep growing your store!";
            d.Row("Next level", Economy.XpToNext(level) + " XP");
            d.Button("AWESOME!", UiKit.Green);
            Dialogs.Show(d);
        }

        // ------------------------------------------------------------------ day cycle
        public void RequestEndDay(bool force)
        {
            if (endingDay) return;
            if (state.open && !force)
            {
                Toasts.Show("Close the store first (tap OPEN at the top left).");
                return;
            }
            int inStore = customers != null ? customers.InStore : 0;
            if (inStore > 0 && !force)
            {
                Dialogs.Confirm("End the day?", $"{inStore} customer{(inStore == 1 ? " is" : "s are")} still in the store. They will leave without buying.",
                    "END DAY", () => RequestEndDay(true));
                return;
            }
            EndDay();
        }

        void EndDay()
        {
            endingDay = true;
            if (build != null) build.Cancel(true);
            pallets.Release(true);
            if (forklift.driving) forklift.Exit(true);
            if (checkout != null) checkout.Leave();
            if (customers != null) customers.EveryoneLeaves();
            if (state.open) eco.CloseStore(true);
            // ATM fees
            int atms = 0;
            foreach (var f in state.furniture) if (f.id == "atm") atms++;
            if (atms > 0) eco.Earn(atms * (15 + state.today.customers * 0.05), "atm");
            // water wasted by leaking pipes
            double extraWater = events.ExtraWaterCost();
            if (extraWater > 0) eco.Spend(extraWater, "water");
            var bills = eco.ChargeDailyBills();
            if (extraWater > 0) bills["water"] = Util.R2((bills.TryGetValue("water", out var wb) ? wb : 0) + extraWater);
            // uncounted register cash goes to the bank anyway (small handling fee)
            double cash = 0;
            foreach (var f in state.furniture) if (f.cash > 0) { cash += f.cash; f.cash = 0; }
            if (cash > 0)
            {
                double fee = Util.R2(cash * 0.01);
                eco.Spend(fee, "cashHandling");
                bills["cashHandling"] = fee;
            }
            if (state.money < Data.Cfg("bankruptcyThreshold", -500)) state.negativeDays++;
            else state.negativeDays = 0;
            ShowDaySummary(state.today, bills);
        }

        void ShowDaySummary(DayStats d, Dictionary<string, double> bills)
        {
            double profit = Economy.DayProfit(d);
            int sat = d.satCount > 0 ? Mathf.RoundToInt(d.satSum / d.satCount) : 0;
            var dlg = new Dialog { title = $"END OF DAY {d.day} · {Util.Weekday(d.day).ToUpperInvariant()}", accent = UiKit.Orange };
            dlg.Row("Customers served", $"{d.served} / {d.customers}");
            dlg.Row("Items sold", d.itemsSold.ToString());
            dlg.Row("Satisfaction", d.satCount > 0 ? sat + "%" : "-");
            dlg.Row("Rating", state.reputation.ToString("0.0") + " / 5");
            dlg.Header("Today's money");
            void Money(string k, double v) => dlg.Row(k, Util.Money(v), v < 0 ? UiKit.Red : UiKit.Green);
            Money("Sales", d.revenue);
            if (d.tips > 0) Money("Tips", d.tips);
            foreach (var kv in d.income) Money(Cap(kv.Key), kv.Value);
            Money("Cost of goods sold", -d.cogs);
            foreach (var kv in bills) if (kv.Value > 0) Money("Bill: " + kv.Key, -kv.Value);
            foreach (var kv in d.expenses) if (!bills.ContainsKey(kv.Key)) Money(Cap(kv.Key), -kv.Value);
            dlg.Row("Profit", Util.Money(profit), profit < 0 ? UiKit.Red : UiKit.Green, true);
            dlg.Row("Net cash change", Util.Money(Economy.DayCashFlow(d)));
            dlg.Row("Cash", Util.Money(state.money), state.money < 0 ? UiKit.Red : UiKit.Ink, true);
            var best = new List<KeyValuePair<string, double>>(d.sold);
            best.Sort((a, b) => b.Value.CompareTo(a.Value));
            if (best.Count > 0)
            {
                var parts = new List<string>();
                for (int i = 0; i < best.Count && i < 3; i++)
                    parts.Add((Data.productMap.TryGetValue(best[i].Key, out var p) ? p.name : best[i].Key) + " x" + best[i].Value);
                dlg.text = "Best sellers: " + string.Join(", ", parts);
            }
            if (d.walkouts > 0) dlg.text = (dlg.text != null ? dlg.text + "\n" : "") + $"{d.walkouts} customers left without buying (long waits).";
            if (state.money < 0)
                dlg.text = (dlg.text != null ? dlg.text + "\n" : "") + $"You are in debt! {Mathf.Max(0, (int)Data.Cfg("bankruptcyDays", 3) - state.negativeDays)} day(s) left before bankruptcy.";
            dlg.Button($"START DAY {state.day + 1}", UiKit.Green, AfterSummary);
            Dialogs.Show(dlg);
        }

        static string Cap(string k) => string.IsNullOrEmpty(k) ? k : char.ToUpperInvariant(k[0]) + k.Substring(1);

        void AfterSummary()
        {
            if (state.negativeDays >= (int)Data.Cfg("bankruptcyDays", 3))
            {
                var d = new Dialog { title = "BANKRUPT", accent = UiKit.Red, text = "Your store has been in debt for too long. The bank is closing your business!" };
                d.Button("Emergency loan", UiKit.Orange, () =>
                {
                    TakeLoan(System.Math.Max(1000, -state.money + 1500));
                    state.negativeDays = 0;
                    StartNextDay();
                });
                d.Button("Start over", UiKit.Red, () => NewGame(state.storeName));
                Dialogs.Show(d);
                return;
            }
            StartNextDay();
            NaturalBreak("day");
        }

        void StartNextDay()
        {
            eco.StartNewDay();
            expansion.CheckConstruction(true);
            Marketing.Recompute(state);
            RefreshMarketingVisuals();
            missions.Ensure();
            events.DayStart();
            shelves.SetDay(state.day);
            if (staff != null) staff.DayStart();
            player.SetPose(6.5f, 3.4f, 0.2f, -0.05f);
            endingDay = false;
            Toasts.Show($"Day {state.day} · {state.Weekday}: open the store when you're ready!", ToastKind.Info, 4);
            Save("auto", true);
        }

        public void TakeLoan(double v)
        {
            state.loan = Util.R2(state.loan + v);
            eco.Earn(v, "loan");
            Toasts.Show($"Borrowed {Util.Money(v, 0)} from the bank");
        }

        public void RepayLoan(double v)
        {
            v = System.Math.Min(v, System.Math.Min(state.loan, System.Math.Max(0, state.money)));
            if (v <= 0) return;
            state.loan = Util.R2(state.loan - v);
            eco.Spend(v, "loanRepay");
            Toasts.Show($"Repaid {Util.Money(v, 0)}", ToastKind.Good);
        }

        // ------------------------------------------------------------------ saving / loading
        /// <summary>Copies the live world (player pose, ids) into the state before saving.</summary>
        public GameState Serialize()
        {
            boxes.SyncStates();
            interact.SyncCarry();
            state.player.carry = interact.carry != null ? interact.carry.s.uid : 0;
            // in the forklift the player is saved standing next to it
            var w = forklift.driving ? forklift.ExitPoint() : player.WebPos;
            state.player.x = w.x;
            state.player.y = 0;
            state.player.z = w.z;
            forklift.SaveState();
            state.player.yaw = player.yaw;
            state.player.pitch = player.pitch;
            if (staff != null) staff.SyncStates();
            if (cleaning != null) cleaning.SyncStates();
            state.nextUid = Uid.Peek();
            return state;
        }

        public bool Save(string slot, bool silent = false)
        {
            if (state == null || player == null) return false;
            bool ok = SaveSystem.Write(slot, Serialize());
            if (!silent) Toasts.Show(ok ? "Game saved" : "Saving failed!", ok ? ToastKind.Good : ToastKind.Bad);
            return ok;
        }

        /// <summary>Replaces the running game with a saved or new one.</summary>
        public void LoadState(GameState s)
        {
            if (build != null) build.Cancel(true);
            pallets.Release(true);
            forklift.LeaveSeat();
            Dialogs.Clear();
            Toasts.Clear();
            levelQueue.Clear();
            endingDay = false;
            app.Close();
            if (checkout != null)
            {
                checkout.Leave();
                checkout.ClearAll();
            }
            if (customers != null) customers.ClearAll();
            if (staff != null) staff.ClearAgents();
            Bubbles.Clear();
            Markers.Clear();
            interact.carry = null;
            foreach (var uid in new List<int>(boxes.items.Keys)) boxes.Remove(uid);
            shelves.Clear();
            foreach (var uid in new List<int>(furniture.items.Keys)) furniture.Remove(uid);
            state = s;
            Uid.Set(s.nextUid);
            store.Rebuild(s);
            shelves.day = s.day;
            foreach (var f in s.furniture)
            {
                var rt = furniture.Add(f);
                if (rt != null) shelves.Attach(rt);
            }
            foreach (var b in s.boxes) boxes.Add(b);
            orders.Load();
            if (cleaning != null) cleaning.Load();
            if (staff != null) staff.Load();
            player.SetPose(s.player.x, s.player.z, s.player.yaw, s.player.pitch);
            forklift.Sync();
            interact.RestoreCarry();
            if (people != null) people.ResetAll();
            if (checkout != null) checkout.Sync();
            if (power != null) power.Load();
            if (events != null) events.Load();
            Marketing.Recompute(s);
            RefreshMarketingVisuals();
            dayNight.Tick(state.minutes, player.transform.position, 0);
            autosaveT = 75;
        }

        public bool LoadSlot(string slot)
        {
            var s = SaveSystem.Read(slot);
            if (s == null)
            {
                Toasts.Show("This save could not be loaded.", ToastKind.Bad);
                return false;
            }
            LoadState(s);
            Toasts.Show($"Loaded: {s.storeName}, day {s.day}", ToastKind.Good);
            return true;
        }

        public void NewGame(string storeName, bool withTutorial = true)
        {
            var s = GameState.NewGame(storeName);
            if (!withTutorial)
            {
                s.tutorialDone = true;
                s.tutorial = 99;
            }
            LoadState(s);
            Save("auto", true);
            Toasts.Show($"Welcome to {s.storeName}! Open the store when you're ready.", ToastKind.Good, 4);
        }

        // ------------------------------------------------------------------ world objects
        /// <summary>Adds a box to the game (state + physics object).</summary>
        public BoxRT AddBox(BoxState s, Vector3? velWeb = null)
        {
            state.boxes.Add(s);
            return boxes.Add(s, velWeb);
        }

        public void RemoveBox(int uid)
        {
            boxes.Remove(uid);
            state.boxes.RemoveAll(b => b.uid == uid);
        }

        /// <summary>A new piece of furniture with empty shelves (like newFurnitureState() in the web version).</summary>
        public FurnState NewFurnitureState(string id, float x, float z, float ry)
        {
            var def = Data.furnMap[id];
            var f = new FurnState { uid = Uid.Next(), id = id, x = x, z = z, ry = ry, cond = 100 };
            if (def.slots.Length > 0)
            {
                f.slots = new List<SlotStock>();
                for (int i = 0; i < def.slots.Length; i++) f.slots.Add(new SlotStock());
            }
            if (def.rackSpots.Length > 0) f.rack = new List<int>(new int[def.rackSpots.Length]);
            if (def.coolTarget.HasValue) f.raw = JNode.Obj().Set("temp", JNode.Of(def.coolTarget.Value + 8));
            if (def.interact == "checkout")
            {
                // lowest free lane number (lanes can be sold and bought again)
                var used = new HashSet<int>();
                foreach (var o in state.furniture) if (o.id == id) used.Add(o.laneNo);
                int n = 1;
                while (used.Contains(n)) n++;
                f.laneNo = n;
            }
            return f;
        }

        public FurnRT AddFurniture(FurnState fs)
        {
            state.furniture.Add(fs);
            var rt = furniture.Add(fs);
            if (rt != null) shelves.Attach(rt);
            if (people != null) people.FurnitureChanged();
            if (checkout != null) checkout.Sync();
            return rt;
        }

        /// <summary>Takes a piece of furniture out of the store (sold in build mode).</summary>
        public void RemoveFurniture(int uid)
        {
            if (!furniture.items.TryGetValue(uid, out var rt)) return;
            if (customers != null) customers.FurnitureMoved(rt);
            if (staff != null) staff.ReleaseFurniture(rt);
            shelves.Detach(rt);
            furniture.Remove(uid);
            state.furniture.RemoveAll(f => f.uid == uid);
            if (people != null) people.FurnitureChanged();
            if (checkout != null) checkout.Sync();
        }

        /// <summary>An upgrade was bought in the app: the ones with something in the world show it.</summary>
        public void OnUpgradeBought(string id)
        {
            switch (id)
            {
                case "forklift":
                    forklift.Sync();
                    Markers.Add("forklift", () => forklift.Parked ? forklift.WebPos + new Vector3(0, 2.8f, 0) : (Vector3?)null, "🚜", 40, true);
                    Toasts.Show(input.touchMode ? "Your forklift is parked next to the delivery spot. Walk to it and tap DRIVE." : "Your forklift is parked next to the delivery spot. Walk to it and press E to drive.", ToastKind.Info, 5, "🚜");
                    break;
                case "palletjack":
                    Toasts.Show("Big deliveries now come on a pallet. Look at the pallet and tap MOVE to push it.", ToastKind.Info, 5, "🛻");
                    break;
            }
        }

        /// <summary>The manager app was closed (a natural break: an interstitial ad may show here once ads are in).</summary>
        public void OnAppClosed(bool bought) { }

        void OnApplicationPause(bool paused)
        {
            if (paused && state != null && player != null) Save("auto", true);
            if (!paused) GraphicsQuality.ResetMeasure();
        }

        void OnDestroy()
        {
            GraphicsQuality.Dropped -= OnQualityDropped;
        }

        void OnQualityDropped(string level) =>
            Toasts.Show($"Graphics lowered to {level.ToUpperInvariant()} for smoother play", ToastKind.Info, 3, "⚙");

        /// <summary>Applies the settings after a change in the menu (and saves them).</summary>
        public void ApplySettings()
        {
            var st = settings;
            input.sensitivity = st.sensitivity;
            input.invertY = st.invertY;
            player.cam.fieldOfView = st.fov;
            player.headBob = st.headBob;
            GameAudio.SetVolumes(st.sfx, st.music);
            Haptics.enabled = st.vibration;
            if (GraphicsQuality.Setting != st.quality) GraphicsQuality.Set(st.quality);
            if (Season.enabled != st.seasonal)
            {
                // Christmas on/off: the decorations come and go with the store, the winter street with CheckSeason
                Season.enabled = st.seasonal;
                expansion?.RebuildStore();
                seasonT = 0;
            }
            SaveSystem.SaveSettings(st);
        }

        void OnApplicationQuit()
        {
            if (state != null && player != null) Save("auto", true);
        }
    }
}
