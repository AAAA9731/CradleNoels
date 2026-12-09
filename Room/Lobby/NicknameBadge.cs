using System;
using System.ComponentModel;
using UnityEngine;
using XX;

namespace CradleNoels.Room.Lobby;

internal sealed class NicknameBadge : MonoBehaviour
{
    private FillBlock label;
    private RoomPlayer player;

    internal static void Bind(FillBlock label, RoomPlayer player)
    {
        var badge = label.GetComponent<NicknameBadge>() ?? label.gameObject.AddComponent<NicknameBadge>();
        badge.Unsubscribe();
        badge.label = label;
        badge.player = player;
        player.PropertyChanged += badge.OnPlayerChanged;
        badge.Refresh();
    }

    private void OnPlayerChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RoomPlayer.DisplayBackground)) Refresh();
    }

    private void Refresh()
    {
        var background = C32.d2c(0xFF000000u | (uint)player.DisplayBackground);
        label.Col = background;
        double luminance = 0.2126 * Linear(background.r) + 0.7152 * Linear(background.g) + 0.0722 * Linear(background.b);
        label.TxCol = luminance > 0.179 ? new Color32(0, 0, 0, 255) : new Color32(255, 255, 255, 255);
        label.redraw(force: true);
    }

    private static double Linear(byte channel)
    {
        double srgb = channel / 255d;
        return srgb <= 0.04045 ? srgb / 12.92 : Math.Pow((srgb + 0.055) / 1.055, 2.4);
    }

    private void Unsubscribe()
    {
        if (player != null) player.PropertyChanged -= OnPlayerChanged;
    }

    private void OnDestroy() => Unsubscribe();
}
