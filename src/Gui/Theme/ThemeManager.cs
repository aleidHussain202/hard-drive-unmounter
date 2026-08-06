using System.Windows;
using System.Windows.Interop;
using HardDriveUnmounter.Gui.Interop;
using Microsoft.Win32;

namespace HardDriveUnmounter.Gui.Theme;

public enum AppTheme { Light, Dark }

/// <summary>
/// Keeps the app in sync with the Windows app theme (dark/light): detects it from the registry,
/// swaps the merged theme dictionary live, and sets the native immersive-dark title bar.
/// </summary>
public static class ThemeManager
{
    private static Window? _window;
    private static ResourceDictionary? _currentTheme;

    public static AppTheme Current { get; private set; } = AppTheme.Light;

    public static void Initialize(Window window)
    {
        _window = window;
        window.SourceInitialized += (_, _) => ApplyToWindow(window);
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        Apply();
    }

    public static void Shutdown()
    {
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
    }

    private static void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        // Fires on a system thread when the app-theme toggle changes; marshal back to the UI thread.
        if (Application.Current?.Dispatcher is { } dispatcher)
            dispatcher.BeginInvoke(Apply);
    }

    public static void Apply()
    {
        AppTheme theme = DetectSystemTheme();
        Current = theme;

        var app = Application.Current;
        if (app is null) return;

        var uri = new Uri(
            $"/HardDriveUnmounter;component/Theme/{(theme == AppTheme.Dark ? "Dark" : "Light")}.xaml",
            UriKind.Relative);
        var dictionary = (ResourceDictionary)Application.LoadComponent(uri);

        var merged = app.Resources.MergedDictionaries;
        if (_currentTheme is not null)
            merged.Remove(_currentTheme);
        merged.Insert(0, dictionary);
        _currentTheme = dictionary;

        if (_window is not null)
            ApplyToWindow(_window);
    }

    private static void ApplyToWindow(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle != IntPtr.Zero)
            Dwm.SetImmersiveDarkMode(handle, Current == AppTheme.Dark);
    }

    private static AppTheme DetectSystemTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int value)
                return value == 0 ? AppTheme.Dark : AppTheme.Light;
        }
        catch
        {
            // Fall through to the light default.
        }
        return AppTheme.Light;
    }
}
