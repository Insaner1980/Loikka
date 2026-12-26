using Loikka_App.Services;

namespace Loikka.Tests.Lifecycle
{

    [TestClass]
    public sealed class AppSessionShutdownTests
    {
        private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);
        private string root = null!;
        private AppSession session = null!;
        public TestContext TestContext { get; set; } = null!;

        [TestInitialize]
        public void Setup()
        {
            root = TestData.NewRoot();
            Directory.CreateDirectory(root);
            session = new AppSession(root);
        }

        [TestCleanup]
        public async Task Cleanup()
        {
            try
            {
                await session.DisposeAsync().AsTask().WaitAsync(Deadline, TestContext.CancellationToken);
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
        private static FileStream OpenLock(string path) => new(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

        // Models the owning window's order; the tests do not start WinUI or another process.
        private static async Task ReleaseAfterShutdown(AppSession session, FileStream instanceLock)
        {
            await session.DisposeAsync();
            instanceLock.Dispose();
        }

        [TestMethod]
        public async Task ShutdownRetainsExclusiveLockUntilRunningWriterFinishes()
        {
            var path = Path.Combine(root, "instance.lock");
            using var instanceLock = OpenLock(path);
            var entered = Signal();
            var resume = Signal();
            var writePath = Path.Combine(root, "synthetic.txt");
            var operation = session.Run(async _ =>
            {
                Assert.IsTrue(Thread.CurrentThread.IsThreadPoolThread);
                Assert.IsTrue(Thread.CurrentThread.IsBackground);
                entered.SetResult();
                await resume.Task.WaitAsync(Deadline, TestContext.CancellationToken);
                await File.WriteAllTextAsync(writePath, "finished", TestContext.CancellationToken);
            });
            try
            {
                await entered.Task.WaitAsync(Deadline, TestContext.CancellationToken);
                var shutdown = ReleaseAfterShutdown(session, instanceLock);
                Assert.IsFalse(shutdown.IsCompleted);
                Assert.IsFalse(operation.IsCompleted);
                Assert.ThrowsExactly<IOException>(() => { using var other = OpenLock(path); });
                resume.SetResult();
                await Task.WhenAll(operation, shutdown).WaitAsync(Deadline, TestContext.CancellationToken);
                using var nextOwner = OpenLock(path);
                Assert.AreEqual("finished", await File.ReadAllTextAsync(writePath, TestContext.CancellationToken));
            }
            finally
            {
                resume.TrySetResult();
                await operation.WaitAsync(Deadline, TestContext.CancellationToken);
            }
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public async Task ReplacingTheDataRootNeverOverlapsSynchronization(bool synchronizationFirst)
        {
            var entered = Signal();
            var resume = Signal();
            var secondRan = false;
            async Task<bool> First()
            {
                entered.SetResult();
                await resume.Task.WaitAsync(Deadline, TestContext.CancellationToken);
                Assert.IsFalse(secondRan);
                return true;
            }

            Task<bool> Second()
            {
                secondRan = true;
                return Task.FromResult(true);
            }

            var first = synchronizationFirst ? session.HoldDataRoot(First) : session.ReplaceDataRoot(_ => First());
            await entered.Task.WaitAsync(Deadline, TestContext.CancellationToken);
            var second = synchronizationFirst ? session.ReplaceDataRoot(_ => Second()) : session.HoldDataRoot(Second);
            Assert.IsFalse(second.IsCompleted);
            resume.SetResult();
            await Task.WhenAll(first, second).WaitAsync(Deadline, TestContext.CancellationToken);
            Assert.IsTrue(secondRan);
        }

        [TestMethod]
        public async Task PauseChangeWaitsForRestoreAndAppliesToTheNewRoot()
        {
            var entered = Signal();
            var resume = Signal();
            var restore = session.ReplaceDataRoot(async _ =>
            {
                entered.SetResult();
                await resume.Task.WaitAsync(Deadline, TestContext.CancellationToken);
                return true;
            });
            await entered.Task.WaitAsync(Deadline, TestContext.CancellationToken);
            var pause = session.SetSyncPaused(true);
            try
            {
                Assert.IsFalse(pause.IsCompleted);
                Assert.IsTrue(session.Automatic);
            }
            finally { resume.TrySetResult(); }
            await Task.WhenAll(restore, pause).WaitAsync(Deadline, TestContext.CancellationToken);
            Assert.IsFalse(session.Automatic);
            Assert.IsTrue(File.Exists(Path.Combine(root, Loikka.Infrastructure.Database.JournalSync.PauseFile)));
        }

        [TestMethod]
        public async Task FailedRestoreReloadsPauseAndFailedResumeKeepsIt()
        {
            var marker = Path.Combine(root, Loikka.Infrastructure.Database.JournalSync.PauseFile);
            await Assert.ThrowsExactlyAsync<IOException>(() => session.ReplaceDataRoot<bool>(_ =>
            {
                File.WriteAllText(marker, "");
                throw new IOException("Finalizing the restore journal failed.");
            }));
            Assert.IsFalse(session.Automatic);
            using (OpenLock(marker))
                await Assert.ThrowsAsync<IOException>(() => session.SetSyncPaused(false));
            Assert.IsFalse(session.Automatic);
            await session.SetSyncPaused(false);
            Assert.IsTrue(session.Automatic);
            Assert.IsFalse(File.Exists(marker));
            Directory.CreateDirectory(marker);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => session.SetSyncPaused(true));
            Assert.IsTrue(session.Automatic);
        }

        [TestMethod]
        public async Task ShutdownCancelsQueuedAndNewWorkAndRepeatedCallsShareCompletion()
        {
            var entered = Signal();
            var resume = Signal();
            var queuedRan = false;
            var running = session.Run(async _ =>
            {
                entered.SetResult();
                await resume.Task.WaitAsync(Deadline, TestContext.CancellationToken);
            });
            try
            {
                await entered.Task.WaitAsync(Deadline, TestContext.CancellationToken);
                var queued = session.Run(_ => { queuedRan = true; return Task.CompletedTask; });
                var secondQueued = session.Run(_ => { queuedRan = true; return Task.FromResult(7); });
                var shutdown = session.DisposeAsync().AsTask();
                Assert.AreSame(shutdown, session.DisposeAsync().AsTask());
                await Assert.ThrowsAsync<OperationCanceledException>(() => queued.WaitAsync(Deadline, TestContext.CancellationToken));
                await Assert.ThrowsAsync<OperationCanceledException>(() => secondQueued.WaitAsync(Deadline, TestContext.CancellationToken));
                await Assert.ThrowsAsync<OperationCanceledException>(() => session.Run(_ => Task.CompletedTask));
                await Assert.ThrowsAsync<OperationCanceledException>(() => session.TrackStorage(() => Task.CompletedTask));
                Assert.IsFalse(queuedRan);
                Assert.IsFalse(shutdown.IsCompleted);
                resume.SetResult();
                await Task.WhenAll(running, shutdown).WaitAsync(Deadline, TestContext.CancellationToken);
                Assert.AreSame(shutdown, session.DisposeAsync().AsTask());
                await Assert.ThrowsAsync<OperationCanceledException>(() => session.Run(_ => Task.FromResult(1)));
            }
            finally
            {
                resume.TrySetResult();
                await running.WaitAsync(Deadline, TestContext.CancellationToken);
            }
        }

        [TestMethod]
        public async Task RunningFailureReachesCallerAndDoesNotPreventShutdown()
        {
            var entered = Signal();
            var resume = Signal();
            var failure = new IOException("synthetic failure");
            var running = session.Run(async _ =>
            {
                entered.SetResult();
                await resume.Task.WaitAsync(Deadline, TestContext.CancellationToken);
                throw failure;
            });
            try
            {
                await entered.Task.WaitAsync(Deadline, TestContext.CancellationToken);
                var shutdown = session.DisposeAsync().AsTask();
                Assert.IsFalse(shutdown.IsCompleted);
                resume.SetResult();
                var actual = await Assert.ThrowsExactlyAsync<IOException>(() => running.WaitAsync(Deadline, TestContext.CancellationToken));
                Assert.AreSame(failure, actual);
                await shutdown.WaitAsync(Deadline, TestContext.CancellationToken);
                await session.DisposeAsync();
            }
            finally
            {
                resume.TrySetResult();
                await Assert.ThrowsExactlyAsync<IOException>(() => running.WaitAsync(Deadline, TestContext.CancellationToken));
            }
        }

        [TestMethod]
        public async Task ShutdownWaitsForCleanupAfterNestedDatabaseWorkIsCanceled()
        {
            var staged = Signal();
            var resume = Signal();
            var cleaning = Signal();
            var finishCleanup = Signal();
            var path = Path.Combine(root, "synthetic-stage.txt");
            var operation = session.TrackStorage(async () =>
            {
                await File.WriteAllTextAsync(path, "staged", TestContext.CancellationToken);
                staged.SetResult();
                try
                {
                    await resume.Task.WaitAsync(Deadline, TestContext.CancellationToken);
                    await session.Run(_ => Task.CompletedTask);
                }
                finally
                {
                    cleaning.SetResult();
                    await finishCleanup.Task.WaitAsync(Deadline, TestContext.CancellationToken);
                    File.Delete(path);
                }
            });
            try
            {
                await staged.Task.WaitAsync(Deadline, TestContext.CancellationToken);
                var shutdown = session.DisposeAsync().AsTask();
                resume.SetResult();
                await cleaning.Task.WaitAsync(Deadline, TestContext.CancellationToken);
                Assert.IsTrue(File.Exists(path));
                Assert.IsFalse(shutdown.IsCompleted);
                finishCleanup.SetResult();
                await Assert.ThrowsAsync<OperationCanceledException>(() => operation.WaitAsync(Deadline, TestContext.CancellationToken));
                await shutdown.WaitAsync(Deadline, TestContext.CancellationToken);
                Assert.IsFalse(File.Exists(path));
            }
            finally
            {
                resume.TrySetResult();
                finishCleanup.TrySetResult();
                await Assert.ThrowsAsync<OperationCanceledException>(() => operation.WaitAsync(Deadline, TestContext.CancellationToken));
            }
        }

        [TestMethod]
        public async Task OperationFailuresPreserveNormalQueueAndReturnValues()
        {
            var failure = new InvalidOperationException("synthetic failure");
            Func<Task> fail = () => throw failure;
            var actual = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => session.TrackStorage(fail));
            Assert.AreSame(failure, actual);
            actual = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => session.Run(_ => fail()));
            Assert.AreSame(failure, actual);
            Assert.AreEqual(42, await session.Run(_ => Task.FromResult(42)).WaitAsync(Deadline, TestContext.CancellationToken));
        }

        [TestMethod]
        public async Task CancellationCallbackFailureIsReportedOnlyAfterRunningWriterAndCleanupFinish()
        {
            var faultedSession = new AppSession(root);
            var failure = new IOException("synthetic cancellation failure");
            using var registration = faultedSession.LifetimeToken.Register(() => throw failure);
            var entered = Signal();
            var finishWrite = Signal();
            var cleanupStarted = Signal();
            var finishCleanup = Signal();
            var path = Path.Combine(root, "instance.lock");
            using var instanceLock = OpenLock(path);
            var writePath = Path.Combine(root, "synthetic.txt");
            var operation = faultedSession.Run(async _ =>
            {
                entered.SetResult();
                try
                {
                    await finishWrite.Task.WaitAsync(Deadline, TestContext.CancellationToken);
                    await File.WriteAllTextAsync(writePath, "finished", TestContext.CancellationToken);
                }
                finally
                {
                    cleanupStarted.SetResult();
                    await finishCleanup.Task.WaitAsync(Deadline, TestContext.CancellationToken);
                }
            });
            try
            {
                await entered.Task.WaitAsync(Deadline, TestContext.CancellationToken);
                var shutdown = faultedSession.DisposeAsync().AsTask();
                Assert.IsFalse(shutdown.IsCompleted);
                Assert.ThrowsExactly<IOException>(() => { using var other = OpenLock(path); });
                finishWrite.SetResult();
                await cleanupStarted.Task.WaitAsync(Deadline, TestContext.CancellationToken);
                Assert.IsFalse(shutdown.IsCompleted);
                Assert.ThrowsExactly<IOException>(() => { using var other = OpenLock(path); });
                finishCleanup.SetResult();
                await operation.WaitAsync(Deadline, TestContext.CancellationToken);
                var actual = await Assert.ThrowsExactlyAsync<AggregateException>(() => shutdown.WaitAsync(Deadline, TestContext.CancellationToken));
                Assert.Contains(failure, actual.InnerExceptions);
                Assert.AreEqual("finished", await File.ReadAllTextAsync(writePath, TestContext.CancellationToken));
                await Assert.ThrowsAsync<OperationCanceledException>(() => faultedSession.Run(_ => Task.CompletedTask));
                instanceLock.Dispose();
                using var nextOwner = OpenLock(path);
            }
            finally
            {
                finishWrite.TrySetResult();
                finishCleanup.TrySetResult();
                await operation.WaitAsync(Deadline, TestContext.CancellationToken);
                await Assert.ThrowsExactlyAsync<AggregateException>(() => faultedSession.DisposeAsync().AsTask().WaitAsync(Deadline, TestContext.CancellationToken));
            }
        }

        [TestMethod]
        public async Task EmptySessionShutdownIsRepeatableAndRejectsFurtherStorageWork()
        {
            var first = session.DisposeAsync().AsTask();
            await first.WaitAsync(Deadline, TestContext.CancellationToken);
            Assert.AreSame(first, session.DisposeAsync().AsTask());
            await Assert.ThrowsAsync<OperationCanceledException>(() => session.TrackStorage(() => Task.FromResult(42)));
        }
    }
}

namespace Loikka_App.Services
{
    public sealed partial class AppSession
    {
        // Only the production operations partial is linked into this non-UI test project.
        internal AppSession(string root)
        {
            lifetimeToken = lifetime.Token;
            Database = new(root);
        }
    }
}
