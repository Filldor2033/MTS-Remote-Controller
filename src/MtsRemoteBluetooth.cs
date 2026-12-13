using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

internal sealed partial class MtsRemoteMapper
{
    private const string ConnectedProperty = "System.Devices.Aep.IsConnected";
    private readonly Timer bluetoothStatusTimer = new Timer { Interval = 4000 };
    private BluetoothRemoteStatus bluetoothStatus;
    private bool checkingBluetooth;

    private enum BluetoothRemoteStatus { Unknown, Paired, Connected }

    private bool CanShowBluetoothStatus()
    {
        return !IsDisposed && Visible && WindowState != FormWindowState.Minimized &&
            toggle.Enabled && !pairing && remotePath == null;
    }

    private async void RefreshBluetoothStatus()
    {
        if (checkingBluetooth || !CanShowBluetoothStatus()) return;

        checkingBluetooth = true;
        try
        {
            bluetoothStatus = await QueryBluetoothStatus();
        }
        catch (COMException) { bluetoothStatus = BluetoothRemoteStatus.Unknown; }
        catch (UnauthorizedAccessException) { bluetoothStatus = BluetoothRemoteStatus.Unknown; }
        catch (OperationCanceledException) { bluetoothStatus = BluetoothRemoteStatus.Unknown; }
        catch (TypeLoadException) { bluetoothStatus = BluetoothRemoteStatus.Unknown; }
        catch (PlatformNotSupportedException) { bluetoothStatus = BluetoothRemoteStatus.Unknown; }
        finally { checkingBluetooth = false; }

        if (CanShowBluetoothStatus()) ShowBluetoothStatus();
    }

    private static async Task<BluetoothRemoteStatus> QueryBluetoothStatus()
    {
        string selector = "(" + BluetoothLEDevice.GetDeviceSelectorFromPairingState(true) + ") OR (" +
            BluetoothDevice.GetDeviceSelectorFromPairingState(true) + ")";
        var devices = await DeviceInformation.FindAllAsync(selector, new[] { ConnectedProperty },
            DeviceInformationKind.AssociationEndpoint).AsTask();
        BluetoothRemoteStatus status = BluetoothRemoteStatus.Unknown;
        foreach (DeviceInformation device in devices)
        {
            if (string.IsNullOrEmpty(device.Name) || !device.Name.StartsWith("MTS_RCU_", StringComparison.OrdinalIgnoreCase)) continue;

            object connected;
            if (device.Properties.TryGetValue(ConnectedProperty, out connected) && true.Equals(connected))
            {
                return BluetoothRemoteStatus.Connected;
            }

            status = BluetoothRemoteStatus.Paired;
        }

        return status;
    }

    private void ShowBluetoothStatus()
    {
        switch (bluetoothStatus)
        {
            case BluetoothRemoteStatus.Connected:
                SetStatus("Пульт подключён по Bluetooth", "Нажми «Привязать пульт» для управления.", StatusTone.BluetoothConnected);
                break;
            case BluetoothRemoteStatus.Paired:
                SetStatus("Пульт сопряжён с Windows", "Нажми стрелку на пульте, затем выбери «Привязать пульт».", StatusTone.Idle);
                break;
            default:
                SetStatus("Пульт не привязан к приложению", "Если он подключён по Bluetooth, нажми «Привязать пульт».", StatusTone.Idle);
                break;
        }
    }
}
