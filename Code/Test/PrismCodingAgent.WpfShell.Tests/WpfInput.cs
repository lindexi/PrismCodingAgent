using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace PrismCodingAgent.WpfShell.Tests;

internal static class WpfInput
{
    internal static async Task WaitAsync(Func<bool> condition, string description, TimeSpan? timeout = null)
    {
        var clock = Stopwatch.StartNew();
        TimeSpan deadline = timeout ?? TimeSpan.FromSeconds(5);
        while (!condition())
        {
            WpfTestSession.Cancellation.ThrowIfCancellationRequested();
            if (clock.Elapsed >= deadline)
            {
                throw new TimeoutException(description);
            }
            await Task.Delay(20, WpfTestSession.Cancellation);
        }
    }

    internal static string ReadClipboard(TestContext context)
    {
        Application.Current.Dispatcher.VerifyAccess();
        Assert.AreEqual(ApartmentState.STA, Thread.CurrentThread.GetApartmentState());
        uint before = GetClipboardSequenceNumber();
        nint owner = GetClipboardOwner();
        GetWindowThreadProcessId(owner, out uint ownerPid);
        IDataObject? data = Clipboard.GetDataObject();
        string text = Clipboard.GetText();
        string unicode = Clipboard.GetText(TextDataFormat.UnicodeText);
        string diagnostic = $"Clipboard STA; sequence={before}->{GetClipboardSequenceNumber()}; owner=0x{owner:X}; ownerPid={ownerPid}; testPid={Environment.ProcessId}; formats={string.Join(',', data?.GetFormats(false) ?? [])}; convertedFormats={string.Join(',', data?.GetFormats(true) ?? [])}; defaultLength={text.Length}; unicodeLength={unicode.Length}; dataTextLength={(data?.GetData(DataFormats.Text, false) as string)?.Length}; dataUnicodeLength={(data?.GetData(DataFormats.UnicodeText, false) as string)?.Length}";
        context.WriteLine(diagnostic);
        System.IO.File.AppendAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "clipboard-format-diagnostics.txt"), diagnostic + Environment.NewLine);
        return text;
    }

    [DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();

    [DllImport("user32.dll")]
    private static extern nint GetClipboardOwner();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint processId);

    internal static async Task ClickAsync(FrameworkElement target, Point? position = null)
    {
        target.Dispatcher.VerifyAccess();
        Window? window = Window.GetWindow(target);
        if (window is not null)
        {
            window.Activate();
            SetForegroundWindow(new WindowInteropHelper(window).Handle);
            await WaitAsync(() => window.IsActive, "Window did not activate.");
        }
        await target.Dispatcher.InvokeAsync(() => target.UpdateLayout(),
            System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        await WaitAsync(() => target.IsVisible && target.ActualWidth > 0 && target.ActualHeight > 0,
            "Input target was not laid out.");
        Point point = target.PointToScreen(position ?? new Point(target.ActualWidth / 2, target.ActualHeight / 2));
        await MoveAsync(target, point);
        Send(MouseMove(point), MouseButton(0x0002), MouseButton(0x0004));
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    internal static async Task RightClickAsync(FrameworkElement target, Point? position = null)
    {
        target.Dispatcher.VerifyAccess();
        Window? window = Window.GetWindow(target);
        if (window is not null)
        {
            window.Activate();
            SetForegroundWindow(new WindowInteropHelper(window).Handle);
            await WaitAsync(() => window.IsActive, "Window did not activate for right click.");
        }
        await target.Dispatcher.InvokeAsync(target.UpdateLayout,
            System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        Point point = target.PointToScreen(position ?? new Point(target.ActualWidth / 2, target.ActualHeight / 2));
        await MoveAsync(target, point);
        Send(MouseMove(point), MouseButton(0x0008), MouseButton(0x0010));
    }

    internal static async Task HoverAsync(FrameworkElement target)
    {
        Point point = target.PointToScreen(new Point(target.ActualWidth / 2, target.ActualHeight / 2));
        await MoveAsync(target, point);
    }

    private static async Task MoveAsync(FrameworkElement target, Point point)
    {
        Send(MouseMove(point));
        await target.Dispatcher.InvokeAsync(Mouse.Synchronize, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        await WaitAsync(() => target.IsMouseOver,
            $"Cursor did not reach {target.Name}; Screen={point}; RelativePosition={Mouse.GetPosition(target)}; Foreground={Window.GetWindow(target)?.IsActive}; MouseOver={Mouse.DirectlyOver}.");
    }

    private static Input MouseButton(uint flags) => new() { Data = new InputUnion { Mouse = new MouseInput { Flags = flags } } };

    private static Input MouseMove(Point point)
    {
        // PointToScreen 与虚拟桌面指标均为物理像素。SendInput 的绝对坐标覆盖 [0, 65535]。
        var input = MouseButton(0x8000 | 0x4000 | 0x0001);
        input.Data.Mouse.X = (int)((Math.Floor(point.X) - GetSystemMetrics(76) + 0.5) * 65536 / GetSystemMetrics(78));
        input.Data.Mouse.Y = (int)((Math.Floor(point.Y) - GetSystemMetrics(77) + 0.5) * 65536 / GetSystemMetrics(79));
        return input;
    }

    internal static async Task WheelAsync(FrameworkElement target, int delta)
    {
        await ClickAsync(target);
        Send(new Input { Type = 0, Data = new InputUnion { Mouse = new MouseInput { Flags = 0x0800, Data = unchecked((uint)delta) } } });
    }

    internal static void Key(ushort virtualKey)
        => Send(Keyboard(virtualKey, 0, 0), Keyboard(virtualKey, 0, 2));

    internal static void ControlKey(ushort virtualKey)
        => Send(Keyboard(0x11, 0, 0), Keyboard(virtualKey, 0, 0), Keyboard(virtualKey, 0, 2), Keyboard(0x11, 0, 2));

    internal static void Text(string text)
    {
        InputMethod.Current.ImeState = InputMethodState.Off;
        foreach (char character in text)
        {
            Send(Keyboard(0, character, 4), Keyboard(0, character, 6));
            Application.Current.Dispatcher.Invoke(static () => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
    }

    private static Input Keyboard(ushort key, ushort scan, uint flags)
        => new() { Type = 1, Data = new InputUnion { Keyboard = new KeyboardInput { Key = key, Scan = scan, Flags = flags } } };

    private static void Send(params Input[] inputs)
    {
        if (SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>()) != inputs.Length)
        {
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input { internal uint Type; internal InputUnion Data; }
    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] internal MouseInput Mouse;
        [FieldOffset(0)] internal KeyboardInput Keyboard;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput { internal int X, Y; internal uint Data, Flags, Time; internal nuint Extra; }
    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput { internal ushort Key, Scan; internal uint Flags, Time; internal nuint Extra; }
    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(nint window);
}
