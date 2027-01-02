using System.Runtime.InteropServices;
using static CrgMonitor.Com;

namespace CrgMonitor;

/// <summary>Something on the taskbar that the user can click.</summary>
/// <param name="ByTheClock">One of the icons next to the clock. Only Windows 11 tells it.</param>
internal readonly record struct TaskbarButton(Rect Place, bool ByTheClock);

/// <summary>The taskbar at one moment.</summary>
internal sealed record TaskbarButtons(Rect Taskbar, TaskbarButton[] All)
{
    public bool IsSame(TaskbarButtons? other) => other is not null && Taskbar == other.Taskbar && All.AsSpan().SequenceEqual(other.All);

    /// <summary>Whether the buttons tell something about a taskbar. One that hides itself only moves, with another size they are elsewhere.</summary>
    public bool AreOn(in Rect taskbar) => All.Length > 0 && (Taskbar.Width, Taskbar.Height) == (taskbar.Width, taskbar.Height);
}

/// <summary>
/// Finds out where the buttons of the taskbar are. In Windows 11 they are not windows, and the windows that are still there
/// have old sizes, so it asks UI Automation, which screen readers use. Explorer answers in about 30 ms, but it can also hang,
/// so this has its own thread. It asks only after something has changed, and rarely in between.
/// </summary>
internal sealed unsafe partial class TaskbarReader : IDisposable
{
    /// <summary>The taskbar moves its buttons for a moment after a change.</summary>
    private const int SettleMs = 300, SoonMs = 1000, SeldomMs = 10_000;
    /// <summary>How many times in a row it asks soon again without getting any buttons. Explorer can need that long after the start of Windows.</summary>
    private const int Patience = 60;

    // Places of the methods in the interfaces, by UIAutomationClient.h.
    private const int ElementFromHandle = 6, CreateCacheRequest = 20, CreateTrueCondition = 21; // IUIAutomation
    private const int FindAllBuildCache = 8, CachedControlType = 53, CachedClassName = 62, CachedRectangle = 75; // IUIAutomationElement
    private const int AddProperty = 3, PutElementMode = 11; // IUIAutomationCacheRequest
    private const int Length = 3, GetElement = 4; // IUIAutomationElementArray
    private const int RectangleProperty = 30001, ControlTypeProperty = 30003, ClassNameProperty = 30012, Descendants = 4, OnlyCache = 0;
    private const int ButtonType = 50000, CheckBoxType = 50002, EditType = 50004, MenuItemType = 50011, SplitButtonType = 50031;

    private static readonly Guid Automation = new("ff48dba4-60ef-4201-aa87-54103eef594e"), AutomationInterface = new("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee");

    private readonly string _taskbarClass;
    private readonly Action _changed;
    private readonly Thread _thread;
    private readonly AutoResetEvent _wake = new(false);
    private volatile bool _wanted, _ended, _atRest;
    private volatile TaskbarButtons? _latest;
    // Only the thread uses these.
    private nint _automation, _request, _everything;

    /// <param name="changed">Called from another thread when the buttons are elsewhere.</param>
    public TaskbarReader(string taskbarClass, Action changed)
    {
        (_taskbarClass, _changed) = (taskbarClass, changed);
        _thread = new(Run) { IsBackground = true, Name = "Taskbar" };
        _thread.Start();
    }

    /// <summary>True when nothing moved at the last look, so the next one without a hint is far away.</summary>
    internal bool IsAtRest => _atRest;

    /// <summary>Null when nothing is known yet.</summary>
    public TaskbarButtons? Latest => _latest;

    /// <summary>Whether somebody needs the buttons. Without it Explorer is left alone, for example during a game.</summary>
    public bool IsWanted
    {
        get => _wanted;
        set
        {
            if (value == _wanted) return;
            _wanted = value;
            if (value) _wake.Set();
        }
    }

    /// <summary>Something on the taskbar could have changed.</summary>
    public void LookAgain()
    {
        if (_wanted) _wake.Set();
    }

    /// <summary>The taskbar is a new one.</summary>
    public void Forget()
    {
        _latest = null;
        LookAgain();
    }

    public void Dispose()
    {
        _ended = true;
        _wake.Set();
        // A thread that waits for a hanging Explorer ends with the program.
        if (_thread.Join(1000)) _wake.Dispose();
    }

    private void Run()
    {
        int com = CoInitializeEx(0, MultiThreaded);
        try
        {
            int wait = Timeout.Infinite, vain = 0;
            while (true)
            {
                bool woken = _wake.WaitOne(wait);
                if (_ended) return;
                if (!_wanted)
                {
                    wait = Timeout.Infinite;
                    continue;
                }
                var known = _latest;
                if (woken && known is not null) Thread.Sleep(SettleMs);
                var buttons = Read(Native.FindWindowW(_taskbarClass, null));
                bool found = buttons is { All.Length: > 0 };
                // A taskbar always has some buttons. When they all disappear, it is only hidden and they come back to their places.
                bool changed = buttons is not null && !buttons.IsSame(known) && (found || known is null || !known.AreOn(buttons.Taskbar));
                if (changed)
                {
                    _latest = buttons;
                    _changed();
                }
                // Until nothing moves any more. Explorer that has just started has no buttons yet.
                vain = found || woken ? 0 : vain + 1;
                wait = changed || !found && vain < Patience ? SoonMs : SeldomMs;
                _atRest = wait == SeldomMs;
            }
        }
        catch (Exception e) { ErrorLog.Write(e); }
        finally
        {
            foreach (nint used in (ReadOnlySpan<nint>)[_everything, _request, _automation]) Release(used);
            if (com >= 0) CoUninitialize();
        }
    }

    /// <summary>Null when Windows does not tell.</summary>
    private TaskbarButtons? Read(nint taskbar)
    {
        if (taskbar == 0 || !Native.GetWindowRect(taskbar, out var place) || !Prepare()) return null;
        nint element = 0, found = 0;
        try
        {
            if (((delegate* unmanaged<nint, nint, nint*, int>)Method(_automation, ElementFromHandle))(_automation, taskbar, &element) < 0 || element == 0) return null;
            if (((delegate* unmanaged<nint, int, nint, nint, nint*, int>)Method(element, FindAllBuildCache))(element, Descendants, _everything, _request, &found) < 0 || found == 0) return null;
            int count;
            if (((delegate* unmanaged<nint, int*, int>)Method(found, Length))(found, &count) < 0) return null;
            var buttons = new List<TaskbarButton>(count);
            for (int i = 0; i < count; i++)
            {
                nint one = 0;
                if (((delegate* unmanaged<nint, int, nint*, int>)Method(found, GetElement))(found, i, &one) < 0 || one == 0) return null;
                try { AddButton(buttons, one, place); }
                finally { Release(one); }
            }
            return new(place, buttons.ToArray());
        }
        finally
        {
            Release(found);
            Release(element);
        }
    }

    private static void AddButton(List<TaskbarButton> buttons, nint element, in Rect taskbar)
    {
        int type;
        Rect place;
        if (((delegate* unmanaged<nint, int*, int>)Method(element, CachedControlType))(element, &type) < 0
            || type is not (ButtonType or CheckBoxType or EditType or MenuItemType or SplitButtonType)
            || ((delegate* unmanaged<nint, Rect*, int>)Method(element, CachedRectangle))(element, &place) < 0
            // Hidden ones have no size, and the ones in a menu of the taskbar are elsewhere.
            || place.Width <= 0 || place.Height <= 0 || place.Left >= taskbar.Right || place.Right <= taskbar.Left || place.Top >= taskbar.Bottom || place.Bottom <= taskbar.Top) return;
        char* name = null;
        bool byTheClock = ((delegate* unmanaged<nint, char**, int>)Method(element, CachedClassName))(element, &name) >= 0 && name != null
            && MemoryMarshal.CreateReadOnlySpanFromNullTerminated(name).StartsWith("SystemTray.");
        SysFreeString(name);
        buttons.Add(new(place, byTheClock));
    }

    /// <summary>Creates what every question needs. One round trip then brings all properties of all buttons.</summary>
    private bool Prepare()
    {
        if (_everything != 0) return true;
        if (_automation == 0 && CoCreateInstance(Automation, 0, InProcess, AutomationInterface, out _automation) < 0) return false;
        if (_request == 0)
        {
            nint request;
            if (((delegate* unmanaged<nint, nint*, int>)Method(_automation, CreateCacheRequest))(_automation, &request) < 0) return false;
            _request = request;
            foreach (int property in (ReadOnlySpan<int>)[RectangleProperty, ControlTypeProperty, ClassNameProperty])
                if (((delegate* unmanaged<nint, int, int>)Method(_request, AddProperty))(_request, property) < 0) return false;
            if (((delegate* unmanaged<nint, int, int>)Method(_request, PutElementMode))(_request, OnlyCache) < 0) return false;
        }
        nint everything;
        if (((delegate* unmanaged<nint, nint*, int>)Method(_automation, CreateTrueCondition))(_automation, &everything) < 0) return false;
        _everything = everything;
        return true;
    }

    [LibraryImport("oleaut32")]
    private static partial void SysFreeString(char* text);
}
