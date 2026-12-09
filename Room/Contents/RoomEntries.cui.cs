using System;
using CradleLoader.Res.Pxls;
using CradleLoader.UI;
using CradleNoels.Title;
using nel;
using PixelLiner;
using UnityEngine;
using XX;

namespace CradleNoels.Room.Contents;

internal partial class ROOMENTRIES
{
    UiBoxDesigner ICUI.GetUIWindow(UiBoxDesignerFamily source) => TitleFlow.PrepareEditorWindow(GetUIWindow(source));

    private void BindPreview(UiBoxDesigner designer)
    {
        // The catalog is paged with < >, so it never scrolls; the disabled/selected list on the right does, with its bar shown.
        ConfiguredList.AttachScroll.show_scroll_bar = true;
        var preview = designer.GetComponent<CatalogPreview>() ?? designer.gameObject.AddComponent<CatalogPreview>();
        preview.Bind(ViewModel, EntryPreview);
    }
}

// Load only the highlighted portrait. The title has no map instance or active enemy.
internal sealed class CatalogPreview : MonoBehaviour
{
    private static readonly Color32 IconColor = C32.d2c(UiBoxDesigner.text_color);

    private RoomEntriesViewModel model;
    private FillImageBlock image;
    private RoomCatalogEntry selected;
    private PxlCharacter character;
    private PxlsCharacterHandle modCharacter;
    private MTIOneImage texture;
    private string pose;
    private string LoadKey => "CradleNoels.Preview." + GetInstanceID();

    internal void Bind(RoomEntriesViewModel source, FillImageBlock target)
    {
        if (model != null) model.SelectionChanged -= Select;
        model = source;
        image = target;
        model.SelectionChanged += Select;
        Select();
    }

    private void Select()
    {
        Release();
        selected = model.Selected;
        image.gameObject.SetActive(selected != null);
        if (selected == null) return;
        try
        {
            if (selected.Kind != RoomEntryKind.Enemy)
            {
                MImage icon = selected.Icon?.Invoke();
                if (icon != null) Draw(icon, null, IconColor);
                else DrawIcon(selected.IconFrame ?? selected.Item?.getIconPF() ?? MTRX.getPF("itemrow_category.0"));
                return;
            }
            DrawIcon(MTRX.getPF("wmap_enemy"));
            if (selected.Character != null)
            {
                pose = selected.Npc.InitialPose;
                modCharacter = selected.Character();
            }
            else
            {
                string name = selected.Enemy?.anim_chara_name;
                if (string.IsNullOrEmpty(name) || name.Contains("||")) return;
                pose = selected.Enemy.FG_pose ?? "stand";
                string file = name.StartsWith("N_", StringComparison.Ordinal) ? name.Substring(2) : name;
                character = MTRX.loadMtiPxc(out texture, name, "Enemies/" + file + ".pxls", LoadKey);
            }
        }
        catch (Exception ex) { PreviewFailed(ex); }
    }

    private void Update()
    {
        if (character == null && modCharacter == null) return;
        try
        {
            if (modCharacter != null)
            {
                if (modCharacter.IsFaulted) { Release(); return; }
                character = modCharacter.Character;
            }
            if (character == null || !character.isLoadCompleted()) return;
            var idle = character.getPoseByName(pose) ?? character.getPoseByName("stand");
            if (idle == null && character.countPoses() > 0) idle = character.getPose(0);
            var sequence = idle?.getSequence(0);
            if (sequence != null && sequence.countFrames() > 0)
            {
                var frame = sequence.getFrame(0);
                Draw(modCharacter?.Image ?? MTRX.getMI(character, no_make_mi: true), frame, MTRX.ColWhite);
            }
            character = null;
            modCharacter = null;
        }
        catch (Exception ex) { PreviewFailed(ex); }
    }

    private void DrawIcon(PxlFrame frame) => Draw(MTRX.getMI(frame), frame, IconColor);

    private void Draw(MImage source, PxlFrame frame, Color32 tint)
    {
        if (source == null || source.Tx == null) return;
        image.resetMaterial();
        image.Col = tint;
        image.MI = source;
        image.PF = frame;
        image.UvRect = new Rect(0, 0, source.width, source.height);
        image.scale = Mathf.Min(image.get_swidth_px() / Math.Max(1, frame?.pPose.width ?? source.width),
            image.get_sheight_px() / Math.Max(1, frame?.pPose.height ?? source.height));
        image.redraw_flag = true;
    }

    private void PreviewFailed(Exception ex)
    {
        Plugin.Logger.LogDebug($"Catalog preview for {selected?.Key}: {ex.Message}");
        Release();
    }

    private void Release()
    {
        character = null;
        modCharacter = null;
        texture?.remLoadKey(LoadKey);
        texture = null;
    }

    private void OnDestroy()
    {
        if (model != null) model.SelectionChanged -= Select;
        Release();
    }
}
