using m2d;
using nel;

namespace CradleNoels.Shadow
{
    /// <summary>
    /// Animator of a remote Noel. PrNoelAnimator reads "is this the player's own PRNoel" from its owner, so a ShadowNoel gets the
    /// plain outfit, and then never makes the hat object that its frame check later asks about; it is made here.
    /// </summary>
    public class ShadowNoelAnimator : PrNoelAnimator
    {
        public ShadowNoelAnimator(PR _Pr, M2PxlAnimatorRT _Anm, PrPoseContainer _PCon, bool execute_initS = true) : base(_Pr, _Anm, _PCon, execute_initS)
        {
            if (Hat == null)
            {
                Hat = Pr.Mp.createMover<M2NoelHat>("NoelHat", Pr.x, Pr.y);
                Hat.do_not_destruct_when_remove = true;
                Hat.initImage(PCon.getHatImgArray());
                Hat.gameObject.SetActive(false);
                Hat.gameObject.transform.SetParent(null, false);
            }
        }
    }
}
