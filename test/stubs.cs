// テスト用の代役。GameLink.cs が使うゲーム側の名前だけを、同じ形で用意する (ゲームのコードは含まない)
using System;
using System.Collections.Generic;
using System.Diagnostics;
namespace UnityEngine
{
    public class Object
    {
        public static void DontDestroyOnLoad(Object o) { }
        public static void Destroy(Object o) { }
        public static T[] FindObjectsOfType<T>() where T : Object { return new T[0]; }
        public int GetInstanceID() { return 1; }
    }
    public class Component : Object { public Transform transform = new Transform(); }
    public class MonoBehaviour : Component { }
    public class GameObject : Object
    {
        public static List<object> All = new List<object>();
        public GameObject(string name) { }
        public T AddComponent<T>() where T : Component { T t = Activator.CreateInstance<T>(); All.Add(t); return t; }
    }
    public struct Vector2 { public float x, y; public Vector2(float a, float b) { x = a; y = b; } }
    public struct Vector3 { public float x, y, z; public Vector3(float a, float b, float c) { x = a; y = b; z = c; } public static Vector3 zero { get { return new Vector3(); } } }
    public struct Bounds { public Vector3 min { get; set; } public Vector3 max { get; set; } }
    public struct Quaternion { public Vector3 eulerAngles { get { return new Vector3(0, 45, 0); } } }
    public class Transform : Object
    {
        public Vector3 position;
        public Quaternion rotation;
        public Vector3 eulerAngles { get { return new Vector3(); } }
        public Vector3 InverseTransformPoint(Vector3 v) { return v; }
        public Vector3 TransformPoint(Vector3 v) { return v; }
    }
    public struct Color { public float r, g, b, a; public Color(float x, float y, float z) { r = x; g = y; b = z; a = 1; } }
    public struct Color32
    {
        public byte r, g, b, a;
        public static implicit operator Color32(Color c) { Color32 x = new Color32(); x.r = (byte)(c.r * 255); x.g = (byte)(c.g * 255); x.b = (byte)(c.b * 255); return x; }
    }
    public static class Time { static Stopwatch w = Stopwatch.StartNew(); public static float realtimeSinceStartup { get { return (float)w.Elapsed.TotalSeconds; } } }
    public enum FullScreenMode { ExclusiveFullScreen, FullScreenWindow, MaximizedWindow, Windowed }
    public static class Screen { public static FullScreenMode fullScreenMode { get { return FullScreenMode.FullScreenWindow; } } }
    public static class Application { public static string DataPath; public static string dataPath { get { return DataPath; } } }
    public static class Debug { public static void LogException(Exception e) { Console.WriteLine("EXCEPTION " + e); } }
}
namespace SDG.Framework.Modules { public interface IModuleNexus { void initialize(); void shutdown(); } }
namespace SDG.Unturned
{
    using UnityEngine;
    public enum ELevelType { SURVIVAL, HORDE, ARENA }
    public class Local { public bool has(string k) { return false; } public string format(string k) { return k; } }
    public class LevelInfo { public string path { get; set; } public ELevelType type { get; set; } public Local getLocalization() { return new Local(); } }
    public static class Level { public static bool isLoaded { get; set; } public static LevelInfo info { get; set; } public static ushort size { get { return 2048; } } public static ushort border { get { return 64; } } }
    public class PlayerLife { public bool isDead { get; set; } }
    public class PlayerQuests
    {
        public bool isMarkerPlaced { get { return true; } }
        public Vector3 markerPosition { get { return new Vector3(100, 0, 100); } }
        public string markerTextOverride { get { return null; } }
        public bool isMemberOfSameGroupAs(Player p) { return true; }
        public void sendSetMarker(bool on, Vector3 p) { Console.WriteLine("marker " + on); }
    }
    public class ItemAsset { }
    public class ItemMapAsset : ItemAsset { public bool enablesChart { get { return true; } } public bool enablesMap { get { return true; } } }
    public class ItemJar { public T GetAsset<T>() where T : ItemAsset { return new ItemMapAsset() as T; } }
    public class Items { public List<ItemJar> items { get; set; } }
    public class PlayerInventory { public static readonly byte PAGES = 9; public Items[] items { get; set; } }
    public class Player : MonoBehaviour
    {
        public static Player LocalPlayer { get; set; }
        public PlayerLife life = new PlayerLife();
        public PlayerQuests quests = new PlayerQuests();
        public PlayerInventory inventory = new PlayerInventory();
    }
    public class SleekWindow { public bool showCursor; }
    public class PlayerUI : MonoBehaviour { public static SleekWindow window = new SleekWindow(); }
    public class SteamPlayerID { public string nickName { get { return ""; } } public string characterName { get { return "Tester"; } } }
    public class SteamPlayer { public Transform model { get; set; } public Player player { get; set; } public SteamPlayerID playerID { get { return new SteamPlayerID(); } } public Color markerColor { get { return new Color(1, 0, 0); } } }
    public class GameplayConfigData { public bool Group_Map = true, Chart, Satellite; }
    public class ItemsConfigData { public float Despawn_Dropped_Time = 600, Respawn_Time = 30, Spawn_Chance = 0.35f; }
    public class ModeConfigData { public GameplayConfigData Gameplay = new GameplayConfigData(); public ItemsConfigData Items = new ItemsConfigData(); }
    public static class Provider
    {
        public static bool isConnected { get; set; } public static bool isServer { get { return true; } } public static bool isPvP;
        public static ModeConfigData modeConfigData { get; set; }
        public static List<SteamPlayer> clients { get; set; }
    }
    public class ItemData { }
    public class ItemRegion { public List<ItemData> items = new List<ItemData>(); public float lastRespawn; }
    public class ItemManager { static ItemRegion[,] r = Make(); static ItemRegion[,] Make() { ItemRegion[,] x = new ItemRegion[64, 64]; for (int i = 0; i < 64; i++) for (int j = 0; j < 64; j++) x[i, j] = new ItemRegion(); return x; } public static ItemRegion[,] regions { get { return r; } } }
    public class ItemSpawnpoint { public Vector3 point { get; set; } }
    public class LevelItems { static List<ItemSpawnpoint>[,] s = Make(); static List<ItemSpawnpoint>[,] Make() { List<ItemSpawnpoint>[,] x = new List<ItemSpawnpoint>[64, 64]; for (int i = 0; i < 64; i++) for (int j = 0; j < 64; j++) { x[i, j] = new List<ItemSpawnpoint>(); for (int k = 0; k < 10; k++) x[i, j].Add(new ItemSpawnpoint { point = new Vector3(i * 128 - 4096 + (k == 9 ? 118 : k < 5 ? 15 + k * 4 : 50 + k * 4), 0, j * 128 - 4096 + (k == 9 ? 10 : k < 5 ? 80 + k % 2 * 5 : 40 + k % 3 * 5)) }); } return x; } public static List<ItemSpawnpoint>[,] spawns { get { return s; } } }
    public class ZombieSpawnpoint { }
    public class LevelZombies { static List<ZombieSpawnpoint>[] z = { new List<ZombieSpawnpoint> { new ZombieSpawnpoint() } }; public static List<ZombieSpawnpoint>[] zombies { get { return z; } } }
    public enum EZombieSpeciality { NONE, NORMAL, MEGA, BOSS_FIRE }
    public class Zombie : MonoBehaviour { public bool isDead; public EZombieSpeciality speciality; public bool isMega { get { return speciality != EZombieSpeciality.NORMAL; } } }
    public class ZombieRegion { public List<Zombie> zombies { get; set; } }
    public class ZombieManager
    {
        static ZombieRegion[] r = { new ZombieRegion { zombies = new List<Zombie> { Make(EZombieSpeciality.BOSS_FIRE, 150, 180), Make(EZombieSpeciality.MEGA, 120, -200), Make(EZombieSpeciality.NORMAL, 0, 0) } } };
        static Zombie Make(EZombieSpeciality s, float x, float z) { Zombie a = new Zombie { speciality = s }; a.transform.position = new Vector3(x, 0, z); return a; }
        public static ZombieRegion[] regions { get { return r; } }
    }
    public class LevelNavigation
    {
        static List<Bounds> b = new List<Bounds> { new Bounds { min = new Vector3(-200, 0, -250), max = new Vector3(150, 0, 60) } };
        public static List<Bounds> bounds { get { return b; } }
        public static bool tryGetBounds(Vector3 p, out byte i) { i = 0; bool inside = p.x >= -200 && p.x <= 150 && p.z >= -250 && p.z <= 60; if (!inside) i = 255; return inside; }
    }
    public class Regions
    {
        public static readonly byte REGION_SIZE = 128;
        public static bool tryGetCoordinate(Vector3 p, out byte x, out byte y) { x = (byte)((p.x + 4096) / 128); y = (byte)((p.z + 4096) / 128); return true; }
        public static bool tryGetPoint(int x, int y, out Vector3 p) { p = new Vector3(x * 128 - 4096, 0, y * 128 - 4096); return true; }
    }
    public class Carepackage : MonoBehaviour { }
    public class CartographyVolume : MonoBehaviour { }
    public class CartographyVolumeManager { public static CartographyVolumeManager Get() { return new CartographyVolumeManager(); } public CartographyVolume GetMainVolume() { return null; } }
    public class LocationDevkitNode : MonoBehaviour { public string locationName = "Stub Town"; public bool isVisibleOnMap = true; }
    public class LocationDevkitNodeSystem { public static LocationDevkitNodeSystem Get() { return new LocationDevkitNodeSystem(); } public IReadOnlyList<LocationDevkitNode> GetAllNodes() { return new List<LocationDevkitNode> { new LocationDevkitNode() }; } }
    public static class LightingManager { public static bool isNighttime { get { return false; } } }
    public static class OptionsSettings { public static bool proUI { get { return true; } } public static Color backgroundColor { get { return new Color(.9f, .9f, .9f); } } public static Color fontColor { get { return new Color(.9f, .9f, .9f); } } }
}
