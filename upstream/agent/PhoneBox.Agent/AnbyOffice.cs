using System.Runtime.InteropServices;
using System.Text;
using Target = PhoneBox.Agent.AnbyAccess.Target;

namespace PhoneBox.Agent;

// Never query a window title, a document path or a key state. The public value
// is one of two app kinds or null. A request never supplies a key or a window.
internal static class AnbyOffice
{
#if WINDOWS
    [StructLayout(LayoutKind.Sequential)]
    private struct LastInput { public uint Size; public uint Tick; }
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInput value);
    [DllImport("kernel32.dll")] private static extern ulong GetTickCount64();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint window, StringBuilder name, int size);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint pid);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(nint window);
    [DllImport("kernel32.dll")] private static extern Microsoft.Win32.SafeHandles.SafeProcessHandle OpenProcess(
        uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(Microsoft.Win32.SafeHandles.SafeProcessHandle process,
        uint flags, StringBuilder name, ref int size);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(nint window, EnumChild callback, nint data);
    private delegate bool EnumChild(nint window, nint data);
    [DllImport("oleacc.dll")] private static extern int AccessibleObjectFromWindow(nint window, uint objectId,
        ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out object? result);

    internal static long? IdleSeconds()
    {
        var input = new LastInput { Size = (uint)Marshal.SizeOf<LastInput>() };
        if (!GetLastInputInfo(ref input)) return null;
        // LastInputInfo uses the low 32 bits of the system tick counter. Use
        // modular subtraction across wraparound and discard non-monotonic data.
        return AnbyAccess.IdleSeconds(GetTickCount64(), input.Tick);
    }

    private static string ClassName(nint window)
    {
        var buffer = new StringBuilder(48);
        return GetClassName(window, buffer, buffer.Capacity) > 0 ? buffer.ToString() : "";
    }

    private static Target? Current()
    {
        var window = FrontWindow.GetForegroundWindow();
        if (window == 0 || !IsWindowEnabled(window) || !IsWindowVisible(window)) return null;
        var app = AnbyAccess.AppClass(ClassName(window));
        if (app is null || GetWindowThreadProcessId(window, out var pid) == 0) return null;
        // Resolve just this HWND's owner. No process list or document enumeration.
        using var process = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
        if (process.IsInvalid) return null;
        var name = new StringBuilder(1024);
        var length = name.Capacity;
        if (!QueryFullProcessImageName(process, 0, name, ref length)) return null;
        var file = Path.GetFileName(name.ToString());
        if (!AnbyAccess.IsOwner(app, file)) return null;
        return window == FrontWindow.GetForegroundWindow() ? new Target(window, pid, app) : null;
    }

    internal static string? Foreground() => Current()?.App;
    private static int _busy;
    private static IResult Error(string error, int status = 409) => Results.Json(new { error }, statusCode: status);

    internal static async Task<IResult> Execute(HttpContext ctx, ConfigStore config, RequestGate gate)
    {
        var req = ctx.Request;
        if (!RequestGate.FromPhone(ctx) || !gate.OnPhonePort(ctx) || req.Path != AnbyActivity.OfficePath)
            return Results.StatusCode(403);
        if (req.Query.Count != 1 || req.Query["action"].Count != 1 || req.ContentLength is > 0
            || req.Headers.ContainsKey("Transfer-Encoding"))
            return Error("仅支持预设的办公操作。", 400);
        var action = req.Query["action"].ToString();
        var app = AnbyAccess.ActionApp(action);
        if (app is null) return Error("未知的办公操作。", 400);

        var port = ctx.Connection.LocalPort;
        var auth = req.Headers.Authorization.ToString();
        var origin = req.Headers.Origin.ToString();
        var id = req.Headers["X-PhoneBox-Device"].ToString().Trim();
        var ct = ctx.RequestAborted;
        var started = Environment.TickCount64;
        bool Allowed() => !ct.IsCancellationRequested && Environment.TickCount64 - started < 1800
            && PhoneRegistry.IsValidId(id) && gate.PhoneAllowed(port, true, "POST", AnbyActivity.OfficePath, origin, auth, id)
            && config.Get().PagesFor(id).Any(p => p.Enabled && p.SubPage != true && p.Id == "a35-control");
        if (!Allowed()) return Error("请核对手机配对状态和控制页权限。", 403);
        if (Current() is not { } target || target.App != app)
            return Error("请先将对应的 Word 文档或 PowerPoint 放映窗口移到前台。");
        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return Error("上一项操作尚未完成。", 429);
        bool Recheck()
        {
            bool permitted = Allowed();
            return AnbyAccess.MayExecute(action, target, permitted ? Current() : null, permitted);
        }
        bool delegated = false;
        try
        {
            if (action is "prevComment" or "nextComment")
            {
                // Word's comment pane arrow shortcuts depend on keyboard focus.
                // Navigate the selection of this foreground document instead.
                var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var worker = new Thread(() =>
                {
                    bool ok = false;
                    try { ok = MoveComment(target, action == "nextComment", Recheck); }
                    catch (Exception) { /* Busy, protected or closing document. Do not log its contents. */ }
                    finally { Interlocked.Exchange(ref _busy, 0); done.TrySetResult(ok); }
                }) { IsBackground = true, Name = "Anby Word navigation" };
                worker.SetApartmentState(ApartmentState.STA);
                worker.Start();
                delegated = true;
                bool moved = await done.Task.WaitAsync(TimeSpan.FromSeconds(2), ct);
                return moved ? Results.Ok(new { ok = true }) : Error("未能跳转，请确认当前 Word 文档包含可用批注。");
            }

            List<string> keys = action switch
            {
                "addComment" => ["ctrl", "alt", "m"],
                "prevSlide" => ["pageup"],
                "blackSlide" => ["b"],
                "nextSlide" => ["pagedown"],
                _ => []
            };
            if (keys.Count == 0 || !Recheck()) return Error("前台窗口或配对状态已变化，未执行操作。");
            return KeySender.SendCombo(keys) ? Results.Ok(new { ok = true }) : Error("系统未接受本次操作。");
        }
        catch (TimeoutException) { return Error("Word 暂未响应，请稍后重试。", 504); }
        finally
        {
            if (!delegated) Interlocked.Exchange(ref _busy, 0);
        }
    }

    private static bool MoveComment(Target target, bool next, Func<bool> recheck)
    {
        nint document = 0;
        EnumChildWindows(target.Window, (child, _) =>
        {
            if (ClassName(child) == "_WwG" && IsWindowVisible(child)
                && GetWindowThreadProcessId(child, out var pid) != 0 && pid == target.Pid)
            {
                document = child;
                return false;
            }
            return true;
        }, 0);
        if (document == 0 || !recheck()) return false;
        var dispatch = Guid.Parse("00020400-0000-0000-C000-000000000046");
        if (AccessibleObjectFromWindow(document, 0xFFFFFFF0 /* OBJID_NATIVEOM */, ref dispatch,
            out var window) != 0 || window is null) return false;
        object? selection = null;
        object? range = null;
        try
        {
            selection = ((dynamic)window).Selection;
            if (selection is null || !recheck()) return false;
            // Selection.GoTo(wdGoToComment, wdGoToNext | wdGoToPrevious).
            // Never inspect the returned range or the comment text.
            range = ((dynamic)selection).GoTo(6, next ? 2 : 3);
            return range is not null;
        }
        finally
        {
            foreach (var obj in new[] { range, selection, window })
                if (obj is not null && Marshal.IsComObject(obj)) Marshal.ReleaseComObject(obj);
        }
    }
#else
    internal static long? IdleSeconds() => null;
    internal static string? Foreground() => null;
    internal static Task<IResult> Execute(HttpContext ctx, ConfigStore config, RequestGate gate) =>
        Task.FromResult(Results.StatusCode(501));
#endif
}
