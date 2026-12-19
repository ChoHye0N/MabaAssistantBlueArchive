// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using H.NotifyIcon;
using H.NotifyIcon.Core;
using Maba.Gui.ViewModels;

namespace Maba.Gui.Views;

public partial class MainWindow : Wpf.Ui.Controls.FluentWindow
{
    public MainWindow()
    {
        InitializeComponent();
        FocusRing.Attach(this);
        DataContextChanged += (_, _) =>
        {
            if (DataContext is not MainViewModel vm) return;
            vm.RunNotice += (title, text, failed) => TrayIcon?.ShowNotification(title, text, NoticeIcon(failed));
            vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(MainViewModel.IsRunning) or nameof(MainViewModel.StopHotkey)) UpdateStopHotkey();
                if (e.PropertyName is nameof(MainViewModel.NotifyOnFinish)) UpdateTrayIcon();
            };
            UpdateTrayIcon();
        };
        SourceInitialized += (_, _) =>
        {
            _source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
            _source?.AddHook(OnWindowMessage);
            UpdateStopHotkey();
            if (TrayIcon is { } icon) Tray(() => icon.ForceCreate(enablesEfficiencyMode: false));
        };
        Closed += (_, _) =>
        {
            ReleaseStopHotkey();
            // Or the icon stays in the tray until the pointer passes over it.
            TrayIcon?.Dispose();
            TrayIcon = null;
        };
    }

    // The tray icon carries the notification at the end of a run. It exists only while that setting is
    // on, so that the program has no entry in the tray otherwise, and goes into the tray once the window
    // is there.
    internal TaskbarIcon? TrayIcon { get; private set; }

    private void UpdateTrayIcon()
    {
        var wanted = DataContext is MainViewModel { NotifyOnFinish: true };
        if (wanted == (TrayIcon != null)) return;
        if (!wanted)
        {
            TrayIcon?.Dispose();
            TrayIcon = null;
            return;
        }
        var assembly = typeof(MainWindow).Assembly.GetName().Name;
        TrayIcon = new TaskbarIcon
        {
            ToolTipText = "MABA",
            IconSource = BitmapFrame.Create(new Uri($"pack://application:,,,/{assembly};component/Resources/app.ico", UriKind.Absolute)),
        };
        TrayIcon.TrayMouseDoubleClick += OnTrayDoubleClick;
        // Without the efficiency mode the library offers for programs that live in the tray only.
        var made = TrayIcon;
        if (_source != null) Tray(() => made.ForceCreate(enablesEfficiencyMode: false));
    }

    // The shell can refuse a tray call (it is restarting, or does not answer), and the library reports
    // that by throwing. The window does without the icon then; false says so.
    internal static bool Tray(Action call)
    {
        try
        {
            call();
            return true;
        }
        catch (Exception x) when (x is InvalidOperationException or ObjectDisposedException)
        {
            return false;
        }
    }

    // The mark beside the notification at the end of a run.
    internal static NotificationIcon NoticeIcon(bool failed) => failed ? NotificationIcon.Warning : NotificationIcon.Info;

    private void OnTrayDoubleClick(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    // Stop key: Ctrl+Alt+S from any window while a run is going. A run moves the real mouse and
    // keeps the game in front, so the stop button is hard to reach. The key is held only during a
    // run, so the combination stays free for other programs the rest of the time.
    private const int StopHotkeyId = 0x4D42;
    private const int WmHotkey = 0x0312;
    private const uint ModAlt = 0x0001, ModControl = 0x0002, ModNoRepeat = 0x4000;
    private const uint KeyS = 0x53;
    private HwndSource? _source;
    private bool _stopHotkeyHeld;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private void UpdateStopHotkey()
    {
        if (_source is null || DataContext is not MainViewModel vm) return;
        var wanted = vm.IsRunning && vm.StopHotkey;
        if (wanted == _stopHotkeyHeld) return;
        if (!wanted)
        {
            ReleaseStopHotkey();
            return;
        }
        _stopHotkeyHeld = RegisterHotKey(_source.Handle, StopHotkeyId, ModControl | ModAlt | ModNoRepeat, KeyS);
        if (!_stopHotkeyHeld) vm.NoteStopHotkeyUnavailable();
    }

    private void ReleaseStopHotkey()
    {
        if (_stopHotkeyHeld && _source is not null) UnregisterHotKey(_source.Handle, StopHotkeyId);
        _stopHotkeyHeld = false;
    }

    private IntPtr OnWindowMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && wParam.ToInt32() == StopHotkeyId)
        {
            (DataContext as MainViewModel)?.StopByHotkey();
            handled = true;
        }
        return IntPtr.Zero;
    }
}
