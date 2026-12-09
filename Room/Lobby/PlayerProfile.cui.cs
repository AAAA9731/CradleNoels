using CradleLoader;
using System.Collections.Generic;
using CradleLoader.UI;
using CradleNoels.Title;
using nel;
using UnityEngine;
using XX;

namespace CradleNoels.Room.Lobby;

internal partial class PLAYERPROFILE
{
    UiBoxDesigner ICUI.GetUIWindow(UiBoxDesignerFamily source) => TitleFlow.PrepareEditorWindow(GetUIWindow(source));

    private bool SelectPreviousSkin(aBtn button) => SelectSkin(-1);

    private bool SelectNextSkin(aBtn button) => SelectSkin(1);

    private bool SelectSkin(int direction)
    {
        ViewModel.LocalPlayer.CycleSkin(direction);
        RefreshPreview();
        return true;
    }

    private void BindProfile(UiBoxDesigner designer)
    {
        NicknameBadge.Bind(NicknameSample, ViewModel.LocalPlayer);
        foreach (var swatch in Root.GetComponentsInChildren<aBtnColorCell>(true))
            swatch.addClickFn(ChooseBackground);

        BackgroundHex.addBlurFn(field =>
        {
            field.setValue(ViewModel.LocalPlayer.BackgroundHex, call_changed_delay: false);
            return true;
        });
        var animator = designer.GetComponent<PreviewAnimator>() ?? designer.gameObject.AddComponent<PreviewAnimator>();
        animator.Bind(ShowFrame);
    }

    private bool ChooseBackground(aBtn button)
    {
        var color = ((aBtnColorCell)button).getColor();
        ViewModel.LocalPlayer.NicknameBackground = (int)(C32.c2d(color) & 0xFFFFFFu);
        BackgroundHex.setValue(ViewModel.LocalPlayer.BackgroundHex, call_changed_delay: false);
        return true;
    }

    private readonly Dictionary<string, MImage> frames = new();

    // Switching skin redraws at once instead of waiting for the next animation tick.
    private void RefreshPreview() => ShowFrame(PreviewAnimator.CurrentFrame);

    private void ShowFrame(int frame)
    {
        string path = NoelSkins.PreviewFile(ViewModel.LocalPlayer.SkinIndex, frame);
        if (!frames.TryGetValue(path, out MImage image))
        {
            var resources = CLAPI.Res.For(Plugin.PluginInstance.Info.Metadata.GUID).MountDefault();
            frames[path] = image = resources.Own.Image(path);
        }
        CharacterPreview.MI = image;
        CharacterPreview.UvRect = new Rect(0f, 0f, image.width, image.height);
        CharacterPreview.scale = Mathf.Min(
            CharacterPreview.get_swidth_px() / image.width,
            CharacterPreview.get_sheight_px() / image.height);
        CharacterPreview.redraw_flag = true;
    }
}
