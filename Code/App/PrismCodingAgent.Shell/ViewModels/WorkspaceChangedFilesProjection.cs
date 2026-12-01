using System;
using System.Collections.ObjectModel;
using System.Threading;
using AgentLib.Tools;
using PrismCodingAgent.CodingShell.Infrastructure;
using FileChange = AgentLib.Tools.WorkspaceFileChangeRecorder.FileChange;

namespace PrismCodingAgent.CodingShell.ViewModels;

internal sealed class WorkspaceChangedFilesProjection : IDisposable
{
    private static readonly StringComparison PathComparison = OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;

    private readonly WorkspaceFileChangeRecorder _recorder;
    private readonly ObservableCollection<FileChange> _changes = new();
    private int _position;
    private int _updateQueued;
    private bool _disposed;

    internal WorkspaceChangedFilesProjection(WorkspaceFileChangeRecorder recorder)
    {
        _recorder = recorder;
        Changes = new ReadOnlyObservableCollection<FileChange>(_changes);
        _recorder.Changed += OnChanged;
        QueueUpdate();
    }

    internal ReadOnlyObservableCollection<FileChange> Changes { get; }

    internal void Reset()
    {
        _recorder.Reset();
        _position = 0;
        if (_changes.Count > 0) _changes.Clear();
    }

    private void OnChanged(object? sender, EventArgs e) => QueueUpdate();

    private void QueueUpdate()
    {
        if (Interlocked.Exchange(ref _updateQueued, 1) == 0)
        {
            UiThreadDispatcher.Post(Update);
        }
    }

    private void Update()
    {
        Interlocked.Exchange(ref _updateQueued, 0);
        if (_disposed) return;

        var pendingChanges = _recorder.GetSnapshot(_position);
        _position += pendingChanges.Count;
        for (int i = 0; i < pendingChanges.Count; i++)
        {
            FileChange change = pendingChanges[i];
            int index = FindPath(change.FilePath);
            if (index < 0)
            {
                _changes.Insert(0, change);
                continue;
            }

            _changes[index] = change;
            if (index > 0) _changes.Move(index, 0);
        }
    }

    private int FindPath(string path)
    {
        for (int i = 0; i < _changes.Count; i++)
        {
            if (string.Equals(_changes[i].FilePath, path, PathComparison)) return i;
        }
        return -1;
    }

    public void Dispose()
    {
        _disposed = true;
        _recorder.Changed -= OnChanged;
    }
}
