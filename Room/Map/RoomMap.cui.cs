using CradleLoader;
using CradleLoader.Res;
using CradleLoader.UI;
using CradleNoels.Title;
using nel;
using UnityEngine;
using XX;

namespace CradleNoels.Room.Map;

internal partial class ROOMMAP
{
    UiBoxDesigner ICUI.GetUIWindow(UiBoxDesignerFamily source) => TitleFlow.PrepareEditorWindow(GetUIWindow(source));

    private void BindMap(UiBoxDesigner designer)
    {
        Maps.AttachScroll.show_scroll_bar = false;
        var preview = designer.GetComponent<BattlefieldPreview>() ?? designer.gameObject.AddComponent<BattlefieldPreview>();
        preview.Bind(ViewModel, Panorama);
    }
}

internal interface IBattlefieldPreview
{
    RoomBattlefield Selected { get; }
    event System.Action PreviewChanged;
}

internal sealed class BattlefieldPreview : MonoBehaviour
{
    private IBattlefieldPreview model;
    private FillImageBlock target;
    private IResourceLease<MImage> lease;
    private string path;

    internal void Bind(IBattlefieldPreview source, FillImageBlock image)
    {
        if (model != null) model.PreviewChanged -= Refresh;
        model = source;
        target = image;
        model.PreviewChanged += Refresh;
        Refresh();
    }

    private void Refresh()
    {
        string selectedPath = model.Selected?.ImagePath;
        if (path != selectedPath)
        {
            target.MI = null;
            lease?.Dispose();
            lease = null;
            path = null;
            if (selectedPath != null)
            {
                var resources = CLAPI.Res.For(Plugin.PluginInstance.Info.Metadata.GUID).MountDefault();
                lease = resources.Image(selectedPath);
                path = selectedPath;
            }
        }
        target.gameObject.SetActive(lease != null);
        if (lease == null) return;
        var image = lease.Value;
        target.MI = image;
        target.UvRect = new Rect(0, 0, image.width, image.height);
        target.scale = Mathf.Min(target.get_swidth_px() / image.width, target.get_sheight_px() / image.height);
        target.redraw_flag = true;
    }

    private void OnDestroy()
    {
        if (model != null) model.PreviewChanged -= Refresh;
        lease?.Dispose();
    }
}
