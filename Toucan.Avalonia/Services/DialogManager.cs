namespace Toucan.Avalonia.Services;

/// <summary>How urgent a dialog is. A higher level may open above a lower one; a lower one waits.</summary>
public enum DialogLevel
{
    /// <summary>Something the app raises on its own (crash offer, onboarding, plugin prompts). Opens only when no dialog is open.</summary>
    Notice,

    /// <summary>A dialog the user asked for (Settings, Project Properties, prompts). Opens above notices and other task dialogs.</summary>
    Task,

    /// <summary>An error or a question that needs an answer now. Always opens, above whatever is open.</summary>
    Alert,
}

/// <summary>One open dialog, as the <see cref="DialogManager"/> sees it.</summary>
public interface IDialogHandle
{
    /// <summary>Brings the dialog in front of its window and gives it focus.</summary>
    void BringForward();
}

/// <summary>
/// The dialogs open on one window, bottom to top, and the ones waiting to open. It decides when a dialog may open
/// (by <see cref="DialogLevel"/>), which dialog owns it, and stops a dialog with an identity from opening twice.
/// It holds no UI types, and like the UI it is used from one thread only.
/// </summary>
public sealed class DialogManager
{
    private readonly List<Entry> _open = [];
    private readonly List<Waiting> _waiting = [];
    private readonly Dictionary<string, (Type Type, Task Result)> _byIdentity = new(StringComparer.Ordinal);
    private bool _pumping;

    /// <summary>The top open dialog, or null when none is open.</summary>
    public IDialogHandle? Top => _open.Count > 0 ? _open[^1].Handle : null;

    /// <summary>Whether any dialog is open.</summary>
    public bool IsOpen => _open.Count > 0;

    /// <summary>How many requests are waiting to open.</summary>
    public int WaitingCount => _waiting.Count;

    /// <summary>
    /// Opens a dialog now, or once its level allows, and returns its result.
    /// </summary>
    /// <param name="level">Decides whether it opens above what is open or waits.</param>
    /// <param name="identity">When a dialog with this identity is open or waiting, that dialog comes forward and its
    /// result is returned instead. Null for dialogs that may open more than once, such as prompts.</param>
    /// <param name="open">Shows the dialog, owned by the given handle (null: owned by the window itself), and returns
    /// its handle and a task that completes when it closes.</param>
    /// <param name="cancellationToken">Withdraws the request while it is still waiting; it then completes with the
    /// type's default. It has no effect once the dialog is open.</param>
    public Task<T> ShowAsync<T>(DialogLevel level, string? identity, Func<IDialogHandle?, (IDialogHandle Handle, Task<T> Result)> open,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(open);
        if (identity is not null && _byIdentity.TryGetValue(identity, out var known))
        {
            if (known.Type != typeof(T))
                throw new InvalidOperationException($"The dialog '{identity}' was asked for with result {typeof(T).Name}, but it is open with {known.Type.Name}.");
            BringTopForward();
            return (Task<T>)known.Result;
        }

        var completion = new TaskCompletionSource<T>();
        if (identity is not null) _byIdentity[identity] = (typeof(T), completion.Task);

        void Start() => Open(level, identity, open, completion);

        // A notice also waits behind waiting requests, so notices open in the order they were asked for.
        if (CanOpen(level) && (level != DialogLevel.Notice || _waiting.Count == 0))
        {
            Start();
            return completion.Task;
        }

        var waiting = new Waiting(level, Start);
        _waiting.Add(waiting);
        if (cancellationToken.CanBeCanceled)
        {
            waiting.Registration = cancellationToken.Register(() =>
            {
                // Only a request that has not opened yet can be withdrawn.
                if (!_waiting.Remove(waiting)) return;
                Forget(identity, completion.Task);
                completion.TrySetResult(default!);
                Pump();
            });
        }
        return completion.Task;
    }

    /// <summary>Brings the top open dialog forward, if there is one.</summary>
    public void BringTopForward() => Top?.BringForward();

    private bool CanOpen(DialogLevel level)
    {
        if (_open.Count == 0) return true;
        // A notice never covers another dialog; otherwise a dialog may open above one of its own level or lower.
        return level != DialogLevel.Notice && level >= _open[^1].Level;
    }

    private void Open<T>(DialogLevel level, string? identity, Func<IDialogHandle?, (IDialogHandle Handle, Task<T> Result)> open,
        TaskCompletionSource<T> completion)
    {
        (IDialogHandle Handle, Task<T> Result) shown;
        try
        {
            shown = open(Top);
        }
        catch (Exception ex)
        {
            Forget(identity, completion.Task);
            completion.TrySetException(ex);
            return;
        }

        var entry = new Entry(level, shown.Handle);
        _open.Add(entry);
        _ = TrackAsync(entry, identity, shown.Result, completion);
    }

    private async Task TrackAsync<T>(Entry entry, string? identity, Task<T> result, TaskCompletionSource<T> completion)
    {
        // The outcome is passed on below, after the stack has let go of the dialog.
        await ((Task)result).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);

        // Dialogs can close out of order (an owner before the dialog it owns); remove this one wherever it is.
        _open.Remove(entry);
        Forget(identity, completion.Task);
        if (result.IsCanceled) completion.TrySetCanceled();
        else if (result.Exception is { } error) completion.TrySetException(error.InnerExceptions);
        else completion.TrySetResult(result.Result);
        Pump();
    }

    /// <summary>
    /// Opens waiting requests while one can open: the highest level first, and in the order asked within a level, so a
    /// dialog the user asked for goes before a notice that was waiting longer.
    /// </summary>
    private void Pump()
    {
        // A dialog that closes inside an open() call would re-enter; the outer loop picks up its change.
        if (_pumping) return;
        _pumping = true;
        try
        {
            while (_waiting.Count > 0)
            {
                var next = _waiting[0];
                foreach (var waiting in _waiting)
                    if (waiting.Level > next.Level) next = waiting;
                if (!CanOpen(next.Level)) break;
                _waiting.Remove(next);
                next.Registration.Dispose();
                next.Start();
            }
        }
        finally
        {
            _pumping = false;
        }
    }

    private void Forget(string? identity, Task result)
    {
        if (identity is not null && _byIdentity.TryGetValue(identity, out var known) && ReferenceEquals(known.Result, result))
            _byIdentity.Remove(identity);
    }

    private sealed record Entry(DialogLevel Level, IDialogHandle Handle);

    private sealed class Waiting(DialogLevel level, Action start)
    {
        public DialogLevel Level { get; } = level;
        public Action Start { get; } = start;
        public CancellationTokenRegistration Registration { get; set; }
    }
}
