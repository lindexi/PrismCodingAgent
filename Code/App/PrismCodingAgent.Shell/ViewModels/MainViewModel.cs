using AgentLib.Logging.Sessions;
using PrismCodingAgent.CodingShell.Services.Applications;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using DotNetCampus.Localizations;
using PrismCodingAgent.CodingShell.Abilities;
using PrismCodingAgent.CodingShell.Infrastructure;
using PrismCodingAgent.CodingShell.Localizations;
using PrismCodingAgent.CodingShell.Services.Settings;
using PrismCodingAgent.CodingShell.Services.WorkTasks;

namespace PrismCodingAgent.CodingShell.ViewModels;

/// <summary>组合独立工作任务与常驻导航。</summary>
public sealed class MainViewModel : ViewModelBase, IAsyncDisposable
{
    private readonly SettingsViewModel? _settingsViewModel;
    private readonly CodingAgentApplication? _application;
    private readonly ObservableCollection<WorkTaskItemViewModel> _workTasks = [];
    private readonly ObservableCollection<WorkTaskInfo> _archivedWorkTasks = [];
    internal CodingAgentApplication Application => _application ?? throw new InvalidOperationException("Design-time view has no application.");
    private readonly AbilityCatalog? _abilityCatalog;
    private readonly CodingChatRoomPaths? _paths;
    private WorkTaskItemViewModel _activeWorkTask;
    private string? _errorMessage;
    private bool _isSettingsOpen;
    private bool _isHistoryOpen;
    private bool _isArchiveOpen;
    private bool _isDisposed;
    private bool _isSwitchingWorkTask;
    private string _workTaskSearchText = string.Empty;

    /// <summary>创建未连接模型的设计期界面。</summary>
    public MainViewModel()
        : this([CreatePlaceholderTask()])
    {
    }

    private MainViewModel
    (
        IReadOnlyList<WorkTaskItemViewModel> tasks,
        CodingAgentApplication? application = null,
        AbilityCatalog? abilityCatalog = null,
        string? initialMessage = null
    )
    {
        ArgumentNullException.ThrowIfNull(tasks);
        if (tasks.Count == 0)
        {
            throw new ArgumentException("至少需要一个工作任务。", nameof(tasks));
        }

        _application = application;
        if (application is not null)
        {
            _settingsViewModel = new SettingsViewModel(application, CloseNavigationPages);
            ((INotifyCollectionChanged)application.WorkTasks).CollectionChanged += OnDirectoryChanged;
        }
        WorkTasks = new(_workTasks);
        ArchivedWorkTasks = new(_archivedWorkTasks);
        _abilityCatalog = abilityCatalog;
        _paths = application?.Paths;
        _errorMessage = initialMessage;
        _activeWorkTask = tasks[0];
        _activeWorkTask.IsActive = true;

        foreach (WorkTaskItemViewModel task in tasks)
        {
            _workTasks.Add(task);
            AttachTask(task);
        }

        if (application is not null)
        {
            foreach (var task in application.WorkTasks.Where(task => task.Info.IsArchived)) AddArchivedTask(task);
        }

        RefreshWorkTaskFilter();

        OpenSettingsCommand = new SimpleAsyncCommand
        (
            OpenSettingsAsync, () => _settingsViewModel is not null,
            exceptionHandler: HandleCommandException
        );
        OpenHistoryCommand = new SimpleAsyncCommand
        (
            () => OpenHistoryAsync(false), allowConcurrentExecutions: true,
            exceptionHandler: HandleCommandException
        );
        OpenTaskHistoryCommand = new SimpleAsyncCommand
        (
            () => OpenHistoryAsync(true), allowConcurrentExecutions: true,
            exceptionHandler: HandleCommandException
        );
        OrganizeHistoryCommand = new SimpleAsyncCommand
        (
            OrganizeHistoryAsync, () => ActiveWorkTask.Runtime is not null,
            exceptionHandler: HandleCommandException
        );
        OpenLogDirectoryCommand = new SimpleCommand(OpenLogDirectory, () => ActiveWorkTask.Runtime is not null);
        OpenArchiveCommand = new SimpleCommand(OpenArchive);
        CloseHistoryCommand = new SimpleCommand(CloseNavigationPages);
        OpenSessionCommand = new SimpleAsyncCommand<SessionItemViewModel>
        (
            OpenSessionAsync,
            item => item is not null && SessionListViewModel.CanChangeSession,
            HandleCommandException
        );
        CreateWorkTaskCommand = new SimpleAsyncCommand
        (
            CreateAndSelectWorkTaskAsync, () => CanChangeWorkTasks && _application is not null,
            exceptionHandler: HandleCommandException
        );
        ActivateWorkTaskCommand = new SimpleAsyncCommand<WorkTaskItemViewModel>
        (
            ActivateAsync,
            task => CanChangeWorkTasks && task is not null && WorkTasks.Contains(task),
            HandleCommandException
        );
        RenameWorkTaskCommand = new SimpleCommand<WorkTaskItemViewModel>(StartRenamingTask);
        PinWorkTaskCommand = new SimpleAsyncCommand<WorkTaskItemViewModel>
        (
            MoveTaskToTopAsync,
            task => CanChangeWorkTasks && task is not null && WorkTasks.Contains(task),
            HandleCommandException
        );
        SaveWorkTaskNameCommand = new SimpleAsyncCommand<WorkTaskItemViewModel>
        (
            SaveTaskNameAsync,
            task => CanChangeWorkTasks && task is not null && WorkTasks.Contains(task)
                && !string.IsNullOrWhiteSpace(task.EditedDisplayName),
            HandleCommandException
        );
        SaveWorkTaskAgentCommand = new SimpleAsyncCommand<WorkTaskItemViewModel>
        (
            SaveWorkTaskAgentAsync,
            exceptionHandler: HandleCommandException
        );
        ArchiveWorkTaskCommand = new SimpleAsyncCommand<WorkTaskItemViewModel>
        (
            task => task?.WorkTask.ArchiveAsync() ?? Task.CompletedTask,
            CanRemoveActiveTask,
            HandleCommandException
        );
        DeleteWorkTaskCommand = new SimpleAsyncCommand<WorkTaskItemViewModel>
        (
            task => task is null ? Task.CompletedTask : Application.DeleteAsync(task.WorkTask),
            CanRemoveActiveTask,
            HandleCommandException
        );
        RestoreWorkTaskCommand = new SimpleAsyncCommand<WorkTaskInfo>
        (
            RestoreAndSelectWorkTaskAsync,
            item => CanChangeWorkTasks && item is not null && ArchivedWorkTasks.Contains(item),
            HandleCommandException
        );
        DeleteArchivedWorkTaskCommand = new SimpleAsyncCommand<WorkTaskInfo>
        (
            item => item is not null && Application.Find(item.Id) is { } task ? Application.DeleteAsync(task) : Task.CompletedTask,
            item => CanChangeWorkTasks && item is not null && ArchivedWorkTasks.Contains(item),
            HandleCommandException
        );
    }

    internal static MainViewModel Create(CodingAgentApplication application, AbilityCatalog abilities, string? message = null)
    {
        var tasks = application.WorkTasks.Where(task => !task.Info.IsArchived)
            .Select(task => new WorkTaskItemViewModel(task, abilities)).ToArray();
        return new MainViewModel(tasks, application, abilities, message);
    }

    internal static MainViewModel CreateForTests
    (
        SessionListViewModel sessions,
        ChatViewModel chat
    )
    {
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(chat);
        var record = new WorkTaskInfo { Id = Guid.NewGuid(), DisplayName = GetTaskName(1) };
        return new MainViewModel([new WorkTaskItemViewModel(record, chat, sessions)]);
    }

    internal static MainViewModel CreateForTests(params WorkTaskItemViewModel[] tasks)
        => new(tasks);

    /// <summary>获取应用级的收藏提示词文件。</summary>
    public FileInfo? PromptsFile => _paths?.PromptsFile;

    /// <summary>获取工作任务列表。</summary>
    public ReadOnlyObservableCollection<WorkTaskItemViewModel> WorkTasks { get; }

    /// <summary>获取已存档工作任务。</summary>
    public ReadOnlyObservableCollection<WorkTaskInfo> ArchivedWorkTasks { get; }


    internal WorkTaskItemViewModel? FindActiveWorkTask(Guid id) => WorkTasks.FirstOrDefault(task => task.Id == id);

    /// <summary>获取与侧栏搜索匹配的活动任务。</summary>
    public ObservableCollection<WorkTaskItemViewModel> FilteredWorkTasks { get; } = [];

    /// <summary>获取与侧栏搜索匹配的存档任务。</summary>
    public ObservableCollection<WorkTaskInfo> FilteredArchivedWorkTasks { get; } = [];

    /// <summary>获取或设置侧栏任务搜索文本。</summary>
    public string WorkTaskSearchText
    {
        get => _workTaskSearchText;
        set
        {
            if (SetField(ref _workTaskSearchText, value ?? string.Empty))
            {
                RefreshWorkTaskFilter();
            }
        }
    }

    /// <summary>获取搜索结果中是否包含存档任务。</summary>
    public bool HasFilteredArchivedWorkTasks => FilteredArchivedWorkTasks.Count > 0;

    /// <summary>获取侧栏搜索结果是否为空。</summary>
    public bool IsWorkTaskSearchEmpty => FilteredWorkTasks.Count == 0 && FilteredArchivedWorkTasks.Count == 0;

    /// <summary>获取存档列表是否为空。</summary>
    public bool IsArchiveEmpty => ArchivedWorkTasks.Count == 0;

    /// <summary>获取当前任务。</summary>
    public WorkTaskItemViewModel ActiveWorkTask => _activeWorkTask;

    /// <summary>获取当前任务聊天。</summary>
    public ChatViewModel ChatViewModel => _activeWorkTask.Chat;

    /// <summary>获取当前历史页面。</summary>
    public SessionListViewModel SessionListViewModel => _activeWorkTask.Sessions;

    /// <summary>获取全局设置。</summary>
    public SettingsViewModel? SettingsViewModel => _settingsViewModel;

    internal Task InitializeSettingsAsync() => _settingsViewModel?.LoadAsync() ?? Task.CompletedTask;

    /// <summary>获取任务操作错误。</summary>
    public string? ErrorMessage
    {
        get => _errorMessage;
        private set
        {
            if (SetField(ref _errorMessage, value))
            {
                OnPropertyChanged(nameof(HasErrorMessage));
            }
        }
    }

    /// <summary>获取是否存在任务操作错误。</summary>
    public bool HasErrorMessage => !string.IsNullOrWhiteSpace(ErrorMessage);

    /// <summary>获取聊天页可见性。</summary>
    public bool IsChatOpen => !IsHistoryOpen && !IsArchiveOpen && !IsSettingsOpen;

    /// <summary>获取历史页可见性。</summary>
    public bool IsHistoryOpen
    {
        get => _isHistoryOpen;
        private set
        {
            if (SetField(ref _isHistoryOpen, value)) OnPropertyChanged(nameof(IsChatOpen));
        }
    }

    /// <summary>获取存档页可见性。</summary>
    public bool IsArchiveOpen
    {
        get => _isArchiveOpen;
        private set
        {
            if (SetField(ref _isArchiveOpen, value)) OnPropertyChanged(nameof(IsChatOpen));
        }
    }

    /// <summary>获取设置页可见性。</summary>
    public bool IsSettingsOpen
    {
        get => _isSettingsOpen;
        private set
        {
            if (SetField(ref _isSettingsOpen, value)) OnPropertyChanged(nameof(IsChatOpen));
        }
    }

    /// <summary>新建独立任务。</summary>
    public ICommand CreateWorkTaskCommand { get; }

    /// <summary>切换任务而不停止后台执行。</summary>
    public ICommand ActivateWorkTaskCommand { get; }

    /// <summary>编辑任务名。</summary>
    public ICommand RenameWorkTaskCommand { get; }

    /// <summary>将工作任务移到列表顶部并保存顺序。</summary>
    public ICommand PinWorkTaskCommand { get; }

    /// <summary>确认任务名称并退出编辑。</summary>
    public ICommand SaveWorkTaskNameCommand { get; }

    /// <summary>保存工作任务项的智能体配置。</summary>
    public ICommand SaveWorkTaskAgentCommand { get; }

    /// <summary>将空闲任务移入存档。</summary>
    public ICommand ArchiveWorkTaskCommand { get; }

    /// <summary>删除空闲任务，不删除历史文件。</summary>
    public ICommand DeleteWorkTaskCommand { get; }

    /// <summary>打开存档页面。</summary>
    public ICommand OpenArchiveCommand { get; }

    /// <summary>从存档恢复工作任务。</summary>
    public ICommand RestoreWorkTaskCommand { get; }

    /// <summary>永久删除存档工作任务记录。</summary>
    public ICommand DeleteArchivedWorkTaskCommand { get; }

    /// <summary>打开全部历史。</summary>
    public ICommand OpenHistoryCommand { get; }

    /// <summary>按任务标识打开历史。</summary>
    public ICommand OpenTaskHistoryCommand { get; }

    /// <summary>使用系统文件管理器打开日志目录。</summary>
    public ICommand OpenLogDirectoryCommand { get; }

    /// <summary>返回聊天。</summary>
    public ICommand CloseHistoryCommand { get; }

    /// <summary>在当前工作任务中打开历史会话。</summary>
    public ICommand OpenSessionCommand { get; }

    /// <summary>打开设置。</summary>
    public ICommand OpenSettingsCommand { get; }

    private static WorkTaskItemViewModel CreatePlaceholderTask()
        => new(new WorkTaskInfo { Id = Guid.NewGuid(), DisplayName = GetTaskName(1) }, new ChatViewModel(), new SessionListViewModel());

    private static string GetTaskName(int number)
        => $"{Lang.Current.WorkTask.Title} {number}";

    private static void StartRenamingTask(WorkTaskItemViewModel? task)
    {
        if (task is null) return;
        task.EditedDisplayName = task.DisplayName;
        task.IsEditing = true;
    }

    private void AttachTask(WorkTaskItemViewModel task)
    {
        task.CommandAvailabilityChanged += OnTaskCommandsChanged;
        task.Renamed += OnSearchCriteriaChanged;
        task.Chat.WorkspaceChanged += OnSearchCriteriaChanged;
        task.Chat.SelectionFailed += OnSelectionFailed;
        task.Sessions.CanChangeSessionChanged += OnSessionAvailabilityChanged;
    }

    private void Unsubscribe(WorkTaskItemViewModel task)
    {
        task.CommandAvailabilityChanged -= OnTaskCommandsChanged;
        task.Renamed -= OnSearchCriteriaChanged;
        task.Chat.WorkspaceChanged -= OnSearchCriteriaChanged;
        task.Chat.SelectionFailed -= OnSelectionFailed;
        task.Sessions.CanChangeSessionChanged -= OnSessionAvailabilityChanged;
        task.Detach();
    }

    private void OnSessionAvailabilityChanged(object? sender, EventArgs e)
    {
        if (ReferenceEquals(sender, ActiveWorkTask.Sessions))
        {
            (OpenSessionCommand as SimpleAsyncCommand<SessionItemViewModel>)?.RaiseCanExecuteChanged();
        }
    }

    private void OnTaskCommandsChanged(object? sender, EventArgs e)
    {
        RaiseRemoveTaskCanExecuteChanged();
        (SaveWorkTaskNameCommand as SimpleAsyncCommand<WorkTaskItemViewModel>)?.RaiseCanExecuteChanged();
    }

    private void OnSelectionFailed(object? sender, Exception error) =>
        ReportError(Lang.Format(Lang.Current.WorkTask.SaveFailed, error.Message), error);

    private void OnSearchCriteriaChanged(object? sender, EventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(WorkTaskSearchText)) RefreshWorkTaskFilter();
    }

    private async Task ActivateAsync(WorkTaskItemViewModel? task)
    {
        if (task is null || _isDisposed) return;
        _isSwitchingWorkTask = true;
        try
        {
            RaiseTaskCommandCanExecuteChanged();
            await task.RestorePendingSessionAsync();
            if (!_isDisposed && WorkTasks.Contains(task)) SelectTask(task);
        }
        finally
        {
            _isSwitchingWorkTask = false;
            RaiseTaskCommandCanExecuteChanged();
        }
    }

    private void SelectTask(WorkTaskItemViewModel task)
    {
        _activeWorkTask.IsActive = false;
        _activeWorkTask = task;
        task.IsActive = true;
        CloseNavigationPages();
        OnPropertyChanged(nameof(ActiveWorkTask));
        OnPropertyChanged(nameof(ChatViewModel));
        OnPropertyChanged(nameof(SessionListViewModel));
        (OpenSessionCommand as SimpleAsyncCommand<SessionItemViewModel>)?.RaiseCanExecuteChanged();
        (OpenLogDirectoryCommand as SimpleCommand)?.RaiseCanExecuteChanged();
    }

    private async Task OpenSessionAsync(SessionItemViewModel? item)
    {
        WorkTaskItemViewModel activeTask = ActiveWorkTask;
        if (await activeTask.Sessions.OpenSessionAsync(item).ConfigureAwait(true))
        {
            CloseNavigationPages();
        }
    }

    private bool CanChangeWorkTasks => !_isDisposed && !_isSwitchingWorkTask;

    private bool CanRemoveActiveTask(WorkTaskItemViewModel? task) => CanChangeWorkTasks && task is not null
        && WorkTasks.Contains(task) && !task.IsWorking && _application is not null && Application.CanRemove(task.WorkTask);

    private void RaiseTaskCommandCanExecuteChanged()
    {
        (ActivateWorkTaskCommand as SimpleAsyncCommand<WorkTaskItemViewModel>)?.RaiseCanExecuteChanged();
        (CreateWorkTaskCommand as SimpleAsyncCommand)?.RaiseCanExecuteChanged();
        (SaveWorkTaskNameCommand as SimpleAsyncCommand<WorkTaskItemViewModel>)?.RaiseCanExecuteChanged();
        (PinWorkTaskCommand as SimpleAsyncCommand<WorkTaskItemViewModel>)?.RaiseCanExecuteChanged();
        (RestoreWorkTaskCommand as SimpleAsyncCommand<WorkTaskInfo>)?.RaiseCanExecuteChanged();
        (DeleteArchivedWorkTaskCommand as SimpleAsyncCommand<WorkTaskInfo>)?.RaiseCanExecuteChanged();
        RaiseRemoveTaskCanExecuteChanged();
    }

    private void RaiseRemoveTaskCanExecuteChanged()
    {
        (ArchiveWorkTaskCommand as SimpleAsyncCommand<WorkTaskItemViewModel>)?.RaiseCanExecuteChanged();
        (DeleteWorkTaskCommand as SimpleAsyncCommand<WorkTaskItemViewModel>)?.RaiseCanExecuteChanged();
    }

    private async Task CreateAndSelectWorkTaskAsync()
    {
        ErrorMessage = null;
        var task = await Application.CreateWorkTaskAsync();
        await ActivateSavedTaskAsync(task);
    }

    private Task ActivateSavedTaskAsync(CodingAgentWorkTask task)
    {
        if (_isDisposed) return Task.CompletedTask;
        var view = FindActiveWorkTask(task.Id);
        if (view is not null) return ActivateAsync(view);
        ReportError(Lang.Current.Failure.Activation, new InvalidOperationException($"No active view for work task {task.Id}."));
        return Task.CompletedTask;
    }

    private Task SaveWorkTaskAgentAsync(WorkTaskItemViewModel? task) =>
        task?.WorkTask.SaveAgentAsync(task.EditedWorkTaskAgent) ?? Task.CompletedTask;

    private async Task SaveTaskNameAsync(WorkTaskItemViewModel? task)
    {
        if (task is null) return;
        ErrorMessage = null;
        task.IsEditing = false;
        await task.WorkTask.RenameAsync(task.EditedDisplayName);
    }

    private Task MoveTaskToTopAsync(WorkTaskItemViewModel? task) =>
        task is null ? Task.CompletedTask : Application.MoveToTopAsync(task.WorkTask);

    private async Task RestoreAndSelectWorkTaskAsync(WorkTaskInfo? item)
    {
        if (item is null) return;
        ErrorMessage = null;
        var task = Application.Find(item.Id) ?? throw new InvalidOperationException($"Cannot restore missing work task {item.Id}.");
        await task.RestoreAsync();
        await ActivateSavedTaskAsync(task);
    }

    private void AddArchivedTask(CodingAgentWorkTask task)
    {
        _archivedWorkTasks.Add(task.Info);
        task.InfoChanged += OnArchivedTaskChanged;
    }

    private void OnArchivedTaskChanged(object? sender, WorkTaskInfo info)
    {
        var previous = ArchivedWorkTasks.FirstOrDefault(item => item.Id == info.Id);
        if (previous is null || previous == info) return;
        _archivedWorkTasks[_archivedWorkTasks.IndexOf(previous)] = info;
        if (!string.IsNullOrWhiteSpace(WorkTaskSearchText)) RefreshWorkTaskFilter();
    }

    private void OnDirectoryChanged(object? sender, NotifyCollectionChangedEventArgs args)
    {
        var task = (CodingAgentWorkTask)(args.NewItems ?? args.OldItems)![0]!;
        try { UpdateDirectory(task, args.Action == NotifyCollectionChangedAction.Remove, args.NewStartingIndex); }
        catch (Exception error)
        {
            ReportError(Lang.Format(Lang.Current.WorkTask.UpdateFailed, task.Info.DisplayName),
                new InvalidOperationException($"Cannot display {args.Action} for work task {task.Id}.", error));
            try { ReconcileDirectory(); }
            catch (Exception refreshError)
            {
                Application.ProcessLogger.LogDiagnostic("[MainViewModel][ReconcileDirectory]",
                    $"WorkTaskId={task.Id}; Action={args.Action}", refreshError);
            }
        }
    }

    private void ReconcileDirectory()
    {
        var tasks = Application.WorkTasks;
        foreach (var view in _workTasks.ToArray())
        {
            if (tasks.Contains(view.WorkTask) && view.WorkTask.Runtime == view.Runtime) continue;
            _workTasks.Remove(view);
            DisposeTaskView(view);
        }
        _archivedWorkTasks.Clear();
        for (int index = 0; index < tasks.Count; index++)
        {
            var task = tasks[index];
            task.InfoChanged -= OnArchivedTaskChanged;
            if (task.Info.IsArchived) AddArchivedTask(task);
            else UpdateActiveTask(task, index);
        }
        if (!_workTasks.Contains(ActiveWorkTask)) SelectReplacement(_workTasks[0]);
        RefreshDirectoryCommands();
    }

    private void UpdateDirectory(CodingAgentWorkTask task, bool removed, int index)
    {
        var active = FindActiveWorkTask(task.Id);
        var archived = ArchivedWorkTasks.FirstOrDefault(item => item.Id == task.Id);
        if (archived is not null)
        {
            task.InfoChanged -= OnArchivedTaskChanged;
            _archivedWorkTasks.Remove(archived);
        }
        if (removed || task.Info.IsArchived)
        {
            if (active is not null)
            {
                try { _workTasks.Remove(active); }
                finally { DisposeTaskView(active); }
                if (active == ActiveWorkTask) SelectReplacement(_workTasks[0]);
            }
            if (!removed) AddArchivedTask(task);
        }
        else UpdateActiveTask(task, index);
        RefreshDirectoryCommands();
    }

    private void UpdateActiveTask(CodingAgentWorkTask task, int index)
    {
        if (FindActiveWorkTask(task.Id) is { } active)
        {
            int current = _workTasks.IndexOf(active);
            if (current != index) _workTasks.Move(current, index);
            return;
        }
        var view = new WorkTaskItemViewModel(task, _abilityCatalog);
        AttachTask(view);
        _workTasks.Insert(index, view);
    }

    private void RefreshDirectoryCommands()
    {
        OnPropertyChanged(nameof(IsArchiveEmpty));
        RefreshWorkTaskFilter();
        RaiseTaskCommandCanExecuteChanged();
    }

    private async void SelectReplacement(WorkTaskItemViewModel task)
    {
        try
        {
            SelectTask(task);
            await task.RestorePendingSessionAsync();
        }
        catch (Exception error) { HandleCommandException(error); }
    }

    private void RefreshWorkTaskFilter()
    {
        string searchText = WorkTaskSearchText.Trim();
        FilteredWorkTasks.Clear();
        FilteredArchivedWorkTasks.Clear();

        foreach (WorkTaskItemViewModel task in WorkTasks.Where
                 (task => MatchesWorkTaskSearch
                     (task.DisplayName, task.Chat.NextRunWorkspacePath, searchText)
                 ))
        {
            FilteredWorkTasks.Add(task);
        }

        if (!string.IsNullOrWhiteSpace(searchText))
        {
            foreach (var task in ArchivedWorkTasks.Where
                     (task => MatchesWorkTaskSearch
                         (task.DisplayName, task.WorkspacePath, searchText)
                     ))
            {
                FilteredArchivedWorkTasks.Add(task);
            }
        }

        OnPropertyChanged(nameof(HasFilteredArchivedWorkTasks));
        OnPropertyChanged(nameof(IsWorkTaskSearchEmpty));
    }

    private static bool MatchesWorkTaskSearch(string displayName, string? workspacePath, string searchText)
        => string.IsNullOrWhiteSpace(searchText)
           || displayName.Contains(searchText, StringComparison.CurrentCultureIgnoreCase)
           || (workspacePath?.Contains(searchText, StringComparison.CurrentCultureIgnoreCase) ?? false);

    /// <summary>整理全部持久化历史会话。</summary>
    public ICommand OrganizeHistoryCommand { get; }

    private string? _historyOrganizationResult;

    /// <summary>历史整理结果。</summary>
    public string? HistoryOrganizationResult
    {
        get => _historyOrganizationResult;
        private set => SetField(ref _historyOrganizationResult, value);
    }

    private async Task OrganizeHistoryAsync()
    {
        if (ActiveWorkTask.Runtime is not { } runtime) return;
        HistoryOrganizationResult = Lang.Current.History.Organizing;
        try
        {
            var store = new AgentLib.Logging.Sessions.FileCopilotChatSessionStore
                (runtime.Paths.SessionDirectory.FullName);
            var result = await store.OrganizeAsync().ConfigureAwait(true);
            HistoryOrganizationResult = Localizations.Lang.Format
                (Lang.Current.History.Organized, result.Upgraded, result.Compressed);
        }
        catch (Exception exception)
        {
            HistoryOrganizationResult = Lang.Current.History.OrganizeFailed;
            Application.ProcessLogger.LogDiagnostic("[History][Organize]",
                $"SessionDirectory={runtime.Paths.SessionDirectory.FullName}", exception);
        }
    }

    private void OpenLogDirectory()
    {
        string? logDirectory = ActiveWorkTask.Runtime?.Paths.LogDirectory;
        if (string.IsNullOrWhiteSpace(logDirectory)) return;

        try
        {
            Directory.CreateDirectory(logDirectory);
            Guid sessionId = ChatViewModel.CurrentSessionId;
            string? sessionLogFile = sessionId == Guid.Empty
                ? null
                : Directory.EnumerateFiles
                        (logDirectory, $"*{sessionId:N}*.log", SearchOption.AllDirectories)
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .FirstOrDefault();
            using Process? process = Process.Start
            (
                new ProcessStartInfo
                {
                    FileName = sessionLogFile ?? logDirectory,
                    UseShellExecute = true,
                }
            );
            ErrorMessage = null;
        }
        catch (Exception exception)
        {
            ReportError(Localizations.Lang.Format(Lang.Current.Session.LogOpenFailed, exception.Message), exception);
        }
    }

    private async Task OpenHistoryAsync(bool filterByTask)
    {
        SessionListViewModel sessions = SessionListViewModel;
        sessions.SearchText = filterByTask ? ActiveWorkTask.Id.ToString() : string.Empty;
        IsArchiveOpen = false;
        IsSettingsOpen = false;
        IsHistoryOpen = true;
        await sessions.LoadAsync().ConfigureAwait(true);
    }

    private void OpenArchive()
    {
        IsHistoryOpen = false;
        IsSettingsOpen = false;
        IsArchiveOpen = true;
    }

    private void CloseNavigationPages()
    {
        IsArchiveOpen = false;
        IsHistoryOpen = false;
        IsSettingsOpen = false;
    }

    private async Task OpenSettingsAsync()
    {
        if (_settingsViewModel is null) return;
        IsArchiveOpen = false;
        IsHistoryOpen = false;
        IsSettingsOpen = true;
        await Task.CompletedTask;
    }

    private void ReportError(string message, Exception exception)
    {
        (_application?.ProcessLogger).LogDiagnostic("[MainViewModel]", message, exception);
        ErrorMessage = message;
    }

    private void HandleCommandException(Exception exception)
        => ReportError(Lang.Format(exception is IOException or UnauthorizedAccessException
            ? Lang.Current.WorkTask.SaveFailed : Lang.Current.Common.OperationFailed, exception.Message), exception);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_isDisposed) return;
        _isDisposed = true;
        var failures = new List<Exception>();
        if (_application is not null)
        {
            ((INotifyCollectionChanged)_application.WorkTasks).CollectionChanged -= OnDirectoryChanged;
            foreach (var task in _application.WorkTasks) task.InfoChanged -= OnArchivedTaskChanged;
        }
        foreach (var task in _workTasks.ToArray())
        {
            try
            {
                DisposeTaskView(task);
                _workTasks.Remove(task);
            }
            catch (Exception error) { failures.Add(error); }
        }
        if (_settingsViewModel is not null)
        {
            try { await _settingsViewModel.DisposeAsync(); }
            catch (Exception error) { failures.Add(error); }
        }
        if (failures.Count != 0) throw new AggregateException("Shell shutdown failed.", failures);
    }

    private void DisposeTaskView(WorkTaskItemViewModel task)
    {
        Unsubscribe(task);
        task.Chat.Dispose();
        task.Sessions.Dispose();
    }
}