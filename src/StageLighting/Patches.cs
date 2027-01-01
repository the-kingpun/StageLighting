using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace StageLighting
{
    /// <summary>Hands the camera and controls to turret mode while the local player is aiming, and hooks up messages.</summary>
    [HarmonyPatch]
    internal static class Patches
    {
        [HarmonyPatch(typeof(GameCamera), "UpdateCamera"), HarmonyPrefix]
        private static bool ReplaceCamera(GameCamera __instance, Camera ___m_camera) =>
            !TurretMode.UpdateCamera(__instance.transform, ___m_camera);

        [HarmonyPatch(typeof(Player), "TakeInput"), HarmonyPostfix]
        private static void BlockPlayer(Player __instance, ref bool __result) =>
            __result &= !(TurretMode.Active && __instance == Player.m_localPlayer);

        [HarmonyPatch(typeof(PlayerController), "TakeInput"), HarmonyPostfix]
        private static void BlockMovement(ref bool __result) => __result &= !TurretMode.Active;

        // Without this, whatever the light points at would show its own prompts.
        [HarmonyPatch(typeof(Player), "UpdateHover"), HarmonyPostfix]
        private static void BlockHover(Player __instance, ref GameObject ___m_hovering, ref Character ___m_hoveringCreature)
        {
            if (TurretMode.Active && __instance == Player.m_localPlayer)
            {
                ___m_hovering = null;
                ___m_hoveringCreature = null;
            }
        }

        // The laser dot marks the aim. The crosshair sits a little above it and would mislead.
        [HarmonyPatch(typeof(Hud), "UpdateCrosshair"), HarmonyPostfix]
        private static void HideCrosshair(Image ___m_crosshair)
        {
            if (TurretMode.Active)
            {
                ___m_crosshair.gameObject.SetActive(false);
            }
        }

        // Escape leaves turret mode or closes the settings instead of opening the menu.
        [HarmonyPatch(typeof(Menu), "Update"), HarmonyPrefix]
        private static bool HoldMenu() => !(TurretMode.Active || ConfigDialog.HoldsMenu) || Game.instance.IsShuttingDown();

        [HarmonyPatch(typeof(Game), "Start"), HarmonyPostfix]
        private static void RegisterMessages() => LinkGroups.Register();
    }
}
