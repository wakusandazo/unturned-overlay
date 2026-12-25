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
    public class ItemsConfigData { public float Despawn_Dropped_Time = 600; }
    public class ModeConfigData { public GameplayConfigData Gameplay = new GameplayConfigData(); public ItemsConfigData Items = new ItemsConfigData(); }
    public static class Provider
    {
        public static bool isConnected { get; set; } public static bool isServer { get { return true; } } public static bool isPvP;
        public static ModeConfigData modeConfigData { get; set; }
        public static List<SteamPlayer> clients { get; set; }
    }
    public class Carepackage : MonoBehaviour { }
    public class CartographyVolume : MonoBehaviour { }
    public class CartographyVolumeManager { public static CartographyVolumeManager Get() { return new CartographyVolumeManager(); } public CartographyVolume GetMainVolume() { return null; } }
    public class LocationDevkitNode : MonoBehaviour { public string locationName = "Stub Town"; public bool isVisibleOnMap = true; }
    public class LocationDevkitNodeSystem { public static LocationDevkitNodeSystem Get() { return new LocationDevkitNodeSystem(); } public IReadOnlyList<LocationDevkitNode> GetAllNodes() { return new List<LocationDevkitNode> { new LocationDevkitNode() }; } }
    public static class LightingManager { public static bool isNighttime { get { return false; } } }
    public static class OptionsSettings { public static bool proUI { get { return true; } } public static Color backgroundColor { get { return new Color(.9f, .9f, .9f); } } public static Color fontColor { get { return new Color(.9f, .9f, .9f); } } }
}
