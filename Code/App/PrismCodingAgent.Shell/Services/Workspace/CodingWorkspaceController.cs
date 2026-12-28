using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AgentLib;
using PrismCodingAgent.CodingShell.Localizations;

namespace PrismCodingAgent.CodingShell.Services.Workspace;

internal sealed record WorkspaceChangeResult
(
    string? PreviousPath,
    string? CurrentPath,
    bool Changed,
    string Message
);

internal sealed class CodingWorkspaceController
{
    private readonly IMainThreadDispatcher _mainThreadDispatcher;
    private readonly StringComparer _pathComparer;
    private readonly SemaphoreSlim _changeGate = new(1, 1);

    public CodingWorkspaceController(IMainThreadDispatcher mainThreadDispatcher)
        : this(mainThreadDispatcher, GetDefaultPathComparer())
    {
    }

    internal CodingWorkspaceController
    (
        IMainThreadDispatcher mainThreadDispatcher,
        StringComparer pathComparer
    )
    {
        ArgumentNullException.ThrowIfNull(mainThreadDispatcher);
        ArgumentNullException.ThrowIfNull(pathComparer);
        _mainThreadDispatcher = mainThreadDispatcher;
        _pathComparer = pathComparer;
    }

    internal event EventHandler? ChangingStateChanged;
    internal event EventHandler<WorkspaceChangeResult>? WorkspaceApplied;

    public string? NextRunWorkspacePath { get; private set; }
    public string StatusText { get; private set; } = Lang.Current.Workspace.Unset;
    public bool IsChangingWorkspace { get; private set; }

    public async Task<WorkspaceChangeResult> ChangeWorkspaceAsync
    (
        string? requestedPath,
        CancellationToken cancellationToken = default,
        bool validatePath = true
    )
    {
        await _changeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await PublishChangingStateAsync(true).ConfigureAwait(false);
            string? normalizedPath = NormalizePath(requestedPath);
            string? previousPath = NextRunWorkspacePath;
            bool changed = !_pathComparer.Equals(previousPath, normalizedPath);
            if (changed && validatePath && normalizedPath is not null && !Directory.Exists(normalizedPath))
            {
                throw new DirectoryNotFoundException(Lang.Format(Lang.Current.Workspace.Missing, normalizedPath));
            }

            var result = new WorkspaceChangeResult(previousPath, normalizedPath, changed, FormatWorkspaceStatus(normalizedPath));
            await _mainThreadDispatcher.InvokeAsync(() =>
            {
                NextRunWorkspacePath = result.CurrentPath;
                StatusText = result.Message;
                WorkspaceApplied?.Invoke(this, result);
                return Task.CompletedTask;
            }).ConfigureAwait(false);
            return result;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await PublishErrorAsync(exception.Message).ConfigureAwait(false);
            throw;
        }
        finally
        {
            try { await PublishChangingStateAsync(false).ConfigureAwait(false); }
            finally { _changeGate.Release(); }
        }
    }

    private static StringComparer GetDefaultPathComparer() =>
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private static string? NormalizePath(string? requestedPath) =>
        string.IsNullOrWhiteSpace(requestedPath) ? null : Path.GetFullPath(requestedPath.Trim());

    private static string FormatWorkspaceStatus(string? workspacePath) =>
        workspacePath is null ? Lang.Current.Workspace.Unset : Lang.Format(Lang.Current.Workspace.Path, workspacePath);

    private Task PublishErrorAsync(string message) =>
        _mainThreadDispatcher.InvokeAsync
        (() =>
            {
                StatusText = Lang.Format(Lang.Current.Workspace.Failed, message);
                return Task.CompletedTask;
            }
        );

    private Task PublishChangingStateAsync(bool isChangingWorkspace) =>
        _mainThreadDispatcher.InvokeAsync
        (() =>
            {
                IsChangingWorkspace = isChangingWorkspace;
                ChangingStateChanged?.Invoke(this, EventArgs.Empty);
                return Task.CompletedTask;
            }
        );
}