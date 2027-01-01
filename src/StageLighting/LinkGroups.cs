using System.Collections.Generic;

namespace StageLighting
{
    /// <summary>
    /// Lights with the same group number share their settings. A player's game only knows the
    /// lights nearby, so the server, which knows them all, looks up and updates the rest.
    /// </summary>
    internal static class LinkGroups
    {
        public const int MaxGroup = 9999;

        private const string AskRpc = "SL_AskGroup", AnswerRpc = "SL_GroupAnswer", SendRpc = "SL_SetGroup";

        /// <summary>Called for each world that is entered, as the game starts with no messages registered.</summary>
        public static void Register()
        {
            ZRoutedRpc.instance.Register<ZDOID, int>(AskRpc, OnAsk);
            ZRoutedRpc.instance.Register<ZDOID, int, int, ZPackage>(AnswerRpc, OnAnswer);
            ZRoutedRpc.instance.Register<int, ZPackage>(SendRpc, OnSend);
        }

        public static int GroupOf(ZDO zdo)
        {
            int group = zdo.GetInt(StageLight.GroupKey);
            return group > 0 && group <= MaxGroup ? group : 0;
        }

        /// <summary>Asks how many other lights are in the group and what their settings are.</summary>
        public static void Ask(ZDOID light, int group) =>
            ZRoutedRpc.instance?.InvokeRoutedRPC(AskRpc, light, group);

        /// <summary>Gives every light of the group in the world these settings.</summary>
        public static void Send(int group, byte[] settings) =>
            ZRoutedRpc.instance?.InvokeRoutedRPC(SendRpc, group, new ZPackage(settings));

        private static void OnAsk(long sender, ZDOID light, int group)
        {
            if (!ZNet.instance.IsServer())
            {
                return;
            }
            HashSet<ZDO> members = Members(group);
            members.RemoveWhere(zdo => zdo.m_uid == light);
            byte[] settings = null;
            foreach (ZDO zdo in members)
            {
                settings = settings ?? zdo.GetByteArray(StageLight.SettingsKey);
            }
            ZRoutedRpc.instance.InvokeRoutedRPC(sender, AnswerRpc, light, group, members.Count,
                new ZPackage(settings ?? new LightSettings().ToBytes()));
        }

        private static void OnAnswer(long sender, ZDOID light, int group, int others, ZPackage settings) =>
            StageLight.GroupAnswered(light, group, others, settings.GetArray());

        private static void OnSend(long sender, int group, ZPackage settings)
        {
            if (!ZNet.instance.IsServer())
            {
                return;
            }
            byte[] bytes = LightSettings.FromBytes(settings.GetArray()).ToBytes();
            foreach (ZDO zdo in Members(group))
            {
                if (!StageLight.SameBytes(bytes, zdo.GetByteArray(StageLight.SettingsKey)))
                {
                    zdo.SetOwner(ZDOMan.GetSessionID());
                    zdo.Set(StageLight.SettingsKey, bytes);
                }
            }
        }

        // A set, because the game's search can list an object twice.
        private static HashSet<ZDO> Members(int group)
        {
            var found = new List<ZDO>();
            int index = 0;
            while (!ZDOMan.instance.GetAllZDOsWithPrefabIterative(ParCan.PrefabName, found, ref index))
            {
            }
            var members = new HashSet<ZDO>(found);
            members.RemoveWhere(zdo => group <= 0 || GroupOf(zdo) != group);
            return members;
        }
    }
}
