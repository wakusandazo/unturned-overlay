// 代役のゲーム。実物と同じように .module の指すファイルを読み込み、毎フレーム Update を呼ぶ
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using SDG.Framework.Modules;
using SDG.Unturned;
using UnityEngine;
static class FakeGame
{
    static void Main(string[] a)
    {
        string game = a[0];
        Application.DataPath = Path.Combine(game, "Unturned_Data");
        Level.isLoaded = true;
        Level.info = new LevelInfo { path = a[1] };
                Provider.modeConfigData = new ModeConfigData();
        Player me = new Player();
        me.transform.position = new Vector3(50, 0, -80);
        me.inventory.items = new Items[9];
        me.inventory.items[0] = new Items { items = new List<ItemJar> { new ItemJar() } };
        Player.LocalPlayer = me;
        Provider.clients = new List<SteamPlayer> { new SteamPlayer { model = new Transform(), player = me } };
        string dir = Path.Combine(game, @"Modules\UnturnedOverlayLink");
        Assembly m = Assembly.Load(File.ReadAllBytes(Path.Combine(dir, "UnturnedOverlayLoader.dll")));
        foreach (Type t in m.GetTypes())
            if (typeof(IModuleNexus).IsAssignableFrom(t)) ((IModuleNexus)Activator.CreateInstance(t)).initialize();
        object loader = GameObject.All[0];
        BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic;
        loader.GetType().GetMethod("Awake", f).Invoke(loader, null);
        MethodInfo update = loader.GetType().GetMethod("Update", f);
        FieldInfo tick = loader.GetType().GetField("tick", f);
        string last = null;
        DateTime started = DateTime.UtcNow;
        while (!File.Exists("stop-game"))
        {
            double sec = (DateTime.UtcNow - started).TotalSeconds;
            Provider.isConnected = sec > 5;                         // はじめの 5 秒はタイトル画面
            me.transform.position = sec > 14 && sec < 46 ? new Vector3(260, 0, 20) : new Vector3(50, 0, -80);   // 町を離れて、戻る
            update.Invoke(loader, null);
            Action now = (Action)tick.GetValue(loader);
            string name = now == null ? "(none)" : now.Target.GetType().Assembly.GetName().Name;
            if (name != last) { File.AppendAllText("game.log", "module: " + name + "\r\n"); last = name; }
            Thread.Sleep(20);
        }
    }
}
