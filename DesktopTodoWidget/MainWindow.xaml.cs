using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace DesktopTodoWidget
{
    public partial class MainWindow : Window
    {
        private ObservableCollection<TaskItem> Tasks = new();
        private string SavePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "DesktopTodoWidget",
            "tasks.json");
        private bool _isLocked = false;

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
                    }
                };

                this.StateChanged += MainWindow_StateChanged;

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
                WinAPI.SetWindowPos(hwnd, WinAPI.HWND_TOP,
                    (int)this.Left, (int)this.Top, (int)this.Width, (int)this.Height,
                    WinAPI.SWP_NOACTIVATE | WinAPI.SWP_SHOWWINDOW);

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
                    WinAPI.SetWindowPos(hwnd, WinAPI.HWND_TOP,
                        (int)this.Left, (int)this.Top, (int)this.Width, (int)this.Height,
                        WinAPI.SWP_NOACTIVATE | WinAPI.SWP_SHOWWINDOW);
                }
            };
            timer.Start();
            LogDiagnostic("Safety Timer Started (5s interval)");
        }


    }

    public class TaskItem
    {
        public bool IsChecked { get; set; }
        public string Text { get; set; } = "";
    }
}
