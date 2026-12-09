using nel;
using nel.gm;
using XX;

namespace CradleNoels
{
    public static class UiMenuMul
    {
        /// <summary>The game menu, captured in Patch_UiGameMenu_Awake; UiGMCMultiplayer closes it from its buttons.</summary>
        public static UiGameMenu GM;

        public static UiBoxDesigner BxP;
        public static UiBoxDesigner BxPD;

        public static aBtn SendMsgButton;

        public static UiBoxDesigner BxSB;
        public static UiBoxDesigner BxSSI;

        public static UiBoxDesigner BxSS;

        public static UiBoxDesigner BxSL;
    }
}
