// Unturned 連携モジュールの中身 (GameLinkLoader.cs が読み込み、ゲームを起動したまま差し替えられる)
// Version は、このファイルを変えたときだけ上げる (Overlay.cs の LinkVersion とそろえる)。
// 地図の有無、自分の現在地と死亡地点、ボスの位置 (シングルと PvE だけ)、自分が離れた場所の再出現、地名、マーカーなどを、このPC内のオーバーレイへ送ります。
// ほかのプレイヤーについて送るのは、ゲーム内の地図にも出る「同じグループのマーカー」だけです。
// ゲームの状態を変えるのは、オーバーレイから自分のマーカーを置く / 消すときだけです。
// BattlEye を有効にして起動したときは、ゲーム側の仕様で読み込まれません。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using SDG.Unturned;
using UnityEngine;

namespace UnturnedOverlayLink
{
    public class Sender
    {
        const int Version = 17;
        const int Port = 47123;
        UdpClient udp;
        IPEndPoint target;
        float nextSend, nextSearch;
        bool hasChart, hasGps, menuWasOpen;
        bool wasDead;
        float lastMapTime = -100f, nextDropSearch;
        string death = "";
        string placesLevel = "", places = "";
        readonly Dictionary<int, long> dropIds = new Dictionary<int, long>();
        readonly List<string> drops = new List<string>();
        // 自分が離れた場所だけを覚える (キーは区画の番号、値は離れた時刻)
        readonly Dictionary<int, float> leftZones = new Dictionary<int, float>();
        readonly Dictionary<int, float> leftCells = new Dictionary<int, float>();
        readonly HashSet<int> lootedCells = new HashSet<int>();
        readonly Dictionary<int, string> buildings = new Dictionary<int, string>();   // 区画ごとの建物の範囲 (作り直さないように保存)
        int zone = -1, zoneCandidate = -1, cell = -1, carried = -1;
        float zoneSince, zoneEntered, nextAreaCheck;
        string areaLevel = "", left = "", back = "";
        int lastLeft = -1;         // 最後に離れたエリア (戻ってきたかの判定用)
        float nextBossSearch;
        readonly List<string> bosses = new List<string>();

        public void Start()
        {
            udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            target = new IPEndPoint(IPAddress.Loopback, Port);
        }

        public void Stop()
        {
            if (udp != null) udp.Close();
            udp = null;
        }

        public void Update()
        {
            if (udp == null) return;
            WatchDeath();
            ReceiveCommands();
            // メニューの開閉はすぐに知らせる
            bool menu = MenuOpen();
            if (menu == menuWasOpen && Time.realtimeSinceStartup < nextSend) return;
            menuWasOpen = menu;
            nextSend = Time.realtimeSinceStartup + 0.1f;
            try
            {
                byte[] data = Encoding.UTF8.GetBytes(BuildMessage());
                udp.Send(data, data.Length, target);
            }
            catch (Exception)
            {
                // オーバーレイが起動していないだけのことが多いので、少し待って続ける
                nextSend = Time.realtimeSinceStartup + 1f;
            }
        }

        // インベントリ、地図、一時停止、チャットなど、カーソルが出る画面を開いているか
        static bool MenuOpen()
        {
            return Player.LocalPlayer != null && PlayerUI.window != null && PlayerUI.window.showCursor;
        }

        // 自分が死んだ瞬間の場所を覚える
        void WatchDeath()
        {
            Player player = Player.LocalPlayer;
            if (player == null || player.life == null || !Level.isLoaded || Provider.modeConfigData == null)
            {
                wasDead = false;
                return;
            }
            bool dead = player.life.isDead;
            if (dead && !wasDead)
            {
                death = DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture);
                // 場所は、直前まで地図か GPS を持っていて、地図に現在地が出る設定のときだけ
                if (Time.realtimeSinceStartup - lastMapTime < 3f && Provider.modeConfigData.Gameplay.Group_Map)
                {
                    Vector2 p = Project(player.transform.position);
                    death += "," + Num(p.x) + "," + Num(p.y);
                }
            }
            wasDead = dead;
        }

        // オーバーレイからの「マーカーを置く / 消す」だけを受け付ける
        void ReceiveCommands()
        {
            try
            {
                while (udp.Available > 0)
                {
                    IPEndPoint from = null;
                    byte[] data = udp.Receive(ref from);
                    if (from.Port != Port || !IPAddress.IsLoopback(from.Address)) continue;
                    string[] c = Encoding.UTF8.GetString(data).Split(' ');
                    Player player = Player.LocalPlayer;
                    if (c[0] != "MARK" || player == null || player.quests == null || !Level.isLoaded) continue;
                    if (!hasChart && !hasGps) continue;
                    float x, y;
                    if (c.Length == 3
                        && float.TryParse(c[1], NumberStyles.Float, CultureInfo.InvariantCulture, out x)
                        && float.TryParse(c[2], NumberStyles.Float, CultureInfo.InvariantCulture, out y)
                        && x >= 0f && x <= 1f && y >= 0f && y <= 1f)
                        player.quests.sendSetMarker(true, Deproject(new Vector2(x, y)));
                    else if (c.Length == 1)
                        player.quests.sendSetMarker(false, Vector3.zero);
                }
            }
            catch (Exception) { }
        }

        // 再出現の仕組み (ゲームのソースより):
        //  ゾンビ  シングルでは、エリアを離れて入り直すと復活する。専用サーバーでは倒してからの時間で復活する
        //  アイテム  128m 四方の区画ごとに、前の再出現から一定時間がたち、数が足りなければ湧く
        void WatchAreas(Player player)
        {
            float now = Time.realtimeSinceStartup;
            if (now < nextAreaCheck) return;
            nextAreaCheck = now + 0.25f;
            if (areaLevel != Level.info.path)
            {
                areaLevel = Level.info.path;
                leftZones.Clear();
                leftCells.Clear();
                lootedCells.Clear();
                buildings.Clear();
                zone = zoneCandidate = cell = carried = lastLeft = -1;
                left = back = "";
            }
            Vector3 position = player.transform.position;

            // エリアの境目を行き来しても反応しすぎないように、2 秒続いたら確定する
            byte b;
            int here = LevelNavigation.tryGetBounds(position, out b) && ZoneHasZombies(b) ? b : -1;
            if (here != zoneCandidate) { zoneCandidate = here; zoneSince = now; }
            if (here != zone && now - zoneSince >= 2f)
            {
                if (zone >= 0)
                {
                    leftZones[zone] = zoneSince;
                    if (zoneSince - zoneEntered >= 5f)
                    {
                        left = DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture);
                        lastLeft = zone;
                    }
                }
                zone = here;
                zoneEntered = zoneSince;
                if (zone >= 0)
                {
                    leftZones.Remove(zone);
                    if (zone == lastLeft)
                    {
                        back = DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture);
                        lastLeft = -1;
                    }
                }
            }

            byte cx, cy;
            int nowCell = Regions.tryGetCoordinate(position, out cx, out cy) ? cx * 256 + cy : -1;
            int count = CountItems(player);
            if (carried >= 0 && count > carried && nowCell >= 0) lootedCells.Add(nowCell);
            carried = count;
            if (nowCell != cell)
            {
                if (cell >= 0 && CellNeedsItems(cell)) leftCells[cell] = now;
                lootedCells.Remove(cell);
                cell = nowCell;
                leftCells.Remove(cell);
            }
        }

        // ボスとメガゾンビ。救援物資と同じく、シングルプレイか PvE サーバーだけで調べる
        void SearchBosses()
        {
            if (Time.realtimeSinceStartup < nextBossSearch) return;
            nextBossSearch = Time.realtimeSinceStartup + 0.5f;
            bosses.Clear();
            if ((!Provider.isServer && Provider.isPvP) || ZombieManager.regions == null) return;
            foreach (ZombieRegion region in ZombieManager.regions)
            {
                if (region == null || region.zombies == null) continue;
                foreach (Zombie z in region.zombies)
                {
                    if (z == null || z.isDead || !z.isMega) continue;
                    Vector2 p = Project(z.transform.position);
                    bosses.Add(Num(p.x) + "," + Num(p.y) + "," + (z.speciality == EZombieSpeciality.MEGA ? "メガゾンビ" : "ボス"));
                    if (bosses.Count >= 20) return;
                }
            }
        }

        static bool ZoneHasZombies(byte b)
        {
            return LevelZombies.zombies != null && b < LevelZombies.zombies.Length
                && LevelZombies.zombies[b] != null && LevelZombies.zombies[b].Count > 0;
        }

        static int CountItems(Player player)
        {
            int n = 0;
            if (player.inventory.items != null)
                foreach (Items page in player.inventory.items)
                    if (page != null && page.items != null) n += page.items.Count;
            return n;
        }

        // その区画に足りないアイテムの数 (サーバー側の情報があるシングルプレイのときだけ分かる)
        static int Missing(int c)
        {
            int spawns = LevelItems.spawns[c / 256, c % 256].Count;
            return (int)(spawns * Provider.modeConfigData.Items.Spawn_Chance) - ItemManager.regions[c / 256, c % 256].items.Count;
        }

        bool CellNeedsItems(int c)
        {
            if (LevelItems.spawns == null || LevelItems.spawns[c / 256, c % 256].Count == 0) return false;
            if (Provider.isServer && ItemManager.regions != null) return Missing(c) > 0;
            return lootedCells.Contains(c);   // サーバーに参加中は、自分が何か拾った区画だけ
        }

        // アイテムの湧く位置を 7m 以内どうしでまとめると、ほぼ建物の形になる。
        // 屋外に 1 つだけある位置は除く (その区画にそれしかないときは残す)
        string Buildings(int c)
        {
            string text;
            if (buildings.TryGetValue(c, out text)) return text;
            List<ItemSpawnpoint> spawns = LevelItems.spawns[c / 256, c % 256];
            List<float[]> boxes = new List<float[]>();    // x0, z0, x1, z1, 個数
            bool[] used = new bool[spawns.Count];
            for (int first = 0; first < spawns.Count; first++)
            {
                if (used[first]) continue;
                used[first] = true;
                List<int> group = new List<int>();
                group.Add(first);
                Vector3 p = spawns[first].point;
                float[] box = { p.x, p.z, p.x, p.z, 0f };
                for (int g = 0; g < group.Count; g++)
                {
                    Vector3 a = spawns[group[g]].point;
                    box[0] = Math.Min(box[0], a.x); box[1] = Math.Min(box[1], a.z);
                    box[2] = Math.Max(box[2], a.x); box[3] = Math.Max(box[3], a.z);
                    for (int i = 0; i < spawns.Count; i++)
                    {
                        if (used[i]) continue;
                        Vector3 b = spawns[i].point;
                        if ((a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z) > 49f) continue;
                        used[i] = true;
                        group.Add(i);
                    }
                }
                box[0] -= 2f; box[1] -= 2f; box[2] += 2f; box[3] += 2f;   // 壁までの余白
                box[4] = group.Count;
                boxes.Add(box);
            }
            // 重なった箱は 1 つにする
            for (int i = 0; i < boxes.Count; i++)
                for (int j = i + 1; j < boxes.Count; j++)
                {
                    float[] a = boxes[i], b = boxes[j];
                    if (a[0] > b[2] || b[0] > a[2] || a[1] > b[3] || b[1] > a[3]) continue;
                    a[0] = Math.Min(a[0], b[0]); a[1] = Math.Min(a[1], b[1]);
                    a[2] = Math.Max(a[2], b[2]); a[3] = Math.Max(a[3], b[3]);
                    a[4] += b[4];
                    boxes.RemoveAt(j);
                    i = -1;   // 広がった箱がほかと重なることがあるので、最初から見直す
                    break;
                }
            bool any = false;
            foreach (float[] b in boxes) if (b[4] >= 2f) any = true;
            StringBuilder sb = new StringBuilder();
            foreach (float[] b in boxes)
            {
                if (any && b[4] < 2f) continue;
                Vector2 p = Project(new Vector3(b[0], 0f, b[1])), q = Project(new Vector3(b[2], 0f, b[3]));
                sb.Append('|').Append(Short(Math.Min(p.x, q.x))).Append(',').Append(Short(Math.Min(p.y, q.y)))
                    .Append(',').Append(Short(Math.Max(p.x, q.x))).Append(',').Append(Short(Math.Max(p.y, q.y)));
            }
            text = sb.ToString();
            buildings[c] = text;
            return text;
        }

        static string Short(float v) { return v.ToString("0.0000", CultureInfo.InvariantCulture); }

        // state: 1 = 条件成立、0 = 残り時間が分かる、-1 = 経過時間だけ分かる
        static void AddArea(StringBuilder sb, string kind, Vector3 min, Vector3 max, int state, float seconds, string boxes)
        {
            Vector2 a = Project(min), b = Project(max);
            Add(sb, "area", kind + "," + Num(Math.Min(a.x, b.x)) + "," + Num(Math.Min(a.y, b.y)) + ","
                + Num(Math.Max(a.x, b.x)) + "," + Num(Math.Max(a.y, b.y)) + "," + state + "," + Num(seconds) + boxes);
        }

        void AddAreas(StringBuilder sb)
        {
            float now = Time.realtimeSinceStartup;
            int sent = 0;
            foreach (KeyValuePair<int, float> z in leftZones)
            {
                if (z.Key >= LevelNavigation.bounds.Count) continue;
                Bounds b = LevelNavigation.bounds[z.Key];
                AddArea(sb, "zombie", b.min, b.max, Provider.isServer ? 1 : -1, now - z.Value, "");
                if (++sent >= 40) break;
            }
            sent = 0;
            int length = 0;
            foreach (KeyValuePair<int, float> c in leftCells)
            {
                Vector3 min;
                if (!Regions.tryGetPoint(c.Key / 256, c.Key % 256, out min)) continue;
                Vector3 max = new Vector3(min.x + Regions.REGION_SIZE, 0f, min.z + Regions.REGION_SIZE);
                int state = -1;
                float seconds = now - c.Value;
                if (Provider.isServer && ItemManager.regions != null)
                {
                    float wait = ItemManager.regions[c.Key / 256, c.Key % 256].lastRespawn + Provider.modeConfigData.Items.Respawn_Time - now;
                    bool ready = wait <= 0f || Missing(c.Key) <= 0;
                    state = ready ? 1 : 0;
                    seconds = ready ? 0f : wait;
                }
                string boxes = Buildings(c.Key);
                length += boxes.Length;
                if (length > 30000) boxes = "";   // 1 回に送れる大きさを超えないように、残りは区画だけ送る
                AddArea(sb, "item", min, max, state, seconds, boxes);
                if (++sent >= 60) break;
            }
        }

        static string Clean(string text)
        {
            return text == null ? "" : text.Replace('\n', ' ').Replace('\r', ' ');
        }

        // ゲーム内の地図に出るものと同じ、自分とグループのマーカー
        static void AddMarkers(StringBuilder sb, Player me)
        {
            foreach (SteamPlayer other in Provider.clients)
            {
                if (other == null || other.model == null || other.player == null) continue;
                PlayerQuests quests = other.player.quests;
                if (quests == null || !quests.isMarkerPlaced) continue;
                bool self = other.player == me;
                if (!self && !quests.isMemberOfSameGroupAs(me)) continue;
                string name = quests.markerTextOverride;
                if (string.IsNullOrEmpty(name)) name = other.playerID.nickName;
                if (string.IsNullOrEmpty(name)) name = other.playerID.characterName;
                Vector2 p = Project(quests.markerPosition);
                Add(sb, "marker", Num(p.x) + "," + Num(p.y) + "," + Hex(other.markerColor) + "," + Bit(self) + "," + Clean(name));
            }
        }

        // ゲーム内の地図に出る地名
        string Places()
        {
            if (placesLevel == Level.info.path) return places;
            placesLevel = Level.info.path;
            StringBuilder sb = new StringBuilder();
            Local local = Level.info.getLocalization();
            foreach (LocationDevkitNode node in LocationDevkitNodeSystem.Get().GetAllNodes())
            {
                if (node == null || !node.isVisibleOnMap || string.IsNullOrEmpty(node.locationName)) continue;
                string name = node.locationName;
                string key = name.Replace(' ', '_');
                if (local != null && local.has(key)) name = local.format(key);
                Vector2 p = Project(node.transform.position);
                Add(sb, "place", Num(p.x) + "," + Num(p.y) + "," + Clean(name));
            }
            places = sb.ToString();
            return places;
        }

        // 投下された救援物資。対戦相手より有利にならないよう、シングルプレイか PvE サーバーだけで調べる
        void SearchDrops()
        {
            if (Time.realtimeSinceStartup < nextDropSearch) return;
            nextDropSearch = Time.realtimeSinceStartup + 1f;
            drops.Clear();
            if (!Provider.isServer && Provider.isPvP) return;
            foreach (Carepackage box in UnityEngine.Object.FindObjectsOfType<Carepackage>())
            {
                int key = box.GetInstanceID();
                long id;
                if (!dropIds.TryGetValue(key, out id))
                {
                    id = DateTime.UtcNow.Ticks;
                    dropIds[key] = id;
                }
                Vector2 p = Project(box.transform.position);
                drops.Add(id.ToString(CultureInfo.InvariantCulture) + "," + Num(p.x) + "," + Num(p.y));
            }
        }

        static void Add(StringBuilder sb, string key, string value)
        {
            sb.Append(key).Append('=').Append(value).Append('\n');
        }

        static string Bit(bool b) { return b ? "1" : "0"; }

        static string Num(float v) { return v.ToString("0.00000", CultureInfo.InvariantCulture); }

        static string Hex(Color c)
        {
            Color32 x = c;
            return x.r.ToString("X2") + x.g.ToString("X2") + x.b.ToString("X2");
        }

        string BuildMessage()
        {
            StringBuilder sb = new StringBuilder("UOL1\n");
            Add(sb, "version", Version.ToString(CultureInfo.InvariantCulture));
            Add(sb, "menu", Bit(menuWasOpen));
            Add(sb, "dark", Bit(OptionsSettings.proUI));
            Add(sb, "bg", Hex(OptionsSettings.backgroundColor));
            Add(sb, "font", Hex(OptionsSettings.fontColor));
            Add(sb, "exclusive", Bit(Screen.fullScreenMode == FullScreenMode.ExclusiveFullScreen));

            Player player = Player.LocalPlayer;
            bool play = Provider.isConnected && Level.isLoaded && Level.info != null
                && player != null && player.inventory != null && Provider.modeConfigData != null;
            Add(sb, "play", Bit(play));
            if (!play)
            {
                if (!Provider.isConnected)
                {
                    death = "";
                    placesLevel = "";
                    dropIds.Clear();
                    areaLevel = "";
                    left = back = "";
                }
                return sb.ToString();
            }

            if (Time.realtimeSinceStartup >= nextSearch)
            {
                nextSearch = Time.realtimeSinceStartup + 0.5f;
                SearchMaps(player);
            }
            if (hasChart || hasGps) lastMapTime = Time.realtimeSinceStartup;
            SearchDrops();
            WatchAreas(player);
            SearchBosses();
            Add(sb, "server", Bit(Provider.isServer));
            if (left != "") Add(sb, "left", left);
            if (back != "") Add(sb, "back", back);
            Add(sb, "level", Level.info.path);
            Add(sb, "night", Bit(LightingManager.isNighttime));
            Add(sb, "chart", Bit(hasChart));
            Add(sb, "gps", Bit(hasGps));

            // ゲーム内の地図で現在地が出ない設定 (Group_Map オフ) なら、こちらも送らない
            bool showPosition = hasGps && Provider.modeConfigData.Gameplay.Group_Map;
            Add(sb, "pos", Bit(showPosition));
            if (showPosition)
            {
                Vector2 p = Project(player.transform.position);
                float yaw = player.transform.rotation.eulerAngles.y - MapYaw();
                Add(sb, "x", Num(p.x));
                Add(sb, "y", Num(p.y));
                Add(sb, "yaw", Num(yaw));
            }
            if (Provider.isServer) Add(sb, "despawn", Num(Provider.modeConfigData.Items.Despawn_Dropped_Time));
            if (death != "") Add(sb, "death", death);
            foreach (string drop in drops) Add(sb, "drop", drop);
            if ((hasChart || hasGps) && Provider.modeConfigData.Gameplay.Group_Map)
            {
                AddMarkers(sb, player);
                AddAreas(sb);
                foreach (string boss in bosses) Add(sb, "boss", boss);
            }
            if (hasGps) sb.Append(Places());
            return sb.ToString();
        }

        // ゲーム内の地図画面と同じ条件で調べる
        void SearchMaps(Player player)
        {
            bool always = Level.info.type != ELevelType.SURVIVAL;
            hasChart = Provider.modeConfigData.Gameplay.Chart || always;
            hasGps = Provider.modeConfigData.Gameplay.Satellite || always;
            Items[] pages = player.inventory.items;
            if (pages == null) return;
            for (int i = 0; i < PlayerInventory.PAGES - 2 && i < pages.Length; i++)
            {
                if (pages[i] == null) continue;
                foreach (ItemJar jar in pages[i].items)
                {
                    if (jar == null) continue;
                    ItemMapAsset map = jar.GetAsset<ItemMapAsset>();
                    if (map == null) continue;
                    hasChart |= map.enablesChart;
                    hasGps |= map.enablesMap;
                }
            }
        }

        static CartographyVolume Volume() { return CartographyVolumeManager.Get().GetMainVolume(); }

        static float MapYaw()
        {
            CartographyVolume volume = Volume();
            return volume != null ? volume.transform.eulerAngles.y : 0f;
        }

        // ワールド座標を地図画像内の位置 (0～1) に直す
        static Vector2 Project(Vector3 world)
        {
            CartographyVolume volume = Volume();
            if (volume != null)
            {
                Vector3 local = volume.transform.InverseTransformPoint(world);
                return new Vector2(local.x + 0.5f, 0.5f - local.z);
            }
            float size = Level.size - Level.border * 2f;
            return new Vector2(world.x / size + 0.5f, 0.5f - world.z / size);
        }

        // 地図画像内の位置をワールド座標に戻す
        static Vector3 Deproject(Vector2 p)
        {
            CartographyVolume volume = Volume();
            if (volume != null)
            {
                Vector3 world = volume.transform.TransformPoint(new Vector3(p.x - 0.5f, 0f, 0.5f - p.y));
                return new Vector3(world.x, 0f, world.z);
            }
            float size = Level.size - Level.border * 2f;
            return new Vector3((p.x - 0.5f) * size, 0f, (0.5f - p.y) * size);
        }
    }
}
