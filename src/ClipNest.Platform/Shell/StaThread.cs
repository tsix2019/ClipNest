using System.Collections.Concurrent;
using ClipNest.Platform.Native;

namespace ClipNest.Platform.Shell;

/// <summary>
/// One background STA thread for shell COM calls (Explorer windows, file icons). Keeps cross-process calls into a
/// busy or hung explorer.exe off the UI thread; callers put a timeout on the returned task.
/// </summary>
public sealed class StaThread : IDisposable
{
    private readonly BlockingCollection<Action> _queue = new();
    private readonly Thread _thread;

    public StaThread(string name)
    {
        _thread = new Thread(Run) { IsBackground = true, Name = name };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    private void Run()
    {
        ShellNative.CoInitializeEx(0, ShellNative.COINIT_APARTMENTTHREADED); // S_FALSE when already initialized: fine
        foreach (var work in _queue.GetConsumingEnumerable())
        {
            try
            {
                work();
            }
            catch (Exception e)
            {
                Log.Error("STA work", e);
            }
        }
    }

    public Task<T> RunAsync<T>(Func<T> work)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _queue.Add(() =>
        {
            try
            {
                tcs.SetResult(work());
            }
            catch (Exception e)
            {
                tcs.SetException(e);
            }
        });
        return tcs.Task;
    }

    public Task RunAsync(Action work) => RunAsync(() =>
    {
        work();
        return true;
    });

    public void Dispose()
    {
        _queue.CompleteAdding();
        _thread.Join(TimeSpan.FromSeconds(1));
    }
}
