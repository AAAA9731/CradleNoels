using System;
using System.Collections;
using System.Text.RegularExpressions;
using m2d;
using nel;
using UnityEngine;
using XX;

namespace CradleNoels.Shadow
{
    /// <summary>
    /// Floating label that follows a Noel: a player's nickname, or the short message they just sent.
    /// It is a map mover so it moves with the map, but its text is drawn on the GUI layer.
    /// </summary>
    public class ShadowNoelNickname : M2Attackable
    {
        private static readonly Regex Tags = new("<[^>]*>", RegexOptions.Compiled);

        // Looking the cameras up by name scans the scene; do it once and again only after they are replaced.
        private static Transform worldCamera;
        private static Transform guiCamera;
        private static int nextCameraSearch;

        private PRMain followTarget;
        private TextRenderer Tx;
        private TextRenderer TxBg;
        private GameObject GobTx;
        private GameObject GobBg;
        public Vector2 followOffset = new(0f, -1.5f);
        public float followLerp = 0.15f;
        public bool immediateFollow = false;
        private string baseText = "";
        private string suffix = "";
        private string shownText = "";
        private bool userHidden;
        private Color32 txColor = MTRX.ColWhite;
        private Color32 bgColor = new(0, 0, 0, 1);
        private float txSize = 18f;
        private ALIGN txAlign = ALIGN.CENTER;
        private ALIGNY txAlignY = ALIGNY.MIDDLE;
        private float txOffsetPixelX = 0f;
        private float txOffsetPixelY = -40f;

        public override HITTYPE getHitType(M2Ray Ray)
        {
            return HITTYPE.NONE;
        }

        public override RAYHIT can_hit(M2Ray Ray)
        {
            return RAYHIT.NONE;
        }

        public override bool isDamagingOrKo()
        {
            return false;
        }

        public override void appear(Map2d Mp)
        {
            base.appear(Mp);
            this.floating = true;
            this.base_gravity = 0f;
            base.gameObject.layer = 2;
            base.carryable_other_object = false;
        }

        public void SetFollowTarget(PRMain target, Vector2? offset = null)
        {
            this.followTarget = target;
            if (offset.HasValue)
            {
                this.followOffset = offset.Value;
            }
            if (target != null && this.Mp != null)
            {
                this.setTo(
                    target.x + followOffset.x,
                    target.y + followOffset.y
                );
            }
        }

        public PRMain GetFollowTarget()
        {
            return this.followTarget;
        }

        public bool HasTarget()
        {
            return this.followTarget != null && !this.followTarget.destructed;
        }

        /// <summary>Sets the text; an empty text hides the label until the next one.</summary>
        public void SetText(string text)
        {
            text ??= "";
            if (this.baseText == text) return;
            this.baseText = text;
            Refresh();
        }

        /// <summary>Appends the connection delay after the text; null removes it.</summary>
        public void SetPing(int? milliseconds)
        {
            string value = milliseconds.HasValue ? " - " + milliseconds.Value + "ms" : "";
            if (this.suffix == value) return;
            this.suffix = value;
            Refresh();
        }

        public void ShowText()
        {
            this.userHidden = false;
        }

        public void HideText()
        {
            this.userHidden = true;
        }

        public void SetTextColor(Color32 color)
        {
            this.txColor = color;
            this.Tx?.Col(color);
        }

        public void SetTextColor(uint color)
        {
            this.SetTextColor(C32.d2c(color));
        }

        public void SetTextSize(float size)
        {
            this.txSize = size;
            this.Tx?.Size(size);
        }

        public void SetTextAlign(ALIGN ax, ALIGNY ay)
        {
            this.txAlign = ax;
            this.txAlignY = ay;
            this.Tx?.Align(ax).AlignY(ay);
        }

        public void SetTextOffset(float pixelX, float pixelY)
        {
            this.txOffsetPixelX = pixelX;
            this.txOffsetPixelY = pixelY;
        }

        public void SetAlpha(float alpha)
        {
            this.Tx?.Alpha(alpha);
        }

        public string GetCurrentText()
        {
            return this.baseText;
        }

        public bool IsTextShowing()
        {
            return this.GobTx != null && this.GobTx.activeSelf;
        }

        public void SetBgColor(Color color)
        {
            this.bgColor = color;
            this.TxBg?.Col(color);
        }

        // Text width in half-width cells: tags take none, wide characters take two.
        internal static int DisplayWidth(string text)
        {
            int width = 0;
            foreach (char c in Tags.Replace(text, ""))
            {
                width += c >= 0x1100 ? 2 : 1;
            }
            return width;
        }

        private void Refresh()
        {
            string text = this.baseText.Length == 0 ? "" : this.baseText + this.suffix;
            if (text == this.shownText) return;
            this.shownText = text;
            if (text.Length == 0) return;
            EnsureTextRenderer();
            this.Tx.html_mode = true;
            this.Tx.Txt(text);
            FineBackground();
        }

        private void FineBackground()
        {
            if (this.TxBg == null) return;
            float factor = DisplayWidth(this.shownText) * 1.3461f + 2.7667f;
            this.TxBg.transform.localScale = new(factor, 1, 1);
        }

        private void EnsureTextRenderer()
        {
            if (this.Tx != null) return;
            this.GobTx = IN.CreateGob(gameObject, "tx", false);
            this.GobTx.layer = 25; //25 is GUI layer
            this.Tx = this.GobTx.AddComponent<TextRenderer>();
            this.Tx.html_mode = true;
            this.Tx.auto_condense = true;
            this.Tx.Col(this.txColor);
            this.Tx.BorderCol(new Color(0, 0, 0, 1));
            this.Tx.Size(this.txSize);
            this.Tx.Align(this.txAlign).AlignY(this.txAlignY);
            IN.setZ(this.GobTx.transform, -1f);
            this.GobBg = IN.CreateGob(gameObject, "bg", false);
            this.GobBg.layer = 25;
            this.TxBg = this.GobBg.AddComponent<TextRenderer>();
            this.TxBg.setText(new STB("┃"));
            this.TxBg.Col(this.bgColor);
            this.TxBg.BorderCol(new Color(0, 0, 0, 0));
            this.TxBg.Size(40);
            this.TxBg.Alpha(0.4f);
            this.TxBg.Align(ALIGN.CENTER);
            this.TxBg.transform.localPosition += new Vector3(0, -0.5f);
            IN.setZ(this.TxBg.transform, -0.9f);
        }

        private void UpdateTextPosition()
        {
            if (this.Tx == null || this.Mp == null) return;
            float px = this.txOffsetPixelX * 0.015625f;
            float py = this.txOffsetPixelY * 0.015625f;
            Vector3 pos = this.GobTx.transform.localPosition;
            pos.x = px;
            pos.y = py;
            this.GobTx.transform.localPosition = pos;
        }

        private static bool FindCameras()
        {
            if (worldCamera != null && guiCamera != null) return true;
            if (Time.frameCount < nextCameraSearch) return false;
            nextCameraSearch = Time.frameCount + 30;
            worldCamera = GameObject.Find("CameraContainer")?.transform;
            guiCamera = GameObject.Find("CameraFinalRender to GUI")?.transform;
            return worldCamera != null && guiCamera != null;
        }

        public override void runPre()
        {
            base.runPre();
            if (base.destructed) return;
            if (this.followTarget != null && this.followTarget.destructed)
            {
                this.followTarget = null;
                return;
            }
            if (this.followTarget == null) return;
            if (!FindCameras()) return;
            Vector3 delta = worldCamera.position;
            Vector3 delta1 = guiCamera.position;
            float targetX = this.followTarget.x + this.followOffset.x - delta.x * 1.15f + delta1.x * 1.15f;
            float targetY = this.followTarget.y + this.followOffset.y + delta.y * 1.15f + delta1.y * 1.15f;
            Vector2 off = new(0, -1);
            targetX += off.x;
            targetY += off.y;
            if (this.immediateFollow)
            {
                if (base.x != targetX || base.y != targetY)
                {
                    this.setTo(targetX, targetY);
                }
            }
            else
            {
                float newX = X.NI(base.x, targetX, this.followLerp);
                float newY = X.NI(base.y, targetY, this.followLerp);
                float dx = newX - base.x;
                float dy = newY - base.y;
                if (X.Abs(dx) > 0.001f || X.Abs(dy) > 0.001f)
                {
                    this.moveBy(dx, dy, false);
                }
            }
        }

        public override void runPost()
        {
            base.runPost();
            if (base.destructed) return;
            // The text and its backing bar show and hide together; the bar used to stay behind when the text went away.
            bool visible = this.Tx != null && this.shownText.Length > 0 && !this.userHidden && ShadowNoels.ShowNicknames;
            if (this.Tx != null)
            {
                if (this.GobTx.activeSelf != visible) this.GobTx.SetActive(visible);
                if (this.GobBg.activeSelf != visible) this.GobBg.SetActive(visible);
                if (visible) UpdateTextPosition();
            }
        }

        public override void destruct()
        {
            if (base.destructed) return;
            this.Tx?.OnDestroy();
            this.Tx = null;
            this.TxBg = null;
            if (this.GobTx != null)
            {
                IN.DestroyOne(this.GobTx);
                this.GobTx = null;
            }
            if (this.GobBg != null)
            {
                IN.DestroyOne(this.GobBg);
                this.GobBg = null;
            }
            this.followTarget = null;
            base.destruct();
        }

        private Coroutine Msg;

        /// <summary>Shows a localized message letter by letter, then clears it.</summary>
        public void ShowMsg(string txtID)
        {
            if (Msg != null)
            {
                StopCoroutine(Msg);
                Msg = null;
            }
            Msg = StartCoroutine(OnMsg(txtID));
        }

        public IEnumerator OnMsg(string txtID)
        {
            string text = TX.Get(txtID);
            for (int i = 0; i < text.Length; i++)
            {
                SetText(text[..(i + 1)]);
                yield return new WaitForSecondsRealtime(0.25f);
            }
            yield return new WaitForSecondsRealtime(2f);
            SetText("");
            Msg = null;
        }
    }
}
