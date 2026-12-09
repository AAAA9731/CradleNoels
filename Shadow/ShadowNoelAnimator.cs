using m2d;
using nel;

namespace CradleNoels.Shadow
{
    /// <summary>Animator of a remote Noel. PrNoelAnimator reads "is this the player's own PRNoel" from its owner, so a ShadowNoel gets the plain outfit.</summary>
    public class ShadowNoelAnimator : PrNoelAnimator
    {
        public ShadowNoelAnimator(PR _Pr, M2PxlAnimatorRT _Anm, PrPoseContainer _PCon, bool execute_initS = true) : base(_Pr, _Anm, _PCon, execute_initS)
        {
        }
    }
}
