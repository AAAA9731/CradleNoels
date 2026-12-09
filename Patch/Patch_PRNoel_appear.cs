using HarmonyLib;
using m2d;
using nel;
using CradleNoels.SN;
using XX;

namespace CradleNoels.Patch
{
    [HarmonyPatch(typeof(PRNoel), nameof(PRNoel.appear))]
    public class Patch_PRNoel_appear
    {
        [HarmonyPostfix]
        static void Postfix(Map2d Mp)
        {
            if (!CNTools.PeerIngameInited && DB.InitConfig is not null)
            {
                CNTools.InitNetworking(DB.InitConfig);
                CNTools.PeerIngameInited = true;
            }
            if (DB.InitConfig is not null && CNTools.LocalID != -1)
            {
                if (DB.InitConfig.InvisibleNickname)
                {
                    ShadowNoelExtensions.GenerateMainPRNickname(TX.Get("multiplayer_noel_nickname") + CNTools.LocalID.ToString());
                }
                else
                {
                    ShadowNoelExtensions.GenerateMainPRNickname(DB.InitConfig.nickName == "" ? $"Nickname#{CNTools.LocalID}" : DB.InitConfig.nickName);
                }
            }
        }
    }
}
