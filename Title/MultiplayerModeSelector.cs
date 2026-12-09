using nel.title;
using UnityEngine;
using XX;

namespace CradleNoels.Title
{
    /// <summary>Choice on the title screen's host/client page; the values are the page's cursor positions.</summary>
    internal enum MultiplayerMode
    {
        Host,
        Client,
    }

    /// <summary>
    /// The title screen's host/client page: the game's difficulty box (picture carousel, left/right, submit, cancel) with the
    /// multiplayer picture and texts. <see cref="TitleFlow"/> puts it in place of the difficulty box and reads the choice.
    /// </summary>
    internal sealed class MultiplayerModeSelector : UiTitleDifficultyConfirm
    {
        /// <summary>The host/client picture: two halves side by side, host on the left. Loaded by <see cref="TitleFlow.LoadPicture"/>.</summary>
        internal static MImage Picture;

        private bool taken;

        public MultiplayerModeSelector(SceneTitleTemp title, MultiplayerMode cursor) : base(null, -4.25f, title, (int)cursor, 2)
        {
        }

        public override int prepareMesh(MeshDrawer Md, int start_id)
        {
            Md.chooseSubMesh(start_id, false, false);
            Md.setMaterial(Picture.getMtr(BLEND.NORMAL, -1), false);
            return 1;
        }

        public override void drawScrollPicture(int i, float cx, float cy, float scale)
        {
            Md.chooseSubMesh(1);
            // The mod material supplies the artwork. The native carousel atlas sets its display size.
            Md.initForImg(Title.MIdifficulty.Tx);
            const float half = 0.5f;
            Md.uvRect(half * i, 0f, half, 1f, false, false)
                .RotaGraph(cx + 150f, cy, scale * 0.8f, 0f, null, false);
        }

        public override void fineText(int cursor)
        {
            FbT.text_content = TX.Get("cradlenoels_title_mode_top", "");
            FbB.text_content = TX.Get(cursor == 0 ? "cradlenoels_title_mode_desc_host" : "cradlenoels_title_mode_desc_client", "");
            FbC.text_content = TX.Get(cursor == 0 ? "cradlenoels_title_mode_host" : "cradlenoels_title_mode_client", "");
        }

        /// <summary>Never "decided" for the title scene, which would start a new game; the choice is read with <see cref="TryTakeChoice"/>.</summary>
        public override bool isDecided(out int _result)
        {
            _result = result;
            return false;
        }

        /// <summary>
        /// Once the player submits a choice, play its sound and fade out.
        /// </summary>
        public bool TryTakeChoice(out MultiplayerMode mode)
        {
            mode = (MultiplayerMode)diff_cursor;
            if (taken || result < 0)
            {
                return false;
            }
            taken = true;
            SND.Ui.play("enter");
            deactivate();
            return true;
        }

        public override string ToString()
        {
            return "<MultiplayerModeSelector>";
        }
    }
}
