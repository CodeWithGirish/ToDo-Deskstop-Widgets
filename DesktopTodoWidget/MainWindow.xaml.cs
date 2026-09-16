using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace DesktopTodoWidget
{
    public partial class MainWindow : Window
    {
        private ObservableCollection<TaskItem> Tasks = new();
        private string SavePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "DesktopTodoWidget",
            "tasks.json");
        private string PlacementPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "DesktopTodoWidget",
            "window.json");
        private bool _isLocked = false;
        private bool _suppressPlacementSave = false;
        private IntPtr _desktopParent = IntPtr.Zero;
        private WindowPlacement? _savedPlacement;
        private DispatcherTimer? _placementSaveTimer;

        public MainWindow()
        {
            LogDiagnostic("MainWindow Constructor Started");
            try
            {
                InitializeComponent();
                LogDiagnostic("InitializeComponent Done");

                this.Topmost = false; 
                
                this.MouseLeftButtonDown += (s, e) =>
                {
                    if (!_isLocked && (e.OriginalSource is Border || e.OriginalSource is Grid || e.OriginalSource is TextBlock))
                    {
                        this.DragMove();
                        CaptureAndSavePlacement();
                    }
                };

                this.StateChanged += MainWindow_StateChanged;
                this.LocationChanged += MainWindow_LocationChanged;
                this.Closing += MainWindow_Closing;

                RestoreWindowPlacement();
                TaskList.ItemsSource = Tasks;
                LoadTasks();
                LogDiagnostic("MainWindow Constructor Finished");
            }
            catch (Exception ex)
            {
                LogDiagnostic($"Error in constructor: {ex.Message}\n{ex.StackTrace}");
                MessageBox.Show($"Startup Error: {ex.Message}");
            }
        }

        private void MainWindow_StateChanged(object? sender, EventArgs e)
        {
            if (this.WindowState == WindowState.Minimized)
            {
                this.WindowState = WindowState.Normal;
            }
        }

        private void MainWindow_LocationChanged(object? sender, EventArgs e)
        {
            ScheduleSavePlacement();
        }

        private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            CaptureAndSavePlacement();
        }

        protected override async void OnSourceInitialized(EventArgs e)
        {
            LogDiagnostic("OnSourceInitialized Triggered");
            base.OnSourceInitialized(e);
            
            var hwnd = new WindowInteropHelper(this).Handle;
            LogDiagnostic($"My HWND: {hwnd}");

            // Hook into WndProc to block minimization more robustly
            HwndSource source = HwndSource.FromHwnd(hwnd);
            source.AddHook(WndProc);

            // Wait for the desktop shell (Progman/WorkerW) to be fully ready.
            // On Windows 11 startup this can take several seconds -- we poll instead
            // of using a fixed delay so we don't wait longer than necessary.
            LogDiagnostic("Waiting for desktop shell to be ready...");
            await WaitForDesktopShellAsync();

            MakeDesktopWidget();
        }

        private async System.Threading.Tasks.Task WaitForDesktopShellAsync()
        {
            const int maxWaitMs = 30000; // Wait up to 30 seconds
            const int pollMs = 500;      // Check every 500ms
            int elapsed = 0;

            while (elapsed < maxWaitMs)
            {
                IntPtr progman = WinAPI.FindWindow("Progman", null);
                if (progman != IntPtr.Zero)
                {
                    // Progman is ready; give WorkerW a moment to spawn too
                    await System.Threading.Tasks.Task.Delay(500);
                    LogDiagnostic($"Desktop shell ready after ~{elapsed}ms");
                    return;
                }
                await System.Threading.Tasks.Task.Delay(pollMs);
                elapsed += pollMs;
            }
            LogDiagnostic("Timed out waiting for desktop shell -- proceeding anyway");
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int WM_SYSCOMMAND = 0x0112;
            const int SC_MINIMIZE = 0xF020;
            const int WM_WINDOWPOSCHANGING = 0x0046;

            if (msg == WM_SYSCOMMAND && ((int)wParam & 0xFFF0) == SC_MINIMIZE)
            {
                handled = true;
            }

            // ROOT FIX: Prevent Windows/WPF from hiding our embedded window.
            // When the window is parented to the desktop (WorkerW/Progman), WPF
            // receives a WM_ACTIVATE(0) and tries to hide the window by setting
            // SWP_HIDEWINDOW in WINDOWPOS. We intercept and clear that flag here.
            if (msg == WM_WINDOWPOSCHANGING)
            {
                var wp = System.Runtime.InteropServices.Marshal.PtrToStructure<WINDOWPOS>(lParam);
                const uint SWP_HIDEWINDOW = 0x0080;
                if ((wp.flags & SWP_HIDEWINDOW) != 0)
                {
                    wp.flags &= ~SWP_HIDEWINDOW; // Remove the hide flag
                    System.Runtime.InteropServices.Marshal.StructureToPtr(wp, lParam, true);
                    LogDiagnostic("WM_WINDOWPOSCHANGING: Blocked SWP_HIDEWINDOW");
                }
            }

            return IntPtr.Zero;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct WINDOWPOS
        {
            public IntPtr hwnd;
            public IntPtr hwndInsertAfter;
            public int x;
            public int y;
            public int cx;
            public int cy;
            public uint flags;
        }

        private void LogDiagnostic(string message)
        {
            try
            {
                string logPath = Path.Combine(Path.GetTempPath(), "DesktopTodoWidget_DEBUG.log");
                File.AppendAllText(logPath, $"{DateTime.Now}: {message}{Environment.NewLine}");
            }
            catch { }
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Application.Current.Shutdown();
        }

        private void AddTask_Click(object sender, RoutedEventArgs e)
        {
            TaskInput.Visibility = Visibility.Visible;
            // Delay focus until after the layout pass so the TextBox is
            // fully rendered and can accept keyboard input.
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, new Action(() =>
            {
                TaskInput.Focus();
                System.Windows.Input.Keyboard.Focus(TaskInput);
            }));
        }

        private void LockToggle_Click(object sender, RoutedEventArgs e)
        {
            if (LockToggle == null || LockIcon == null) return;
            _isLocked = LockToggle.IsChecked == true;
            LockIcon.Text = _isLocked ? "🔒" : "🔓";
            CaptureAndSavePlacement();
        }

        private void TaskInput_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                if (!string.IsNullOrWhiteSpace(TaskInput.Text))
                {
                    Tasks.Insert(0, new TaskItem { Text = TaskInput.Text });
                    SaveTasks();
                }
                TaskInput.Text = "";
                TaskInput.Visibility = Visibility.Collapsed;
            }
            else if (e.Key == Key.Escape)
            {
                // Allow Escape to dismiss the input without adding a task
                TaskInput.Text = "";
                TaskInput.Visibility = Visibility.Collapsed;
            }
        }

        private void TaskInput_LostFocus(object sender, RoutedEventArgs e)
        {
            // Collapse the input if user clicks away without committing
            if (TaskInput.Visibility == Visibility.Visible)
            {
                TaskInput.Text = "";
                TaskInput.Visibility = Visibility.Collapsed;
            }
        }

        private void Checkbox_Changed(object sender, RoutedEventArgs e)
        {
            SaveTasks();
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as Button)?.DataContext is TaskItem item)
            {
                Tasks.Remove(item);
                SaveTasks();
            }
        }

        private void TaskList_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                var item = TaskList.SelectedItem;
                if (item != null)
                {
                    DragDrop.DoDragDrop(TaskList, item, DragDropEffects.Move);
                }
            }
        }

        private void TaskList_Drop(object sender, DragEventArgs e)
        {
            if (e.Data.GetData(typeof(TaskItem)) is TaskItem dropped)
            {
                var target = ((FrameworkElement)e.OriginalSource).DataContext as TaskItem;
                if (target == null || dropped == null) return;

                int oldIndex = Tasks.IndexOf(dropped);
                int newIndex = Tasks.IndexOf(target);

                Tasks.Move(oldIndex, newIndex);
                SaveTasks();
            }
        }

        private void LoadTasks()
        {
            try
            {
                string fullPath = SavePath;
                LogDiagnostic($"Loading tasks from: {fullPath}");

                if (File.Exists(fullPath))
                {
                    string json = File.ReadAllText(fullPath);
                    if (!string.IsNullOrWhiteSpace(json))
                    {
                        var data = JsonSerializer.Deserialize<ObservableCollection<TaskItem>>(json);
                        if (data != null)
                        {
                            Tasks = data;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LogDiagnostic($"LoadTasks Error: {ex.Message}");
                Tasks = new();
            }
            finally
            {
                TaskList.ItemsSource = Tasks;
            }
        }

        private void SaveTasks()
        {
            try
            {
                string fullPath = SavePath;
                Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
                File.WriteAllText(fullPath, JsonSerializer.Serialize(Tasks));
            }
            catch (Exception ex)
            {
                LogDiagnostic($"SaveTasks Error: {ex.Message}");
            }
        }

        private void MakeDesktopWidget()
        {
            try
            {
                var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                LogDiagnostic("MakeDesktopWidget Started");

                // Step 1: Send magic message to Progman to spawn WorkerW
                IntPtr progman = WinAPI.FindWindow("Progman", null);
                LogDiagnostic($"Progman HWND: {progman}");
                WinAPI.SendMessageTimeout(progman, 0x052C, IntPtr.Zero, IntPtr.Zero,
                    WinAPI.SendMessageTimeoutFlags.SMTO_NORMAL, 1000, out _);

                // Step 2: Find the WorkerW that sits BEHIND desktop icons
                IntPtr workerw = IntPtr.Zero;
                WinAPI.EnumWindows((tophandle, lParam) =>
                {
                    IntPtr shellView = WinAPI.FindWindowEx(tophandle, IntPtr.Zero, "SHELLDLL_DefView", null);
                    if (shellView != IntPtr.Zero)
                    {
                        // The WorkerW we want is the SIBLING that appears AFTER this one
                        workerw = WinAPI.FindWindowEx(IntPtr.Zero, tophandle, "WorkerW", null);
                        return false; // Stop enumeration
                    }
                    return true;
                }, IntPtr.Zero);

                LogDiagnostic($"WorkerW: {workerw}");

                // Step 3: Parent our window to WorkerW (or Progman as fallback)
                IntPtr targetParent = (workerw != IntPtr.Zero) ? workerw : progman;
                _desktopParent = targetParent;
                WinAPI.SetParent(hwnd, targetParent);
                LogDiagnostic($"SetParent to: {targetParent}");

                // Step 4: Set extended style to hide from Alt+Tab.
                // NOTE: We do NOT add WS_CHILD here. Adding WS_CHILD to a WPF window
                // that has been re-parented to the desktop (WorkerW) strips it of the
                // ability to receive keyboard focus, which breaks text input entirely.
                // WS_EX_TOOLWINDOW alone is sufficient to hide it from Alt+Tab.
                const int GWL_STYLE = -16;
                const int WS_POPUP  = unchecked((int)0x80000000);
                int style = WinAPI.GetWindowLong(hwnd, GWL_STYLE);
                // Ensure the window has WS_POPUP (not WS_CHILD) so focus still works
                WinAPI.SetWindowLong(hwnd, GWL_STYLE, (style & ~0x40000000) | WS_POPUP);

                int exStyle = WinAPI.GetWindowLong(hwnd, WinAPI.GWL_EXSTYLE);
                WinAPI.SetWindowLong(hwnd, WinAPI.GWL_EXSTYLE, exStyle | WinAPI.WS_EX_TOOLWINDOW);

                // Step 6: Position window and force it visible
                ApplyDesktopPosition(hwnd);

                // Step 7: ShowWindow ensures it's rendered after the parent change
                WinAPI.ShowWindow(hwnd, WinAPI.SW_SHOWNA);

                this.Topmost = false;
                LogDiagnostic("MakeDesktopWidget Finished Successfully");

                StartSafetyTimer();
            }
            catch (Exception ex)
            {
                LogDiagnostic($"MakeDesktopWidget Error: {ex.Message}\n{ex.StackTrace}");
            }
        }

        private void StartSafetyTimer()
        {
            var timer = new System.Windows.Threading.DispatcherTimer();
            timer.Interval = TimeSpan.FromSeconds(5);
            timer.Tick += (s, e) =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                bool isVisible = WinAPI.IsWindowVisible(hwnd);
                LogDiagnostic($"Safety Check: IsVisible={isVisible}, State={this.WindowState}, HWND={hwnd}");

                // Re-surface if something hid us
                if (!isVisible && hwnd != IntPtr.Zero)
                {
                    LogDiagnostic("Safety Timer: Window was hidden! Re-showing...");
                    WinAPI.ShowWindow(hwnd, WinAPI.SW_SHOWNA);
                    ApplyDesktopPosition(hwnd);
                }
            };
            timer.Start();
            LogDiagnostic("Safety Timer Started (5s interval)");
        }

        private void RestoreWindowPlacement()
        {
            try
            {
                if (File.Exists(PlacementPath))
                {
                    var placement = JsonSerializer.Deserialize<WindowPlacement>(File.ReadAllText(PlacementPath));
                    if (placement != null)
                    {
                        _suppressPlacementSave = true;
                        ApplyLockState(placement.IsLocked);

                        if (IsValidPlacement(placement) && IsOnVirtualScreen(placement.Left, placement.Top, this.ActualWidthOrFallback(), this.ActualHeightOrFallback()))
                        {
                            _savedPlacement = placement;
                            this.Left = placement.Left;
                            this.Top = placement.Top;
                            _suppressPlacementSave = false;
                            LogDiagnostic($"Restored window placement: {placement.Left},{placement.Top}, locked={placement.IsLocked}");
                            return;
                        }

                        LogDiagnostic($"Saved placement off-screen or invalid ({placement.Left},{placement.Top}); using default position");
                        _suppressPlacementSave = false;
                    }
                }
            }
            catch (Exception ex)
            {
                LogDiagnostic($"RestoreWindowPlacement Error: {ex.Message}");
                _suppressPlacementSave = false;
            }

            ApplyDefaultPlacement();
        }

        private void ApplyDefaultPlacement()
        {
            var pos = GetDefaultUpperRightPosition();
            _suppressPlacementSave = true;
            this.Left = pos.X;
            this.Top = pos.Y;
            _savedPlacement = new WindowPlacement
            {
                Left = pos.X,
                Top = pos.Y,
                IsLocked = _isLocked
            };
            _suppressPlacementSave = false;
            LogDiagnostic($"Applied default upper-right placement: {pos.X},{pos.Y}");
        }

        /// <summary>
        /// Upper-right of the primary work area (excludes the taskbar), with
        /// margins that scale with screen size so the inset looks similar
        /// across resolutions and DPI settings.
        /// </summary>
        private Point GetDefaultUpperRightPosition()
        {
            var workArea = SystemParameters.WorkArea;
            double width = ActualWidthOrFallback();
            double height = ActualHeightOrFallback();

            // ~2% horizontal / ~3% vertical inset, with a floor so it never
            // hugs the edge on small screens. On 1920x1080 this is ~38x32,
            // matching the screenshot's upper-right padding.
            double marginX = Math.Max(16, workArea.Width * 0.02);
            double marginY = Math.Max(16, workArea.Height * 0.03);

            double left = workArea.Right - width - marginX;
            double top = workArea.Top + marginY;

            left = Math.Max(workArea.Left, left);
            top = Math.Max(workArea.Top, Math.Min(top, workArea.Bottom - height));

            return new Point(left, top);
        }

        private double ActualWidthOrFallback()
        {
            if (!double.IsNaN(this.ActualWidth) && this.ActualWidth > 0)
                return this.ActualWidth;
            if (!double.IsNaN(this.Width) && this.Width > 0)
                return this.Width;
            return 400;
        }

        private double ActualHeightOrFallback()
        {
            if (!double.IsNaN(this.ActualHeight) && this.ActualHeight > 0)
                return this.ActualHeight;
            if (!double.IsNaN(this.Height) && this.Height > 0)
                return this.Height;
            return 600;
        }

        private void ScheduleSavePlacement()
        {
            if (_suppressPlacementSave)
                return;

            if (_placementSaveTimer == null)
            {
                _placementSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                _placementSaveTimer.Tick += PlacementSaveTimer_Tick;
            }

            _placementSaveTimer.Stop();
            _placementSaveTimer.Start();
        }

        private void PlacementSaveTimer_Tick(object? sender, EventArgs e)
        {
            _placementSaveTimer?.Stop();
            CaptureAndSavePlacement();
        }

        private void CaptureAndSavePlacement()
        {
            if (_suppressPlacementSave)
                return;

            try
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                double left;
                double top;

                if (hwnd != IntPtr.Zero && WinAPI.GetWindowRect(hwnd, out var rect))
                {
                    var dip = DevicePixelsToDip(rect.Left, rect.Top);
                    left = dip.X;
                    top = dip.Y;
                }
                else if (!double.IsNaN(this.Left) && !double.IsNaN(this.Top))
                {
                    left = this.Left;
                    top = this.Top;
                }
                else
                {
                    return;
                }

                _savedPlacement = new WindowPlacement
                {
                    Left = left,
                    Top = top,
                    IsLocked = _isLocked
                };
                Directory.CreateDirectory(Path.GetDirectoryName(PlacementPath)!);
                File.WriteAllText(PlacementPath, JsonSerializer.Serialize(_savedPlacement));
            }
            catch (Exception ex)
            {
                LogDiagnostic($"SaveWindowPlacement Error: {ex.Message}");
            }
        }

        private void ApplyDesktopPosition(IntPtr hwnd)
        {
            double dipLeft;
            double dipTop;

            if (_savedPlacement != null)
            {
                dipLeft = _savedPlacement.Left;
                dipTop = _savedPlacement.Top;
            }
            else if (!double.IsNaN(this.Left) && !double.IsNaN(this.Top))
            {
                dipLeft = this.Left;
                dipTop = this.Top;
            }
            else
            {
                var fallback = GetDefaultUpperRightPosition();
                dipLeft = fallback.X;
                dipTop = fallback.Y;
            }

            var devicePos = DipToDevicePixels(dipLeft, dipTop);
            var deviceSize = DipToDevicePixels(this.Width, this.Height);
            var pt = new WinAPI.POINT
            {
                X = (int)Math.Round(devicePos.X),
                Y = (int)Math.Round(devicePos.Y)
            };

            if (_desktopParent != IntPtr.Zero)
            {
                WinAPI.MapWindowPoints(IntPtr.Zero, _desktopParent, ref pt, 1);
            }

            _suppressPlacementSave = true;
            WinAPI.SetWindowPos(
                hwnd,
                WinAPI.HWND_TOP,
                pt.X,
                pt.Y,
                Math.Max(1, (int)Math.Round(deviceSize.X)),
                Math.Max(1, (int)Math.Round(deviceSize.Y)),
                WinAPI.SWP_NOACTIVATE | WinAPI.SWP_SHOWWINDOW);
            _suppressPlacementSave = false;
        }

        private Point DevicePixelsToDip(int x, int y)
        {
            var source = PresentationSource.FromVisual(this);
            if (source?.CompositionTarget != null)
            {
                return source.CompositionTarget.TransformFromDevice.Transform(new Point(x, y));
            }

            var dpi = VisualTreeHelper.GetDpi(this);
            return new Point(x / dpi.DpiScaleX, y / dpi.DpiScaleY);
        }

        private Point DipToDevicePixels(double x, double y)
        {
            var source = PresentationSource.FromVisual(this);
            if (source?.CompositionTarget != null)
            {
                return source.CompositionTarget.TransformToDevice.Transform(new Point(x, y));
            }

            var dpi = VisualTreeHelper.GetDpi(this);
            return new Point(x * dpi.DpiScaleX, y * dpi.DpiScaleY);
        }

        private static bool IsValidPlacement(WindowPlacement placement)
        {
            return !double.IsNaN(placement.Left)
                && !double.IsNaN(placement.Top)
                && !double.IsInfinity(placement.Left)
                && !double.IsInfinity(placement.Top);
        }

        private void ApplyLockState(bool locked)
        {
            _isLocked = locked;
            if (LockToggle != null && LockToggle.IsChecked != locked)
            {
                LockToggle.IsChecked = locked;
            }
            if (LockIcon != null)
            {
                LockIcon.Text = locked ? "🔒" : "🔓";
            }
        }

        private static bool IsOnVirtualScreen(double left, double top, double width, double height)
        {
            double vsLeft = SystemParameters.VirtualScreenLeft;
            double vsTop = SystemParameters.VirtualScreenTop;
            double vsRight = vsLeft + SystemParameters.VirtualScreenWidth;
            double vsBottom = vsTop + SystemParameters.VirtualScreenHeight;

            const double minVisible = 64;
            double visibleWidth = Math.Min(left + width, vsRight) - Math.Max(left, vsLeft);
            double visibleHeight = Math.Min(top + height, vsBottom) - Math.Max(top, vsTop);
            return visibleWidth >= minVisible && visibleHeight >= minVisible;
        }
    }

    public class WindowPlacement
    {
        public double Left { get; set; }
        public double Top { get; set; }
        public bool IsLocked { get; set; }
    }

    public class TaskItem
    {
        public bool IsChecked { get; set; }
        public string Text { get; set; } = "";
    }
}
