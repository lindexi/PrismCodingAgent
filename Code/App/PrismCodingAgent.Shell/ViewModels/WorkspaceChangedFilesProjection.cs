using System;
using System.Collections.ObjectModel;
using System.Threading;
using AgentLib.Tools;
using PrismCodingAgent.CodingShell.Infrastructure;
using FileChange = AgentLib.Tools.WorkspaceFileChangeRecorder.FileChange;

namespace PrismCodingAgent.CodingShell.ViewModels;

internal sealed class WorkspaceChangedFilesProjection : IDisposable
{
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
        foreach (FileChange change in pendingChanges)
        {
            _changes.Add(change);
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _recorder.Changed -= OnChanged;
    }
}
