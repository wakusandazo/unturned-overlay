// Unturned 連携モジュールの読み込み役。めったに変わらない小さな部分です。
// 実際の処理 (GameLink.cs) は別ファイルにしてあり、新しくなるとゲームを起動したまま差し替えます。
// 読み込むのは、このモジュールのフォルダーに置かれたファイルだけです。
using System;
using System.IO;
using System.Reflection;
using SDG.Framework.Modules;
using UnityEngine;

namespace UnturnedOverlayLoader
{
    public class Nexus : IModuleNexus
    {
        GameObject host;

        public void initialize()
        {
            host = new GameObject("UnturnedOverlayLoader");
            UnityEngine.Object.DontDestroyOnLoad(host);
            host.AddComponent<Loader>();
        }

        public void shutdown()
        {
            if (host != null) UnityEngine.Object.Destroy(host);
            host = null;
        }
    }

    public class Loader : MonoBehaviour
    {
        string folder, current = "";
        Action tick, stop;
        float nextCheck;

        void Awake()
        {
            folder = Path.Combine(Path.Combine(Path.GetDirectoryName(Application.dataPath), "Modules"), "UnturnedOverlayLink");
        }

        void Update()
        {
            if (Time.realtimeSinceStartup >= nextCheck)
            {
                nextCheck = Time.realtimeSinceStartup + 2f;
                CheckFile();
            }
            if (tick != null) tick();
        }

        void OnDestroy() { Unload(); }

        void Unload()
        {
            Action old = stop;
            tick = null;
            stop = null;
            if (old == null) return;
            try { old(); }
            catch (Exception e) { Debug.LogException(e); }
        }

        void CheckFile()
        {
            string wanted;
            try
            {
                string list = Path.Combine(folder, "payload.txt");
                wanted = File.Exists(list) ? File.ReadAllText(list).Trim() : "";
            }
            catch (Exception) { return; }   // 書き込み中なら次の回に読む
            if (wanted == current) return;
            current = wanted;   // 失敗しても、同じファイルを何度も試さない
            if (wanted == "") { Unload(); return; }
            try
            {
                if (Path.GetFileName(wanted) != wanted) return;
                Assembly assembly = Assembly.Load(File.ReadAllBytes(Path.Combine(folder, wanted)));
                object next = Activator.CreateInstance(assembly.GetType("UnturnedOverlayLink.Sender", true));
                Action start = Bind(next, "Start"), nextTick = Bind(next, "Update"), nextStop = Bind(next, "Stop");
                Unload();
                start();
                tick = nextTick;
                stop = nextStop;
            }
            catch (Exception e) { Debug.LogException(e); }
        }

        static Action Bind(object target, string method)
        {
            return (Action)Delegate.CreateDelegate(typeof(Action), target, method);
        }
    }
}
