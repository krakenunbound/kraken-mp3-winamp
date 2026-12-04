using System.Runtime.InteropServices;
using Windows.Media;
using Windows.Storage.Streams;
using WinRT;

namespace KrakenMp3.App;

/// <summary>
/// Integrates Kraken MP3 with Windows System Media Transport Controls (SMTC):
/// * Hardware Play/Pause, Next, Previous, and Stop media keys work globally
///   even when Kraken MP3 is minimised or another app/game has focus.
/// * Displays the current track title, artist, album, and cover art right in
///   the Windows volume flyout / media overlay and lock screen.
/// </summary>
public sealed class MediaControls : IDisposable
{
    private readonly SystemMediaTransportControls? _smtc;
    private InMemoryRandomAccessStream? _thumbStream;

    public event Action? PlayRequested;
    public event Action? PauseRequested;
    public event Action? StopRequested;
    public event Action? NextRequested;
    public event Action? PreviousRequested;

    public MediaControls(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        try
        {
            _smtc = GetForWindow(hwnd);
            if (_smtc == null) return;
            _smtc.IsEnabled = true;
            _smtc.IsPlayEnabled = true;
            _smtc.IsPauseEnabled = true;
            _smtc.IsStopEnabled = true;
            _smtc.IsNextEnabled = true;
            _smtc.IsPreviousEnabled = true;
            _smtc.PlaybackStatus = MediaPlaybackStatus.Stopped;
            _smtc.ButtonPressed += OnButtonPressed;
        }
        catch (Exception)
        {
            _smtc = null;
        }
    }

    private void OnButtonPressed(SystemMediaTransportControls sender, SystemMediaTransportControlsButtonPressedEventArgs args)
    {
        switch (args.Button)
        {
            case SystemMediaTransportControlsButton.Play: PlayRequested?.Invoke(); break;
            case SystemMediaTransportControlsButton.Pause: PauseRequested?.Invoke(); break;
            case SystemMediaTransportControlsButton.Stop: StopRequested?.Invoke(); break;
            case SystemMediaTransportControlsButton.Next: NextRequested?.Invoke(); break;
            case SystemMediaTransportControlsButton.Previous: PreviousRequested?.Invoke(); break;
        }
    }

    public void SetPlaybackState(bool playing, bool paused)
    {
        if (_smtc == null) return;
        try
        {
            _smtc.PlaybackStatus = playing ? MediaPlaybackStatus.Playing
                : paused ? MediaPlaybackStatus.Paused
                : MediaPlaybackStatus.Stopped;
        }
        catch (Exception) { }
    }

    public void UpdateMetadata(string title, string artist, string album, byte[]? artBytes)
    {
        if (_smtc == null) return;
        try
        {
            var u = _smtc.DisplayUpdater;
            u.Type = MediaPlaybackType.Music;
            u.MusicProperties.Title = string.IsNullOrWhiteSpace(title) ? "Kraken MP3" : title;
            u.MusicProperties.Artist = artist ?? "";
            u.MusicProperties.AlbumTitle = album ?? "";

            _thumbStream?.Dispose();
            _thumbStream = null;

            if (artBytes is { Length: > 0 })
            {
                var mem = new InMemoryRandomAccessStream();
                using (var writer = new DataWriter(mem.GetOutputStreamAt(0)))
                {
                    writer.WriteBytes(artBytes);
                    writer.StoreAsync().AsTask().GetAwaiter().GetResult();
                    writer.DetachStream();
                }
                mem.Seek(0);
                _thumbStream = mem;
                u.Thumbnail = RandomAccessStreamReference.CreateFromStream(mem);
            }
            else
            {
                u.Thumbnail = null;
            }
            u.Update();
        }
        catch (Exception) { }
    }

    public void Dispose()
    {
        if (_smtc != null)
        {
            try
            {
                _smtc.ButtonPressed -= OnButtonPressed;
                _smtc.IsEnabled = false;
            }
            catch (Exception) { }
        }
        _thumbStream?.Dispose();
        _thumbStream = null;
    }

    // --------------------------------------------------------- WinRT interop

    private static readonly Guid IidInterop = new("DDB0472D-C911-4A1F-86D9-DC3D71A95F5A");
    private static readonly Guid IidSmtc = new("99FA3FF4-1742-42A6-902E-087D41F965EC");

    private static SystemMediaTransportControls? GetForWindow(IntPtr hwnd)
    {
        const string classId = "Windows.Media.SystemMediaTransportControls";
        int hr = WindowsCreateString(classId, classId.Length, out IntPtr hString);
        if (hr < 0) return null;
        try
        {
            Guid iidInterop = IidInterop;
            hr = RoGetActivationFactory(hString, ref iidInterop, out IntPtr factoryPtr);
            if (hr < 0 || factoryPtr == IntPtr.Zero) return null;
            try
            {
                var interop = (ISystemMediaTransportControlsInterop)Marshal.GetObjectForIUnknown(factoryPtr);
                Guid iidSmtc = IidSmtc;
                hr = interop.GetForWindow(hwnd, ref iidSmtc, out IntPtr smtcPtr);
                if (hr < 0 || smtcPtr == IntPtr.Zero) return null;
                try
                {
                    return MarshalInspectable<SystemMediaTransportControls>.FromAbi(smtcPtr);
                }
                finally
                {
                    Marshal.Release(smtcPtr);
                }
            }
            finally
            {
                Marshal.Release(factoryPtr);
            }
        }
        finally
        {
            WindowsDeleteString(hString);
        }
    }

    [ComImport]
    [Guid("DDB0472D-C911-4A1F-86D9-DC3D71A95F5A")]
    [InterfaceType(ComInterfaceType.InterfaceIsIInspectable)]
    private interface ISystemMediaTransportControlsInterop
    {
        [PreserveSig]
        int GetForWindow(IntPtr appWindow, [In] ref Guid riid, out IntPtr mediaTransportControl);
    }

    [DllImport("api-ms-win-core-winrt-string-l1-1-0.dll", CharSet = CharSet.Unicode)]
    private static extern int WindowsCreateString(string sourceString, int length, out IntPtr hstring);

    [DllImport("api-ms-win-core-winrt-string-l1-1-0.dll")]
    private static extern int WindowsDeleteString(IntPtr hstring);

    [DllImport("api-ms-win-core-winrt-l1-1-0.dll")]
    private static extern int RoGetActivationFactory(IntPtr activatableClassId, ref Guid iid, out IntPtr factory);
}
