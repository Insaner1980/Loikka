using Loikka.Infrastructure.Database;

namespace Loikka_App.Services;

public sealed partial class AppSession : IAsyncDisposable
{
    private readonly SemaphoreSlim operations = new(1, 1);
    private readonly SemaphoreSlim dataRoot = new(1, 1);
    private readonly CancellationTokenSource lifetime = new();
    private readonly CancellationToken lifetimeToken;
    private readonly object operationState = new();
    private readonly TaskCompletionSource drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int pendingOperations;
    private bool stopping;
    private bool paused;
    public bool Automatic => !paused;
    private Task? shutdown;
    public LocalDatabase Database { get; }
    internal CancellationToken LifetimeToken => lifetimeToken;

    public Task<T> Run<T>(Func<LocalDatabase, Task<T>> action) => TrackStorage(async () =>
    {
        await operations.WaitAsync(lifetimeToken);
        try
        {
            return await Task.Run(() => action(Database), lifetimeToken);
        }
        finally
        {
            operations.Release();
        }
    });

    public Task Run(Func<LocalDatabase, Task> action) => Run(async db =>
    {
        await action(db);
        return true;
    });

    /// <summary>
    /// Synchronization works on the database outside the operation queue. It holds the data root, so that a
    /// restore cannot replace the root between its reading and its writing.
    /// </summary>
    internal Task<T> HoldDataRoot<T>(Func<Task<T>> action) => TrackStorage(async () =>
    {
        await dataRoot.WaitAsync(lifetimeToken);
        try
        {
            return await action();
        }
        finally
        {
            dataRoot.Release();
        }
    });

    internal Task HoldDataRoot(Func<Task> action) => HoldDataRoot(async () =>
    {
        await action();
        return true;
    });

    /// <summary>Runs an action that puts another data root in the place of the active one.</summary>
    public Task<T> ReplaceDataRoot<T>(Func<LocalDatabase, Task<T>> action) => HoldDataRoot(async () =>
    {
        try
        {
            return await Run(action);
        }
        finally
        {
            // A restore can fail while finalizing its journal after the directory swap.
            ReloadSync();
        }
    });

    internal Task SetSyncPaused(bool pause) => HoldDataRoot(async () =>
    {
        var path = Path.Combine(Database.RootPath, JournalSync.PauseFile);
        if (pause) await File.WriteAllTextAsync(path, "", lifetimeToken);
        else File.Delete(path);
        paused = pause;
    });

    private void ReloadSync()
    {
        paused = File.Exists(Path.Combine(Database.RootPath, JournalSync.PauseFile));
        ReloadJournal();
    }

    partial void ReloadJournal();

    // Includes writes outside the database queue and their failure cleanup, without
    // changing their scheduling or holding the database semaphore across nested Run calls.
    internal async Task<T> TrackStorage<T>(Func<Task<T>> action)
    {
        lock (operationState)
        {
            if (stopping)
            {
                throw new OperationCanceledException(lifetimeToken);
            }

            pendingOperations++;
        }

        try
        {
            return await action();
        }
        finally
        {
            lock (operationState)
            {
                if (--pendingOperations == 0 && stopping)
                {
                    drained.TrySetResult();
                }
            }
        }
    }

    internal Task TrackStorage(Func<Task> action) => TrackStorage(async () =>
    {
        await action();
        return true;
    });

    public ValueTask DisposeAsync()
    {
        lock (operationState)
        {
            if (shutdown is null)
            {
                stopping = true;
                if (pendingOperations == 0)
                {
                    drained.TrySetResult();
                }

                shutdown = StopAsync();
            }

            return new ValueTask(shutdown);
        }
    }

    private async Task StopAsync()
    {
        try
        {
            await lifetime.CancelAsync();
        }
        finally
        {
            await drained.Task;
            operations.Dispose();
            dataRoot.Dispose();
            lifetime.Dispose();
        }
    }
}
