using System;
using nel;

namespace CradleNoels.Battle;

partial class RESULT
{
    /// <summary>The window's content was just built (also after a language change): the parts CUI cannot declare are added now.</summary>
    internal event Action<UiBoxDesigner> Rebuilt;

    private void Built(UiBoxDesigner designer) => Rebuilt?.Invoke(designer);
}
