using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using KrakenMp3.Core;

namespace KrakenMp3.App;

/// <summary>
/// Winamp-style magnetic docking for the player's windows, with optional stack
/// locking, live vertical resize reflow, atomic multi-window moves, and Z-order
/// synchronization.
///
/// * Any window dragged within 12 DIPs of another window's edge or the screen's
///   work area snaps to it. Group moves also snap the whole stack's bounding box
///   to the screen work area.
/// * When <see cref="Locked"/> is true, dragging any docked panel moves the
///   whole docked group together (Shift+drag overrides to detach/move alone).
/// * When <see cref="Locked"/> is false, dragging the main player moves the
///   whole docked group, while dragging a docked child panel resists accidental
///   micro-drags (12 DIPs breakaway) before peeling off cleanly.
/// * Resizing a panel's bottom edge shifts docked panels stacked underneath it
///   in lockstep so they never separate or overlap.
///
/// Runs on the native move loop (WM_MOVING / WM_SIZING) in physical pixels;
/// the geometry lives in <see cref="DockGeometry"/> (unit tested).
/// </summary>
public sealed class DockManager
{
    private const double SnapDip = 12;
    private const double BreakawayDip = 12;
    private readonly Window _leader;
    private readonly List<Window> _windows = [];

    private readonly List<(IntPtr Hwnd, int Dx, int Dy, int Width, int Height)> _followers = [];
    private readonly List<(IntPtr Hwnd, int Left, int DyFromBottom)> _resizeBelow = [];
    private bool _groupDrag;
    private bool _breakawayActive;
    private PxRect _dragStart;

    /// <summary>When true, dragging any docked panel moves the whole stack together.</summary>
    public bool Locked { get; set; } = true;

    /// <summary>Raised after any interactive move or resize completes.</summary>
    public event Action? LayoutChanged;

    public DockManager(Window leader)
    {
        _leader = leader;
        Register(leader);
    }

    /// <summary>Adds a window to docking; it drops out again when it closes.</summary>
    public void Register(Window w)
    {
        if (_windows.Contains(w)) return;
        _windows.Add(w);
        void Hook() => ((HwndSource)PresentationSource.FromVisual(w)!).AddHook(
            (IntPtr hwnd, int msg, IntPtr wp, IntPtr lp, ref bool handled) => WndProc(w, hwnd, msg, lp));
        if (PresentationSource.FromVisual(w) != null) Hook();
        else w.SourceInitialized += (_, _) => Hook();
        if (w == _leader || w.Owner == _leader)
            w.Activated += (_, _) => RaiseUnownedFollowers(w);
        w.Closed += (_, _) => _windows.Remove(w);
    }

    /// <summary>Windows currently docked to the leader (directly or chained).</summary>
    public IReadOnlyList<Window> GroupOfLeader()
    {
        var all = VisibleRects();
        int li = all.FindIndex(x => x.W == _leader);
        if (li < 0) return [];
        return DockGeometry.Connected(all.Select(x => x.R).ToList(), li).Where(i => i != li).Select(i => all[i].W).ToList();
    }

    public bool IsDockedToLeader(Window w) => GroupOfLeader().Contains(w);

    /// <summary>Union of the given windows' screen rectangles (pixels), or null.</summary>
    public PxRect? Bounds(IEnumerable<Window> windows)
    {
        var set = windows.ToHashSet();
        var rects = VisibleRects().Where(x => set.Contains(x.W)).Select(x => x.R).ToList();
        if (rects.Count == 0) return null;
        return new PxRect(rects.Min(r => r.Left), rects.Min(r => r.Top), rects.Max(r => r.Right), rects.Max(r => r.Bottom));
    }

    /// <summary>Applies <paramref name="topmost"/> to the leader and all currently
    /// docked windows so unowned docked panels (the visualizer) stay on the same z-band.</summary>
    public void SyncTopmost(bool topmost)
    {
        _leader.Topmost = topmost;
        foreach (var w in GroupOfLeader())
            if (w.Topmost != topmost) w.Topmost = topmost;
    }

    /// <summary>Keeps any attached, unowned window (the visualizer) just under
    /// the activated stack window when the player comes to the front.</summary>
    public void RaiseUnownedFollowers(Window? behind = null)
    {
        var anchor = behind ?? _leader;
        var anchorHwnd = new WindowInteropHelper(anchor).Handle;
        if (anchorHwnd == IntPtr.Zero) return;
        foreach (var w in GroupOfLeader())
        {
            if (w.Owner != null || w == anchor) continue;
            if (w.Topmost != _leader.Topmost) w.Topmost = _leader.Topmost;
            var h = new WindowInteropHelper(w).Handle;
            if (h != IntPtr.Zero)
                SetWindowPos(h, anchorHwnd, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
        }
    }

    /// <summary>
    /// Reflows the vertical column of stack panels directly below the leader in
    /// exact physical pixels (eliminating DPI rounding gaps and gaps left when a
    /// middle panel like EQ is hidden/shown).
    /// When <paramref name="forceAll"/> is false, detached panels and panels
    /// docked to the side of the player are left alone.
    /// When <paramref name="forceAll"/> is true, every visible panel in
    /// <paramref name="panels"/> snaps back into a flush column matching the
    /// leader's width.
    /// </summary>
    public void ReflowVerticalStack(IReadOnlyList<(Window Window, bool DockedInColumn)> panels, bool forceAll = false)
    {
        if (!_leader.IsVisible || _leader.WindowState != WindowState.Normal) return;
        var leaderHwnd = new WindowInteropHelper(_leader).Handle;
        if (leaderHwnd == IntPtr.Zero || !GetWindowRect(leaderHwnd, out var lrRaw)) return;
        var lr = lrRaw.ToPx();

        int anchorX = lr.Left;
        int targetW = lr.Width;
        int curY = lr.Bottom;

        var moves = new List<(IntPtr Hwnd, int X, int Y, int W, int H, bool Resize)>();
        foreach (var (w, docked) in panels)
        {
            if (!w.IsVisible || w.WindowState != WindowState.Normal) continue;
            var h = new WindowInteropHelper(w).Handle;
            if (h == IntPtr.Zero || !GetWindowRect(h, out var rRaw)) continue;
            var r = rRaw.ToPx();

            if (!forceAll)
            {
                if (!docked) continue;
                // Keep side-docked panels where the user placed them.
                if (DockGeometry.IsSidePlaced(lr, r)) continue;
            }

            bool resizeWidth = forceAll && w.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip;
            int wPx = resizeWidth ? targetW : r.Width;
            int hPx = r.Height;
            if (r.Left != anchorX || r.Top != curY || (resizeWidth && r.Width != targetW))
                moves.Add((h, anchorX, curY, wPx, hPx, resizeWidth));
            curY += hPx;
        }

        ApplyMoves(moves);
    }

    // ================================================================ hooks

    private const int WM_SIZING = 0x0214, WM_MOVING = 0x0216, WM_ENTERSIZEMOVE = 0x0231, WM_EXITSIZEMOVE = 0x0232;

    private IntPtr WndProc(Window w, IntPtr hwnd, int msg, IntPtr lp)
    {
        switch (msg)
        {
            case WM_ENTERSIZEMOVE:
                BeginSizeMove(w);
                break;
            case WM_MOVING:
                OnMoving(w, lp);
                break;
            case WM_SIZING:
                OnSizing(w, hwnd, lp);
                break;
            case WM_EXITSIZEMOVE:
                _followers.Clear();
                _resizeBelow.Clear();
                _groupDrag = false;
                _breakawayActive = false;
                LayoutChanged?.Invoke();
                break;
        }
        return IntPtr.Zero;
    }

    private void BeginSizeMove(Window w)
    {
        _followers.Clear();
        _resizeBelow.Clear();
        _groupDrag = false;
        _breakawayActive = false;

        var all = VisibleRects();
        int wi = all.FindIndex(x => x.W == w);
        if (wi < 0) return;
        var wr = all[wi].R;
        _dragStart = wr;

        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        var rects = all.Select(x => x.R).ToList();
        int li = all.FindIndex(x => x.W == _leader);
        var leaderGroup = li >= 0 ? DockGeometry.Connected(rects, li) : [];
        bool inGroup = leaderGroup.Contains(wi);

        if ((w == _leader && !shift) || (w != _leader && Locked && !shift && inGroup))
        {
            _groupDrag = true;
            foreach (int i in leaderGroup)
            {
                if (i == wi) continue;
                var r = all[i].R;
                _followers.Add((all[i].Hwnd, r.Left - wr.Left, r.Top - wr.Top, r.Width, r.Height));
            }
        }
        else if (w != _leader && !shift && inGroup)
        {
            _breakawayActive = true;
        }

        // Track panels stacked directly below this window so resizing the bottom edge pushes/pulls them flush.
        foreach (int i in DockGeometry.BelowChain(rects, wi))
        {
            if (all[i].W == _leader) continue;
            _resizeBelow.Add((all[i].Hwnd, all[i].R.Left, all[i].R.Top - wr.Bottom));
        }
    }

    private void OnMoving(Window w, IntPtr lp)
    {
        var r = Marshal.PtrToStructure<RECT>(lp).ToPx();

        if (_breakawayActive)
        {
            int breakPx = ScaleDip(w, BreakawayDip);
            if (Math.Abs(r.Left - _dragStart.Left) < breakPx && Math.Abs(r.Top - _dragStart.Top) < breakPx)
            {
                if (r != _dragStart) Marshal.StructureToPtr(RECT.From(_dragStart), lp, false);
                return;
            }
            _breakawayActive = false;
        }

        var others = VisibleRects()
            .Where(x => x.W != w && !_followers.Any(f => f.Hwnd == x.Hwnd))
            .Select(x => x.R);
        int snap = ScaleDip(w, SnapDip);

        PxRect snapped;
        if (_groupDrag && _followers.Count > 0)
        {
            int minL = r.Left, minT = r.Top, maxR = r.Right, maxB = r.Bottom;
            foreach (var f in _followers)
            {
                int fl = r.Left + f.Dx, ft = r.Top + f.Dy;
                if (fl < minL) minL = fl;
                if (ft < minT) minT = ft;
                if (fl + f.Width > maxR) maxR = fl + f.Width;
                if (ft + f.Height > maxB) maxB = ft + f.Height;
            }
            var groupBounds = new PxRect(minL, minT, maxR, maxB);
            snapped = DockGeometry.SnapGroupMove(r, groupBounds, others, WorkAreaFor(r), snap);
        }
        else
        {
            snapped = DockGeometry.SnapMove(r, others, WorkAreaFor(r), snap);
        }

        if (snapped != r) Marshal.StructureToPtr(RECT.From(snapped), lp, false);
        if (_groupDrag && _followers.Count > 0) MoveFollowers(snapped);
    }

    private void OnSizing(Window w, IntPtr hwnd, IntPtr lp)
    {
        var r = Marshal.PtrToStructure<RECT>(lp).ToPx();
        GetWindowRect(hwnd, out var beforeRaw);
        var before = beforeRaw.ToPx();
        bool bottomMoved = r.Bottom != before.Bottom;

        var others = VisibleRects()
            .Where(x => x.W != w && !(bottomMoved && _resizeBelow.Any(b => b.Hwnd == x.Hwnd)))
            .Select(x => x.R);
        var snapped = DockGeometry.SnapResize(before, r, others, WorkAreaFor(r), ScaleDip(w, SnapDip));
        if (snapped != r) Marshal.StructureToPtr(RECT.From(snapped), lp, false);

        if (bottomMoved && _resizeBelow.Count > 0)
        {
            var moves = new List<(IntPtr Hwnd, int X, int Y, int W, int H, bool Resize)>(_resizeBelow.Count);
            foreach (var (fh, left, dyFromBottom) in _resizeBelow)
                moves.Add((fh, left, snapped.Bottom + dyFromBottom, 0, 0, false));
            ApplyMoves(moves);
        }
    }

    private void MoveFollowers(PxRect anchor)
    {
        var moves = new List<(IntPtr Hwnd, int X, int Y, int W, int H, bool Resize)>(_followers.Count);
        foreach (var f in _followers)
            moves.Add((f.Hwnd, anchor.Left + f.Dx, anchor.Top + f.Dy, 0, 0, false));
        ApplyMoves(moves);
    }

    /// <summary>Moves multiple windows in a single DWM frame so docked panels move as one.</summary>
    private static void ApplyMoves(IReadOnlyList<(IntPtr Hwnd, int X, int Y, int W, int H, bool Resize)> moves)
    {
        if (moves.Count == 0) return;
        IntPtr hdwp = BeginDeferWindowPos(moves.Count);
        if (hdwp != IntPtr.Zero)
        {
            foreach (var m in moves)
            {
                uint flags = SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER | (m.Resize ? 0u : SWP_NOSIZE);
                hdwp = DeferWindowPos(hdwp, m.Hwnd, IntPtr.Zero, m.X, m.Y, m.W, m.H, flags);
                if (hdwp == IntPtr.Zero) break;
            }
            if (hdwp != IntPtr.Zero && EndDeferWindowPos(hdwp)) return;
        }
        foreach (var m in moves)
        {
            uint flags = SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER | (m.Resize ? 0u : SWP_NOSIZE);
            SetWindowPos(m.Hwnd, IntPtr.Zero, m.X, m.Y, m.W, m.H, flags);
        }
    }

    // ========================================================== geometry

    private static int ScaleDip(Window w, double dip) =>
        (int)Math.Round(dip * (PresentationSource.FromVisual(w)?.CompositionTarget?.TransformToDevice.M11 ?? 1));

    private List<(Window W, IntPtr Hwnd, PxRect R)> VisibleRects()
    {
        var list = new List<(Window, IntPtr, PxRect)>();
        foreach (var w in _windows)
        {
            if (!w.IsVisible || w.WindowState != WindowState.Normal) continue;
            var h = new WindowInteropHelper(w).Handle;
            if (h != IntPtr.Zero && GetWindowRect(h, out var r)) list.Add((w, h, r.ToPx()));
        }
        return list;
    }

    private static PxRect WorkAreaFor(PxRect p)
    {
        var r = RECT.From(p);
        var mon = MonitorFromRect(ref r, 2 /* MONITOR_DEFAULTTONEAREST */);
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        return GetMonitorInfo(mon, ref mi) ? mi.rcWork.ToPx() : p;
    }

    // ============================================================ native

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
        public readonly PxRect ToPx() => new(Left, Top, Right, Bottom);
        public static RECT From(PxRect p) => new() { Left = p.Left, Top = p.Top, Right = p.Right, Bottom = p.Bottom };
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

    private const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_NOOWNERZORDER = 0x200;

    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr BeginDeferWindowPos(int nNumWindows);
    [DllImport("user32.dll")] private static extern IntPtr DeferWindowPos(IntPtr hWinPosInfo, IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);
    [DllImport("user32.dll")] private static extern bool EndDeferWindowPos(IntPtr hWinPosInfo);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromRect(ref RECT r, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO mi);
}
