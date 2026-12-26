using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using System.Globalization;
using System.Windows.Automation;
using Microsoft.Win32;
using BearsAdaClock.Properties;

#nullable enable
namespace BearsAdaClock
{
    public partial class MainWindow : Window
    {
        private DispatcherTimer timer = default!;
        private SettingsWindow? settingsWindow;
        private bool _firstUpdateLogged = false;
        public double DigitSize { get; set; } = 56;
        public double DateSize { get; set; } = 32;
        public double DayOfWeekSize { get; set; } = 32;
        public Brush DigitColor { get; set; } = Brushes.Black;
        public Brush DateColor { get; set; } = Brushes.Black;
        public Brush DayOfWeekColor { get; set; } = Brushes.Black;
        public string DateFormat { get; set; } = "yyyy MMM dd";
        public string DayOfWeekFormat { get; set; } = "dddd";
        public string DisplayMode { get; set; } = "Both";
        public bool ShowSeconds { get; set; } = false;

        public MainWindow()
        {
            Logger.Info("MainWindow constructor - begin");
            InitializeComponent();
            LoadSettings();
            Logger.Info($"Settings loaded: DigitSize={DigitSize}, DateSize={DateSize}, DateFormat='{DateFormat}', DisplayMode='{DisplayMode}', ShowSeconds={ShowSeconds}");
            InitializeTimer();
            UpdateDisplay();
            this.Loaded += MainWindow_Loaded;
            this.ContentRendered += (s, e) => Logger.Info($"MainWindow ContentRendered - Bounds L={this.Left:F0} T={this.Top:F0} W={this.ActualWidth:F0} H={this.ActualHeight:F0}, Visible={this.IsVisible}");
            InitializeStartupSetting();
            bool launchedByWindowsStartup = Array.IndexOf(Environment.GetCommandLineArgs(), "--autostart") >= 0;
            Logger.Info($"MainWindow constructor - end (launchedByWindowsStartup={launchedByWindowsStartup})");
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            Logger.Info("MainWindow Loaded event");
            PositionWindow();
        }

        private void LoadSettings()
        {
            try
            {
                DigitSize = Settings.Default.DigitSize;
                DateSize = Settings.Default.DateSize;
                DayOfWeekSize = Settings.Default.DayOfWeekSize;
                DigitColor = GetBrushFromName(Settings.Default.DigitColor);
                DateColor = GetBrushFromName(Settings.Default.DateColor);
                DayOfWeekColor = GetBrushFromName(Settings.Default.DayOfWeekColor);
                DateFormat = Settings.Default.DateFormat;
                DayOfWeekFormat = Settings.Default.DayOfWeekFormat;
                DisplayMode = Settings.Default.DisplayMode;
                ShowSeconds = Settings.Default.ShowSeconds;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to load settings: {ex.Message}", "Settings Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        public void SaveSettings()
        {
            try
            {
                SavePosition();
                Settings.Default.DigitSize = DigitSize;
                Settings.Default.DateSize = DateSize;
                Settings.Default.DayOfWeekSize = DayOfWeekSize;
                Settings.Default.DigitColor = GetColorName(DigitColor);
                Settings.Default.DateColor = GetColorName(DateColor);
                Settings.Default.DayOfWeekColor = GetColorName(DayOfWeekColor);
                Settings.Default.DateFormat = DateFormat;
                Settings.Default.DayOfWeekFormat = DayOfWeekFormat;
                Settings.Default.DisplayMode = DisplayMode;
                Settings.Default.ShowSeconds = ShowSeconds;
                Settings.Default.Save();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to save settings: {ex.Message}", "Settings Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private Brush GetBrushFromName(string colorName)
        {
            switch (colorName)
            {
                case "Black": return Brushes.Black;
                case "White": return Brushes.White;
                case "Red": return Brushes.Red;
                case "Blue": return Brushes.Blue;
                case "Green": return Brushes.Green;
                case "Yellow": return Brushes.Yellow;
                case "Orange": return Brushes.Orange;
                case "Purple": return Brushes.Purple;
                case "Gray": return Brushes.Gray;
                default: return Brushes.Black;
            }
        }

        private string GetColorName(Brush brush)
        {
            if (brush == Brushes.Black) return "Black";
            if (brush == Brushes.White) return "White";
            if (brush == Brushes.Red) return "Red";
            if (brush == Brushes.Blue) return "Blue";
            if (brush == Brushes.Green) return "Green";
            if (brush == Brushes.Yellow) return "Yellow";
            if (brush == Brushes.Orange) return "Orange";
            if (brush == Brushes.Purple) return "Purple";
            if (brush == Brushes.Gray) return "Gray";
            return "Black";
        }

        private void InitializeTimer()
        {
            timer = new DispatcherTimer();
            timer.Interval = TimeSpan.FromSeconds(1);
            timer.Tick += Timer_Tick;
            timer.Start();
        }

        private void PositionWindow()
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                string savedMonitor = Settings.Default.WindowMonitor;
                var screen = string.IsNullOrEmpty(savedMonitor)
                    ? null
                    : System.Windows.Forms.Screen.AllScreens.FirstOrDefault(s => s.DeviceName == savedMonitor);
                Logger.Info($"PositionWindow - Stored monitor='{savedMonitor}' offset=({Settings.Default.WindowOffsetX},{Settings.Default.WindowOffsetY}) found={screen != null}");

                if (screen != null)
                {
                    var area = screen.WorkingArea;
                    int x = Math.Clamp(area.Left + (int)Settings.Default.WindowOffsetX, area.Left, area.Right - 50);
                    int y = Math.Clamp(area.Top + (int)Settings.Default.WindowOffsetY, area.Top, area.Bottom - 50);
                    MoveWindowTo(hwnd, x, y);
                    Logger.Info($"PositionWindow - Using stored position on '{savedMonitor}' x={x} y={y}");
                    return;
                }

                MoveToDefaultPosition(hwnd);
                if (string.IsNullOrEmpty(savedMonitor))
                    SaveSettings();
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "PositionWindow failed - centering window");
                this.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }
        }

        private void MoveToDefaultPosition(IntPtr hwnd)
        {
            var area = System.Windows.Forms.Screen.PrimaryScreen!.WorkingArea;
            int width = TryGetWindowRect(out NativeRect rect) ? rect.Right - rect.Left : (int)this.ActualWidth;
            double scale = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
            int margin = (int)(64 * scale);
            MoveWindowTo(hwnd, area.Right - width - margin, area.Top + margin);
            Logger.Info($"PositionWindow - Using default position on primary monitor x={area.Right - width - margin} y={area.Top + margin}");
        }

        private void EnsureWindowOnScreen()
        {
            if (!TryGetWindowRect(out NativeRect rect)) return;
            var bounds = new System.Drawing.Rectangle(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
            bool onScreen = System.Windows.Forms.Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(bounds));
            if (!onScreen)
            {
                Logger.Info("EnsureWindowOnScreen - window is off all monitors; moving to default position");
                MoveToDefaultPosition(new WindowInteropHelper(this).Handle);
                SavePosition();
            }
        }

        private void SavePosition()
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero || !TryGetWindowRect(out NativeRect rect)) return;
            var screen = System.Windows.Forms.Screen.FromHandle(hwnd);
            Settings.Default.WindowMonitor = screen.DeviceName;
            Settings.Default.WindowOffsetX = rect.Left - screen.WorkingArea.Left;
            Settings.Default.WindowOffsetY = rect.Top - screen.WorkingArea.Top;
        }

        private bool TryGetWindowRect(out NativeRect rect)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            rect = default;
            return hwnd != IntPtr.Zero && GetWindowRect(hwnd, out rect);
        }

        private static void MoveWindowTo(IntPtr hwnd, int x, int y)
        {
            SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect lpRect);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;

        private void Timer_Tick(object? sender, EventArgs e)
        {
            UpdateDisplay();
        }

        private void UpdateDisplay()
        {
            var now = DateTime.Now;
            if (!_firstUpdateLogged)
            {
                Logger.Info($"UpdateDisplay (first) - ShowSeconds={ShowSeconds}, DisplayMode='{DisplayMode}', DigitSize={DigitSize}, DateSize={DateSize}");
                _firstUpdateLogged = true;
            }
            string timeFormat = ShowSeconds ? "HH:mm:ss" : "HH:mm";
            TimeDisplay.Text = now.ToString(timeFormat);
            TimeDisplay.FontSize = DigitSize;
            TimeDisplay.Foreground = DigitColor;
            DateDisplay.Text = FormatDate(now, DateFormat);
            DateDisplay.FontSize = DateSize;
            DateDisplay.Foreground = DateColor;
            DayOfWeekDisplay.Text = now.ToString(DayOfWeekFormat);
            DayOfWeekDisplay.FontSize = DayOfWeekSize;
            DayOfWeekDisplay.Foreground = DayOfWeekColor;
            UpdateDisplayMode();
            string timeAnnouncement = ShowSeconds ? now.ToString("h:mm:ss tt") : now.ToString("h:mm tt");
            if (DisplayMode != "DateOnly" && DisplayMode != "DayOnly")
                AutomationProperties.SetName(TimeDisplay, $"Current time is {timeAnnouncement}");
            if (DisplayMode != "TimeOnly" && DisplayMode != "DayOnly")
                AutomationProperties.SetName(DateDisplay, $"Current date is {FormatDate(now, DateFormat)}");
            if (DisplayMode != "TimeOnly" && DisplayMode != "DateOnly")
                AutomationProperties.SetName(DayOfWeekDisplay, $"Current day of week is {now.ToString("dddd")}");
        }

        private void UpdateDisplayMode()
        {
            ClockPanel.Children.Clear();
            string safeDisplayMode = DisplayMode;
            if (string.IsNullOrEmpty(safeDisplayMode) ||
                (safeDisplayMode != "Both" && safeDisplayMode != "DateAbove" &&
                 safeDisplayMode != "TimeOnly" && safeDisplayMode != "DateOnly" &&
                 safeDisplayMode != "DayOnly"))
            {
                safeDisplayMode = "Both";
                DisplayMode = "Both";
            }
            switch (safeDisplayMode)
            {
                case "Both":
                    ClockPanel.Children.Add(TimeDisplay);
                    ClockPanel.Children.Add(DayOfWeekDisplay);
                    ClockPanel.Children.Add(DateDisplay);
                    TimeDisplay.Visibility = Visibility.Visible;
                    DateDisplay.Visibility = Visibility.Visible;
                    DayOfWeekDisplay.Visibility = Visibility.Visible;
                    TimeDisplay.Margin = new Thickness(0, 0, 0, 0);
                    DayOfWeekDisplay.Margin = new Thickness(0, 3, 0, 0);
                    DateDisplay.Margin = new Thickness(0, 3, 0, 0);
                    break;
                case "DateAbove":
                    ClockPanel.Children.Add(DayOfWeekDisplay);
                    ClockPanel.Children.Add(DateDisplay);
                    ClockPanel.Children.Add(TimeDisplay);
                    TimeDisplay.Visibility = Visibility.Visible;
                    DateDisplay.Visibility = Visibility.Visible;
                    DayOfWeekDisplay.Visibility = Visibility.Visible;
                    DayOfWeekDisplay.Margin = new Thickness(0, 0, 0, 0);
                    DateDisplay.Margin = new Thickness(0, 3, 0, 0);
                    TimeDisplay.Margin = new Thickness(0, 3, 0, 0);
                    break;
                case "TimeOnly":
                    ClockPanel.Children.Add(TimeDisplay);
                    TimeDisplay.Visibility = Visibility.Visible;
                    DateDisplay.Visibility = Visibility.Collapsed;
                    DayOfWeekDisplay.Visibility = Visibility.Collapsed;
                    TimeDisplay.Margin = new Thickness(0, 0, 0, 0);
                    break;
                case "DateOnly":
                    ClockPanel.Children.Add(DateDisplay);
                    TimeDisplay.Visibility = Visibility.Collapsed;
                    DateDisplay.Visibility = Visibility.Visible;
                    DayOfWeekDisplay.Visibility = Visibility.Collapsed;
                    DateDisplay.Margin = new Thickness(0, 0, 0, 0);
                    break;
                case "DayOnly":
                    ClockPanel.Children.Add(DayOfWeekDisplay);
                    TimeDisplay.Visibility = Visibility.Collapsed;
                    DateDisplay.Visibility = Visibility.Collapsed;
                    DayOfWeekDisplay.Visibility = Visibility.Visible;
                    DayOfWeekDisplay.Margin = new Thickness(0, 0, 0, 0);
                    break;
                default:
                    ClockPanel.Children.Add(TimeDisplay);
                    ClockPanel.Children.Add(DayOfWeekDisplay);
                    ClockPanel.Children.Add(DateDisplay);
                    TimeDisplay.Visibility = Visibility.Visible;
                    DateDisplay.Visibility = Visibility.Visible;
                    DayOfWeekDisplay.Visibility = Visibility.Visible;
                    TimeDisplay.Margin = new Thickness(0, 0, 0, 0);
                    DayOfWeekDisplay.Margin = new Thickness(0, 3, 0, 0);
                    DateDisplay.Margin = new Thickness(0, 3, 0, 0);
                    DisplayMode = "Both";
                    break;
            }
        }

        private string FormatDate(DateTime date, string format)
        {
            switch (format)
            {
                case "MMM dd, yyyy": return date.ToString("MMM dd, yyyy", CultureInfo.InvariantCulture);
                case "dd MMM yyyy": return date.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);
                case "yyyy MMM dd":
                default: return date.ToString("yyyy MMM dd", CultureInfo.InvariantCulture);
            }
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                this.DragMove();
                SaveSettings();
            }
        }

        private void Window_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            ClockContextMenu.IsOpen = true;
        }

        private void Grid_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            ClockContextMenu.IsOpen = true;
        }

        private void Settings_Click(object sender, RoutedEventArgs e)
        {
            if (settingsWindow == null || !settingsWindow.IsLoaded)
                settingsWindow = new SettingsWindow(this);
            settingsWindow.Show();
            settingsWindow.Activate();
            settingsWindow.Focus();
        }

        private void ShowSettingsFolder_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string n6rejPath = Path.Combine(appData, "N6REJ");
                string[] dirs = Directory.GetDirectories(n6rejPath, "*BearsAdaClock*");
                if (dirs.Length > 0)
                    System.Diagnostics.Process.Start("explorer.exe", dirs[0]);
                else
                    MessageBox.Show("No settings folder found in AppData.", "Show Settings Folder", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error opening settings folder: {ex.Message}", "Show Settings Folder", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ShowLogsFolder_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string logsDir = Logger.LogDirectoryPath; // resolved by Logger
                if (!Directory.Exists(logsDir))
                {
                    Directory.CreateDirectory(logsDir);
                }
                System.Diagnostics.Process.Start("explorer.exe", logsDir);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error opening logs folder: {ex.Message}", "Logs Folder", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Exit_Click(object sender, RoutedEventArgs e)
        {
            Logger.Info("Exit_Click - shutting down");
            SaveSettings();
            Application.Current.Shutdown();
        }

        private void ClockContextMenu_Opened(object sender, RoutedEventArgs e)
        {
            try
            {
                bool enabled = RegistryHelper.IsStartupEnabled();
                if (StartWithWindowsMenu != null)
                {
                    StartWithWindowsMenu.IsChecked = enabled;
                }
                Logger.Info($"Context menu opened - StartWithWindows checked={enabled}");
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "ClockContextMenu_Opened failed");
            }
        }

        private void StartWithWindowsMenu_Click(object sender, RoutedEventArgs e)
        {
            if (StartWithWindowsMenu == null) return;
            bool enable = StartWithWindowsMenu.IsChecked;
            try
            {
                RegistryHelper.SetStartup(enable);
                Settings.Default.StartWithWindows = enable;
                Settings.Default.Save();
                Logger.Info($"StartWithWindowsMenu_Click - set to {enable}");
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "StartWithWindowsMenu_Click failed");
                MessageBox.Show($"Failed to update startup setting: {ex.Message}", "Startup Setting Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                StartWithWindowsMenu.IsChecked = !enable; // revert
            }
        }

        public void ApplySettings()
        {
            UpdateDisplay();
            SaveSettings();
            this.Dispatcher.BeginInvoke(new Action(EnsureWindowOnScreen), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        protected override void OnClosed(EventArgs e)
        {
            Logger.Info("MainWindow.OnClosed - saving settings and exiting");
            SaveSettings();
            base.OnClosed(e);
        }

        #region Startup Management
        private void InitializeStartupSetting()
        {
            try
            {
                bool isFirstRun = IsFirstRun();
                Logger.Info($"InitializeStartupSetting - isFirstRun={isFirstRun}");
                if (isFirstRun)
                {
                    RegistryHelper.SetStartup(true);
                    Settings.Default.StartWithWindows = true;
                    Settings.Default.Save();
                    Logger.Info("InitializeStartupSetting - Enabled startup on first run.");
                    MarkAsRun();
                }
                else
                {
                    SynchronizeStartupSetting();
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "InitializeStartupSetting failed");
            }
        }
        private void SynchronizeStartupSetting()
        {
            try
            {
                bool settingsStartupEnabled = Settings.Default.StartWithWindows;
                bool registryStartupEnabled = RegistryHelper.IsStartupEnabled();
                Logger.Info($"SynchronizeStartupSetting - registry={registryStartupEnabled}, settings={settingsStartupEnabled}");

                if (settingsStartupEnabled)
                {
                    // HKCU\Run is the primary startup mechanism and is (re)registered
                    // automatically on every launch so startup always works, even if a
                    // previous entry was removed or points at a stale location.
                    RegistryHelper.SetStartup(true);
                    Logger.Info("SynchronizeStartupSetting - HKCU Run entry ensured.");
                }
                else if (registryStartupEnabled)
                {
                    RegistryHelper.SetStartup(false);
                    Logger.Info("SynchronizeStartupSetting - Removed startup entries to match disabled setting.");
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "SynchronizeStartupSetting failed");
            }
        }
        private bool IsStartupEnabledInRegistry()
        {
            return RegistryHelper.IsStartupEnabled();
        }
        private bool IsFirstRun()
        {
            try
            {
                using (RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\N6REJ\BearsAdaClock", false))
                {
                    return key?.GetValue("HasRun") == null;
                }
            }
            catch { return true; }
        }
        private void MarkAsRun()
        {
            try
            {
                using (RegistryKey? key = Registry.CurrentUser.CreateSubKey(@"SOFTWARE\N6REJ\BearsAdaClock"))
                {
                    key?.SetValue("HasRun", "true");
                }
            }
            catch { }
        }
        private string GetExecutablePath()
        {
            try
            {
                // Prefer the actual process main module path
                string? processPath = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName;
                if (!string.IsNullOrEmpty(processPath) && File.Exists(processPath) && processPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    return processPath;

                // Then try AppContext.BaseDirectory with known exe names
                string baseDir = AppContext.BaseDirectory;
                if (!string.IsNullOrEmpty(baseDir))
                {
                    string clockExePath = Path.Combine(baseDir, "BearsAdaClock.exe");
                    if (File.Exists(clockExePath)) return clockExePath;

                    string procName = (System.Diagnostics.Process.GetCurrentProcess().ProcessName ?? "BearsAdaClock").Trim();
                    if (!procName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) procName += ".exe";
                    string byProcName = Path.Combine(baseDir, procName);
                    if (File.Exists(byProcName)) return byProcName;
                }

                // Final fallback to base directory
                return baseDir ?? string.Empty;
            }
            catch { return AppContext.BaseDirectory; }
        }
        #endregion
    }
}
