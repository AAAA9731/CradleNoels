using System;
using CradleLoader.UI;
using CradleNoels.Host;
using CradleNoels.Title;

namespace CradleNoels.Client;

internal sealed class JoinRoomViewModel : CuiViewModel
{
    private string address = "127.0.0.1";
    private int port = HostConfigViewModel.DefaultPort;
    private string password = "";
    private string status = "";
    private bool connecting;

    public JoinRoomViewModel()
    {
        JoinCommand = new CuiCommand(() => JoinRequested?.Invoke(Address.Trim(), Port, Password),
            () => CanJoin && !string.IsNullOrWhiteSpace(Address));
        BackCommand = new CuiCommand(TitleFlow.BackFromHostConfig);
    }

    public string Address
    {
        get => address;
        set { if (Set(ref address, value ?? "")) JoinCommand.RaiseCanExecuteChanged(); }
    }
    public int Port { get => port; set => Set(ref port, Math.Clamp(value, 1, 65535)); }
    public string Password { get => password; set => Set(ref password, value ?? ""); }
    public string Status { get => status; private set => Set(ref status, value); }
    public bool CanJoin => !connecting;
    public CuiCommand JoinCommand { get; }
    public CuiCommand BackCommand { get; }
    internal event Action<string, int, string> JoinRequested;
    internal void SetStatus(bool busy, string message)
    {
        connecting = busy;
        Status = message;
        OnPropertyChanged(nameof(CanJoin));
        JoinCommand.RaiseCanExecuteChanged();
    }
}
