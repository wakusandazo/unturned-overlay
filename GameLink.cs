// Unturned 連携モジュール (ゲーム公式の「モジュール」機能で読み込まれる)
// 地図の有無、自分の現在地と死亡地点、地名、マーカーなどを、このPC内のオーバーレイへ送ります。
// ほかのプレイヤーについて送るのは、ゲーム内の地図にも出る「同じグループのマーカー」だけです。
// ゲームの状態を変えるのは、オーバーレイから自分のマーカーを置く / 消すときだけです。
// BattlEye を有効にして起動したときは、ゲーム側の仕様で読み込まれません。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using SDG.Framework.Modules;
using SDG.Unturned;
using UnityEngine;

namespace UnturnedOverlayLink
{
    public class Nexus : IModuleNexus
    {
        GameObject host;

        public void initialize()
        {
            host = new GameObject("UnturnedOverlayLink");
            UnityEngine.Object.DontDestroyOnLoad(host);
            host.AddComponent<Sender>();
        }

        public void shutdown()
        {
            if (host != null) UnityEngine.Object.Destroy(host);
            host = null;
        }
    }

    public class Sender : MonoBehaviour
    {
        const int Version = 12;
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

        void Start()
        {
            udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            target = new IPEndPoint(IPAddress.Loopback, Port);
        }

        void OnDestroy()
        {
            if (udp != null) udp.Close();
            udp = null;
        }

        void Update()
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
            if ((hasChart || hasGps) && Provider.modeConfigData.Gameplay.Group_Map) AddMarkers(sb, player);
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
