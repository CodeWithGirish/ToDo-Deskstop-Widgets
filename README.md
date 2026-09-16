# 🗂️ Desktop Todo Widget

A lightweight, always-on-desktop **Todo Widget** for Windows built with **WPF (.NET 8)**. It lives on your desktop — behind all open windows but always visible — with a sleek glassmorphism UI.

---

## ✨ Features

- 📌 **Embedded on desktop** — sits on the desktop wallpaper layer (behind all windows), never in Alt+Tab
- 🌑 **Glassmorphism UI** — semi-transparent dark frosted-glass design with rounded corners
- ✅ **Checkbox support** — mark tasks as done; state is saved and restored on restart
- ➕ **Add tasks** — click **+ Add Task**, type, and press `Enter` to add
- ✏️ **Inline editing** — click any task text to edit it directly
- 🗑️ **Delete tasks** — remove individual tasks with the ✕ button
- 🔄 **Drag & drop reordering** — drag tasks to reorder them
- 🔒 **Lock/Unlock** — toggle the 🔓 lock icon to prevent accidental dragging
- 💾 **Persistent storage** — tasks saved as JSON in `%AppData%\DesktopTodoWidget\tasks.json`
- 🚀 **Startup-ready** — waits for the Windows desktop shell (Progman/WorkerW) to be ready before embedding, making it safe for Windows startup auto-run

---

## 📸 Preview

A 400×600 semi-transparent widget card that floats on your desktop wallpaper.

![Desktop Todo Widget preview](desktop_widget_preview.png)

---

## 🛠️ Tech Stack

| Layer             | Technology                                     |
| ----------------- | ---------------------------------------------- |
| Language          | C# 12                                          |
| Framework         | .NET 8 (WPF)                                   |
| UI                | XAML with `WindowChrome`, `AllowsTransparency` |
| Desktop Embedding | Win32 API (`Progman` → `WorkerW` trick)        |
| Persistence       | `System.Text.Json`                             |
| Distribution      | Single-file self-contained `.exe` (win-x64)    |

---

## 🚀 Getting Started

### Prerequisites

- Windows 10 or Windows 11
- [.NET 8 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) (for building from source)

### Run from Source

```bat
git clone https://github.com/YOUR_USERNAME/ToDo-Deskstop-Widgets.git
cd .\ToDo-Deskstop-Widgets\DesktopTodoWidget
dotnet run
```

### Build / Helper Scripts

Run from the repo root (or by double-clicking files in `build\`):

| Script | What it does |
| ------ | ------------ |
| `.\build\build.bat` | Builds a standalone `.exe` |
| `.\build\run.bat` | Launches the `exe` |
| `.\build\build_and_run.bat` | Builds, then launches |
| `.\build\add_startup_shortcut.bat` | Creates a Startup-folder shortcut so the widget starts with Windows |

#### Build a Standalone `.exe` (manual)

```bat
dotnet publish -c Release -r win-x64
```

#### Output `exe` Location

Building writes the `.exe` to:

```txt
.\DesktopTodoWidget\bin\Release\net8.0-windows\win-x64\publish\DesktopTodoWidget.exe
```

---

## 📁 Project Structure

```txt
ToDo-Deskstop-Widgets/
├── DesktopTodoWidget/
│   ├── App.xaml               # Application entry point
│   ├── App.xaml.cs
│   ├── MainWindow.xaml        # UI layout (XAML)
│   ├── MainWindow.xaml.cs     # Logic: tasks, drag-drop, desktop embedding
│   ├── WinAPI.cs              # P/Invoke Win32 API declarations
│   └── DesktopTodoWidget.csproj
├── DesktopTodoWidget.sln
├── build/
│   ├── build.bat              # Publish standalone exe
│   ├── run.bat                # Launch published exe
│   ├── build_and_run.bat      # Publish then launch
│   └── add_startup_shortcut.bat
└── README.md
```

---

## ⚙️ How Desktop Embedding Works

The widget uses a well-known Windows shell trick to embed itself into the desktop wallpaper layer:

1. Sends `0x052C` message to `Progman` to spawn a `WorkerW` window behind desktop icons.
2. Finds the correct `WorkerW` handle via `EnumWindows`.
3. Calls `SetParent` to re-parent the WPF window into `WorkerW`.
4. Applies `WS_EX_TOOLWINDOW` to hide it from Alt+Tab.
5. Keeps `WS_POPUP` (not `WS_CHILD`) so keyboard focus and text input continue to work.
6. A `WM_WINDOWPOSCHANGING` hook blocks any `SWP_HIDEWINDOW` flags that WPF would otherwise apply when the window loses activation.
7. A safety timer re-surfaces the window every 5 seconds if something hides it.

---

## 💾 Data Storage

Tasks are stored as a JSON array at:

```txt
%AppData%\DesktopTodoWidget\tasks.json
```

Example format:

```json
[
  { "Text": "Buy groceries", "IsChecked": false },
  { "Text": "Read a book", "IsChecked": true }
]
```

---

## 🖱️ Usage

| Action             | How                                       |
| ------------------ | ----------------------------------------- |
| **Move widget**    | Drag the header area (when unlocked 🔓)   |
| **Lock position**  | Click 🔓 to lock → 🔒                     |
| **Add a task**     | Click **+ Add Task**, type, press `Enter` |
| **Cancel add**     | Press `Escape` or click away              |
| **Check/uncheck**  | Click the checkbox next to a task         |
| **Edit task text** | Click on the task text and type           |
| **Delete task**    | Click the **✕** on the right of a task    |
| **Reorder tasks**  | Drag a task to a new position             |
| **Close widget**   | Click **✕** in the top-right corner       |

---

## 🪵 Debug Log

A diagnostic log is written to the system temp folder:

```txt
%TEMP%\DesktopTodoWidget_DEBUG.log
```

Useful for troubleshooting startup or embedding issues.

---

## 📋 Auto-Start on Windows Boot (Optional)

To have the widget start automatically with Windows, build the `exe`, and then run:

```bat
.\build\add_startup_shortcut.bat
```
Or, create the shortcut manually:

1. Press `Win + R`, type `shell:startup`, and press Enter.
2. Place a shortcut to `DesktopTodoWidget.exe` in that folder.

---

## 📄 License

MIT License — free to use, modify, and distribute.

---

## 🙏 Acknowledgements

- The `WorkerW` / `Progman` desktop embedding technique is a community-discovered Windows shell trick.
- Built with ❤️ using WPF and .NET 8.
