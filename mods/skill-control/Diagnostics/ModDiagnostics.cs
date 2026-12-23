using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace ShapeOfDreamsSkillControl
{
    internal sealed class ModDiagnostics : IDisposable
    {
        private readonly object _gate = new object();
        private readonly Queue<string> _pending = new Queue<string>();
        private StreamWriter _writer;
        private float _nextFlushTime;
        private long _sentMessages;
        private long _sentCharacters;
        private long _sentRows;
        private float _sentMilliseconds;
        private float _maxSendMilliseconds;
        private long _receivedMessages;
        private long _receivedCharacters;
        private long _receivedRows;
        private float _receivedMilliseconds;
        private float _maxReceiveMilliseconds;
        private int _remoteClients;
        private bool _disposed;

        public ModDiagnostics(string dataFolder)
        {
            try
            {
                string logFolder = Path.Combine(dataFolder, "logs");
                Directory.CreateDirectory(logFolder);
                PruneOldLogs(logFolder);
                string logPath = Path.Combine(
                    logFolder,
                    "session-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".log");
                FileStream stream = new FileStream(
                    logPath,
                    FileMode.Create,
                    FileAccess.Write,
                    FileShare.ReadWrite);
                _writer = new StreamWriter(stream, new UTF8Encoding(false));
                Application.logMessageReceivedThreaded += OnUnityLog;
                Enqueue("INFO", "Session diagnostics started. Game=" + Application.version);
            }
            catch
            {
                _writer = null;
            }
        }

        public void Update()
        {
            if (_disposed || _writer == null || Time.unscaledTime < _nextFlushTime)
            {
                return;
            }
            _nextFlushTime = Time.unscaledTime + 5f;
            WriteNetworkSummary();
            FlushPending();
        }

        public void SetRemoteClientCount(int count)
        {
            lock (_gate)
            {
                if (_disposed || _remoteClients == count)
                {
                    return;
                }
                _remoteClients = count;
                EnqueueLocked("NET", "Remote clients=" + count);
            }
        }

        public void RecordSyncSend(
            string kind,
            int payloadCharacters,
            int rows,
            float milliseconds,
            int remoteClients)
        {
            lock (_gate)
            {
                if (_disposed) return;
                _sentMessages++;
                _sentCharacters += Math.Max(0, payloadCharacters);
                _sentRows += Math.Max(0, rows);
                _sentMilliseconds += Math.Max(0f, milliseconds);
                _maxSendMilliseconds = Math.Max(_maxSendMilliseconds, milliseconds);
                _remoteClients = remoteClients;
                if (milliseconds >= 8f || payloadCharacters >= 20000)
                {
                    EnqueueLocked("NET", string.Format(
                        "Large {0} send: chars={1}, rows={2}, ms={3:0.00}, clients={4}",
                        kind,
                        payloadCharacters,
                        rows,
                        milliseconds,
                        remoteClients));
                }
            }
        }

        public void RecordSyncReceive(
            string kind,
            int payloadCharacters,
            int rows,
            float milliseconds)
        {
            lock (_gate)
            {
                if (_disposed) return;
                _receivedMessages++;
                _receivedCharacters += Math.Max(0, payloadCharacters);
                _receivedRows += Math.Max(0, rows);
                _receivedMilliseconds += Math.Max(0f, milliseconds);
                _maxReceiveMilliseconds = Math.Max(_maxReceiveMilliseconds, milliseconds);
                if (milliseconds >= 8f || payloadCharacters >= 20000)
                {
                    EnqueueLocked("NET", string.Format(
                        "Large {0} receive: chars={1}, rows={2}, ms={3:0.00}",
                        kind,
                        payloadCharacters,
                        rows,
                        milliseconds));
                }
            }
        }

        public void Dispose()
        {
            Application.logMessageReceivedThreaded -= OnUnityLog;
            lock (_gate)
            {
                if (_disposed)
                {
                    return;
                }
                WriteNetworkSummaryLocked();
                EnqueueLocked("INFO", "Session diagnostics stopped.");
                FlushPendingLocked();
                _disposed = true;
                if (_writer != null)
                {
                    try
                    {
                        _writer.Dispose();
                    }
                    catch
                    {
                    }
                    _writer = null;
                }
            }
        }

        private void OnUnityLog(string condition, string stackTrace, LogType type)
        {
            bool isOwnMessage = !string.IsNullOrEmpty(condition)
                && condition.IndexOf(
                    "[ShapeOfDreamsSkillControl]",
                    StringComparison.Ordinal) >= 0;
            if (!isOwnMessage
                && type != LogType.Warning
                && type != LogType.Error
                && type != LogType.Assert
                && type != LogType.Exception)
            {
                return;
            }

            string message = condition ?? string.Empty;
            if ((type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                && !string.IsNullOrEmpty(stackTrace))
            {
                message += Environment.NewLine + stackTrace;
            }
            Enqueue(type.ToString().ToUpperInvariant(), message);
        }

        private void WriteNetworkSummary()
        {
            lock (_gate)
            {
                if (_disposed) return;
                WriteNetworkSummaryLocked();
            }
        }

        private void WriteNetworkSummaryLocked()
        {
            if (_sentMessages == 0 && _receivedMessages == 0)
            {
                return;
            }
            float averageSend = _sentMessages == 0
                ? 0f
                : _sentMilliseconds / _sentMessages;
            float averageReceive = _receivedMessages == 0
                ? 0f
                : _receivedMilliseconds / _receivedMessages;
            EnqueueLocked("NET", string.Format(
                "Sync summary: clients={0}; sent={1}, chars={2}, rows={3}, avgMs={4:0.00}, maxMs={5:0.00}; received={6}, chars={7}, rows={8}, avgMs={9:0.00}, maxMs={10:0.00}",
                _remoteClients,
                _sentMessages,
                _sentCharacters,
                _sentRows,
                averageSend,
                _maxSendMilliseconds,
                _receivedMessages,
                _receivedCharacters,
                _receivedRows,
                averageReceive,
                _maxReceiveMilliseconds));
            _sentMessages = 0;
            _sentCharacters = 0;
            _sentRows = 0;
            _sentMilliseconds = 0f;
            _maxSendMilliseconds = 0f;
            _receivedMessages = 0;
            _receivedCharacters = 0;
            _receivedRows = 0;
            _receivedMilliseconds = 0f;
            _maxReceiveMilliseconds = 0f;
        }

        private void Enqueue(string category, string message)
        {
            lock (_gate)
            {
                if (_disposed) return;
                EnqueueLocked(category, message);
            }
        }

        private void EnqueueLocked(string category, string message)
        {
            while (_pending.Count >= 500)
            {
                _pending.Dequeue();
            }
            _pending.Enqueue(string.Format(
                "{0:yyyy-MM-dd HH:mm:ss.fff} [{1}] {2}",
                DateTime.Now,
                category,
                message ?? string.Empty));
        }

        private void FlushPending()
        {
            lock (_gate)
            {
                if (_disposed) return;
                FlushPendingLocked();
            }
        }

        private void FlushPendingLocked()
        {
            if (_writer == null || _pending.Count == 0)
            {
                return;
            }
            try
            {
                while (_pending.Count > 0)
                {
                    _writer.WriteLine(_pending.Dequeue());
                }
                _writer.Flush();
            }
            catch
            {
                _pending.Clear();
                try
                {
                    _writer.Dispose();
                }
                catch
                {
                }
                _writer = null;
            }
        }

        private static void PruneOldLogs(string folder)
        {
            try
            {
                string[] files = Directory.GetFiles(folder, "session-*.log");
                Array.Sort(files, delegate(string left, string right)
                {
                    return File.GetLastWriteTimeUtc(right).CompareTo(File.GetLastWriteTimeUtc(left));
                });
                for (int i = 8; i < files.Length; i++)
                {
                    File.Delete(files[i]);
                }
            }
            catch
            {
            }
        }
    }
}
