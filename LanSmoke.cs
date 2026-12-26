using System;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using Zompiercer.SaveLoad;

[BepInPlugin("local.zompiercer.lan.smoke", "LAN isolation smoke", "1.0.0")]
[BepInDependency("local.zompiercer.lan")]
public sealed class LanSmoke : BaseUnityPlugin
{
    private float readyAt;
    private bool done;
    private const string Owner = "local.zompiercer.lan.save-isolation";

    private void Update()
    {
        if (done) return;
        if (GlobalManager.global && GlobalManager.global.controlledChar)
        {
            enabled = false;
            return;
        }
        if (!SceneManager.GetSceneByName("1StartGameMenuLocation").isLoaded || !SaveLoadCore.global)
        {
            if (Time.realtimeSinceStartup < 130) return;
            Logger.LogError("Menu timeout");
            Application.Quit();
            return;
        }
        if (readyAt == 0) readyAt = Time.realtimeSinceStartup + 5;
        if (Time.realtimeSinceStartup < readyAt) return;
        done = true;
        try
        {
            CheckIsolation();
            Logger.LogInfo("LAN isolation checks passed");
        }
        catch (Exception e)
        {
            Logger.LogError(e);
        }
        Application.Quit();
    }

    private static void Check(bool success, string name)
    {
        if (!success) throw new InvalidOperationException(name);
    }

    private void CheckIsolation()
    {
        var lan = Chainloader.PluginInfos["local.zompiercer.lan"].Instance.GetType().Assembly;
        var isolation = lan.GetType("ZompiercerLAN.LanSaveIsolation", true);
        var game = typeof(SaveLoadCore).Assembly;
        var files = game.GetType("FileBrowser", true);
        var video = game.GetType("Zompiercer.GUI.VideoSettings", true);
        Check((bool)AccessTools.Method(isolation, "get_Ready").Invoke(null, null), "LAN not ready");
        Check(!((bool)AccessTools.Method(isolation, "get_Active").Invoke(null, null)), "Already active");
        foreach (var method in new[] {
            AccessTools.Method(video, "MigrateSettingsOutOfSavesFolder"),
            AccessTools.Method(typeof(SaveLoadCore), "SaveFromMenu"),
            AccessTools.Method(typeof(SaveLoadCore), "LoadGame"),
            AccessTools.Method(typeof(SaveLoadCore), "PerformAutoSave"),
            AccessTools.Method(files, "GetAllFolders"),
            AccessTools.Method(game.GetType("BinarySaver", true), "Save") })
        {
            var info = Harmony.GetPatchInfo(method);
            Check(info != null && info.Owners.Contains(Owner), "Missing LAN hook: " + method.Name);
        }
        Logger.LogInfo("LAN ready, native hooks verified");
        var core = SaveLoadCore.global;
        var original = core.SavesPath;
        var staging = core.SavesStagingPath;
        var session = Path.Combine(Paths.BepInExRootPath, "LAN-sessions", "compat-test-" + Guid.NewGuid().ToString("N"));
        Check((bool)AccessTools.Method(isolation, "Activate").Invoke(null, new object[] { session }), "Activation failed");
        Check(core.SavesPath == session && core.SavesStagingPath == Path.Combine(session, ".staging")
            && core.SavesPath != original && core.SavesStagingPath != staging && !core.AutoSaveEnabled, "Staging path");
        Check((bool)AccessTools.Method(isolation, "Enforce").Invoke(null, null), "Enforce");
        Check(!(bool)AccessTools.Method(isolation, "AllowNormalSession").Invoke(null, null), "Guest protection");
        Logger.LogInfo("Guest session active, ordinary saves protected");
        var write = AccessTools.Method(files, "SaveStagingFileInFolder");
        var commit = AccessTools.Method(files, "ReplaceStagingSavesFolder");
        var cleanup = AccessTools.Method(files, "RemoveSaveStaging");
        for (int i = 0; i < 2; ++i)
        {
            Check((bool)write.Invoke(null, new object[] { new object[] { "test-" + i }, "test.dat", "test" }), "Write");
            Check(File.Exists(Path.Combine(core.SavesStagingPath, "test", "test.dat")), "Staging file missing");
            commit.Invoke(null, new object[] { "test" });
            Check(File.Exists(Path.Combine(session, "test", "test.dat")), "Commit");
            Check(!Directory.Exists(Path.Combine(session, "test.old")), "Temporary backup");
        }
        Check((bool)write.Invoke(null, new object[] { new object[] { "test" }, "test.dat", "aborted" }), "Write for cleanup");
        cleanup.Invoke(null, new object[] { "aborted" });
        Check(!Directory.Exists(Path.Combine(core.SavesStagingPath, "aborted")), "Cleanup");
        Logger.LogInfo("Native guest save, replacement and cleanup completed");
    }
}
