using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using Jotunn.Managers;
using Jotunn.Utils;

namespace StageLighting
{
    [BepInPlugin(Guid, "StageLighting", Version)]
    [BepInDependency(Jotunn.Main.ModGuid)]
    [NetworkCompatibility(CompatibilityLevel.EveryoneMustHaveMod, VersionStrictness.Minor)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "thekingpun.stagelighting";
        public const string Version = "0.5.0";

        internal static ManualLogSource Log;

        private void Awake()
        {
            Log = Logger;
            Fog.Init(Config);
            new Harmony(Guid).PatchAll();
            PrefabManager.OnVanillaPrefabsAvailable += AddPieces;
        }

        private void OnDestroy()
        {
            TurretMode.End();
            ConfigDialog.Close();
        }

        private static void AddPieces()
        {
            PrefabManager.OnVanillaPrefabsAvailable -= AddPieces;
            ParCan.Register();
        }
    }
}
