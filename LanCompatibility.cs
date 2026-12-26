using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using BepInEx;
using HarmonyLib;
using Zompiercer.SaveLoad;

namespace ZompiercerLanCompatibility
{
    [BepInPlugin("local.zompiercer.compatibility", "LAN compatibility", "1.0.0")]
    [BepInProcess("Zompiercer.exe")]
    public sealed class Patcher : BaseUnityPlugin
    {
        private const string LanHash = "2958997C92F83A3566D8489D07AEE042E127B2A7F24176C6B417206731C9DD1E";
        private const string GameHash = "C9BB89176B1F828657815FA991026668A68095CB8EB6943875BDF048BD1A296F";
        private const string VideoSettings = "Zompiercer.GUI.VideoSettings";
        private static Func<bool> active;
        private static Func<string, bool> leaf;
        private static Action requireIsolation;
        private static Action<string, bool> validatePath;
        private static Action<string> reject;

        private static bool Matches(string path, string expected)
        {
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "") == expected;
        }

        private void Awake()
        {
            var lan = Path.Combine(Paths.PluginPath, "ZompiercerLAN.dll");
            var game = Path.Combine(Paths.ManagedPath, "Assembly-CSharp.dll");
            if (!File.Exists(lan)) return;
            var harmony = new Harmony("local.zompiercer.lan.compat");
            try
            {
                if (!Matches(lan, LanHash) || !Matches(game, GameHash))
                {
                    Logger.LogWarning("Unsupported game or LAN version. Compatibility hooks skipped.");
                    return;
                }
                var isolation = Assembly.LoadFile(lan).GetType("ZompiercerLAN.LanSaveIsolation", true);
                var assembly = typeof(SaveLoadCore).Assembly;
                var video = assembly.GetType(VideoSettings, true);
                var files = assembly.GetType("FileBrowser", true);
                active = Bind<Func<bool>>(isolation, "get_Active");
                leaf = Bind<Func<string, bool>>(isolation, "Leaf");
                requireIsolation = Bind<Action>(isolation, "RequireIsolation");
                validatePath = Bind<Action<string, bool>>(isolation, "ValidatePath");
                reject = Bind<Action<string>>(isolation, "Reject");

                harmony.Patch(Method(isolation, "Apply"), postfix: Hook("ApplyStaging"));
                harmony.Patch(Method(files, "SaveStagingFileInFolder"), prefix: Hook("CheckStagedFile"));
                harmony.Patch(Method(files, "ReplaceStagingSavesFolder"), prefix: Hook("CheckStagedFolder"));
                harmony.Patch(Method(files, "RemoveSaveStaging"), prefix: Hook("CheckStagedFolder"));
                harmony.Patch(Method(video, "MigrateSettingsOutOfSavesFolder"), prefix: Hook("AllowMigration"));
                harmony.Patch(Method(isolation, "Settings"), prefix: Hook("AdaptSettings"));
                Logger.LogInfo("Installed video settings and guest staging compatibility for LAN 2.8.10.");
            }
            catch (Exception error)
            {
                harmony.UnpatchSelf();
                Logger.LogError(error);
            }
        }

        private static MethodInfo Method(Type type, string name)
        {
            var method = AccessTools.DeclaredMethod(type, name);
            if (method == null) throw new MissingMethodException(type.FullName, name);
            return method;
        }

        private static T Bind<T>(Type type, string name) where T : class
        {
            return (T)(object)Delegate.CreateDelegate(typeof(T), Method(type, name));
        }

        private static HarmonyMethod Hook(string name)
        {
            return new HarmonyMethod(Method(typeof(Patcher), name));
        }

        // Only migration still accesses SavesPath. LAN's own transpiler must check that method.
        private static void AdaptSettings(string __0, ref string[] __1)
        {
            if (__0 == VideoSettings && __1.Length == 2 &&
                __1[0] == "SaveNewSettings" && __1[1] == "LoadSettings")
                __1 = new[] { "MigrateSettingsOutOfSavesFolder" };
        }

        private static bool AllowMigration()
        {
            return !active();
        }

        private static void ApplyStaging(SaveLoadCore __0)
        {
            if (!active()) return;
            string staging = Path.Combine(__0.SavesPath, ".staging");
            if (__0.SavesStagingPath == staging) return;
            validatePath(staging, false);
            __0.SavesStagingPath = staging;
            __0.SavesStagingPathSlash = staging + Path.DirectorySeparatorChar;
        }

        private static void CheckStagedFile(string __1, string __2)
        {
            if (!active()) return;
            CheckStagedFolder(__2);
            if (!leaf(__1)) reject("Invalid staging filename.");
            validatePath(Path.Combine(SaveLoadCore.global.SavesStagingPath, __2, __1), false);
        }

        private static void CheckStagedFolder(string __0)
        {
            if (!active()) return;
            requireIsolation();
            if (!leaf(__0) || __0.Equals(".staging", StringComparison.OrdinalIgnoreCase))
                reject("Invalid staging folder.");
            var saves = SaveLoadCore.global;
            validatePath(Path.Combine(saves.SavesStagingPath, __0), false);
            validatePath(Path.Combine(saves.SavesPath, __0), false);
            validatePath(Path.Combine(saves.SavesPath, __0 + ".old"), false);
        }
    }
}
