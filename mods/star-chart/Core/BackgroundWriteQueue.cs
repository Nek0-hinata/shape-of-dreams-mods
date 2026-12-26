using System;
using System.Collections.Generic;
using System.Threading;

namespace ShapeOfDreamsStarChart.Core
{
    /// <summary>
    /// Deterministic single-worker FIFO async I/O queue (zero Task/BlockingCollection dependencies).
    /// Guarantees ordered atomic writes with zero frame hitching on the Unity main thread.
    /// </summary>
    public sealed class BackgroundWriteQueue : IDisposable
    {
        private sealed class WorkItem
        {
            public Action Work;
            public Action<Exception> OnError;
        }

        private readonly object _sync = new object();
        private readonly Queue<WorkItem> _queue = new Queue<WorkItem>();
        private readonly AutoResetEvent _signal = new AutoResetEvent(false);
        private readonly ManualResetEvent _idle = new ManualResetEvent(true);
        private readonly Thread _worker;
        private bool _stopping;
        private bool _disposed;
        private int _inFlight;

        public BackgroundWriteQueue(string threadName)
        {
            _worker = new Thread(WorkerLoop);
            _worker.IsBackground = true;
            _worker.Name = string.IsNullOrEmpty(threadName) ? "StarChartIO" : threadName;
            _worker.Start();
        }

        public int PendingCount
        {
            get
            {
                lock (_sync)
                {
                    return _queue.Count + _inFlight;
                }
            }
        }

        public void Enqueue(Action work, Action<Exception> onError)
        {
            if (work == null) return;
            lock (_sync)
            {
                if (_stopping || _disposed) return;
                WorkItem item = new WorkItem();
                item.Work = work;
                item.OnError = onError;
                _queue.Enqueue(item);
                _idle.Reset();
            }
            _signal.Set();
        }

        public bool Flush(int timeoutMs)
        {
            if (_disposed) return true;
            return _idle.WaitOne(timeoutMs);
        }

        private void WorkerLoop()
        {
            while (true)
            {
                WorkItem item = null;
                lock (_sync)
                {
                    if (_queue.Count > 0)
                    {
                        item = _queue.Dequeue();
                        _inFlight = 1;
                    }
                    else
                    {
                        _inFlight = 0;
                        _idle.Set();
                        if (_stopping) return;
                    }
                }

                if (item == null)
                {
                    _signal.WaitOne();
                    continue;
                }

                try
                {
                    item.Work();
                }
                catch (Exception ex)
                {
                    if (item.OnError != null)
                    {
                        try { item.OnError(ex); } catch { }
                    }
                }
                finally
                {
                    lock (_sync)
                    {
                        _inFlight = 0;
                        if (_queue.Count == 0) _idle.Set();
                    }
                }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            lock (_sync)
            {
                _stopping = true;
            }
            _signal.Set();
            try
            {
                _worker.Join(3000);
            }
            catch
            {
            }
            _disposed = true;
            try { _signal.Close(); } catch { }
            try { _idle.Close(); } catch { }
        }
    }
}
