using AgentLib.Logging.Sessions;
using PrismCodingAgent.CodingShell.Services.Applications;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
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
    private Task? _disposeTask;
    private Task _taskOperation = Task.CompletedTask;
    private bool _isChangingWorkTasks;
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
            application.CollectionChanged += OnDirectoryChanged;
            application.ConfigurationSaveFailed += OnConfigurationSaveFailed;
            application.ObserverFailed += OnObserverFailed;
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

        foreach (var task in application?.WorkTasks ?? [])
        {
            task.PropertyChanged += OnWorkTaskChanged;
            if (task.Info.IsArchived) _archivedWorkTasks.Add(task.Info);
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
            task => RunTaskOperationAsync(() => ActivateAsync(task!)),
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
            task => task is null ? Task.CompletedTask
                : RunTaskCommandAsync(task.WorkTask.ArchiveAsync, Lang.Current.WorkTask.ArchiveFailed),
            CanRemoveActiveTask,
            HandleCommandException
        );
        DeleteWorkTaskCommand = new SimpleAsyncCommand<WorkTaskItemViewModel>
        (
            task => task is null ? Task.CompletedTask
                : RunTaskCommandAsync(() => Application.DeleteAsync(task.WorkTask), Lang.Current.WorkTask.DeleteFailed),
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
            item => item is null ? Task.CompletedTask
                : RunTaskCommandAsync(() => Application.DeleteAsync(Application.WorkTasks.First(task => task.Id == item.Id)), Lang.Current.WorkTask.DeleteArchiveFailed),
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
        task.PropertyChanged += OnTaskPropertyChanged;
        task.Sessions.PropertyChanged += OnSessionListPropertyChanged;
    }

    private void Unsubscribe(WorkTaskItemViewModel task)
    {
        task.PropertyChanged -= OnTaskPropertyChanged;
        task.Sessions.PropertyChanged -= OnSessionListPropertyChanged;
        task.Detach();
    }

    private void OnSessionListPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (ReferenceEquals(sender, ActiveWorkTask.Sessions)
            && e.PropertyName == nameof(SessionListViewModel.CanChangeSession))
        {
            (OpenSessionCommand as SimpleAsyncCommand<SessionItemViewModel>)?.RaiseCanExecuteChanged();
        }
    }

    private void OnTaskPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WorkTaskItemViewModel.IsWorking))
        {
            RaiseRemoveTaskCanExecuteChanged();
        }
        else if (e.PropertyName == nameof(WorkTaskItemViewModel.EditedDisplayName))
        {
            (SaveWorkTaskNameCommand as SimpleAsyncCommand<WorkTaskItemViewModel>)?.RaiseCanExecuteChanged();
        }
        else if (e.PropertyName is nameof(WorkTaskItemViewModel.DisplayName) or nameof(ChatViewModel.NextRunWorkspacePath))
        {
            RefreshWorkTaskFilter();
        }
    }

    private void OnObserverFailed(object? sender, Exception exception) => HandleCommandException(exception);

    private void OnConfigurationSaveFailed(object? sender, Exception exception) =>
        ReportError(Lang.Format(Lang.Current.WorkTask.SaveFailed, exception.Message), exception);

    private async Task ActivateAsync(WorkTaskItemViewModel task)
    {
        await task.RestorePendingSessionAsync();
        SelectTask(task);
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

    private bool CanChangeWorkTasks => !_isDisposed && !_isChangingWorkTasks;

    private bool CanRemoveActiveTask(WorkTaskItemViewModel? task) => CanChangeWorkTasks && task is not null
        && WorkTasks.Contains(task) && !task.IsWorking && _application is not null && Application.CanRemove(task.WorkTask);

    private Task RunTaskOperationAsync(Func<Task> operation) => RunTaskOperationAsync(async () =>
    {
        await operation().ConfigureAwait(true);
        return true;
    });

    private Task<TResult> RunTaskOperationAsync<TResult>(Func<Task<TResult>> operation)
    {
        if (_isDisposed)
        {
            return Task.FromException<TResult>(new ObjectDisposedException(nameof(MainViewModel)));
        }
        if (_isChangingWorkTasks)
        {
            return Task.FromException<TResult>(new InvalidOperationException(
                "Cannot change work tasks while another task operation is in progress."));
        }

        Task<TResult> operationTask = RunTaskOperationCoreAsync(operation);
        _taskOperation = operationTask;
        return operationTask;
    }

    private async Task<TResult> RunTaskOperationCoreAsync<TResult>(Func<Task<TResult>> operation)
    {
        _isChangingWorkTasks = true;
        try
        {
            RaiseTaskCommandCanExecuteChanged();
            return await operation().ConfigureAwait(true);
        }
        finally
        {
            _isChangingWorkTasks = false;
            RaiseTaskCommandCanExecuteChanged();
        }
    }

    private async Task RunTaskCommandAsync(Func<Task> execute, LocalizedString<object> errorMessage)
    {
        ErrorMessage = null;
        try
        {
            await execute().ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            ReportError(Lang.Format(errorMessage, exception.Message), exception);
        }
    }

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

    private Task CreateAndSelectWorkTaskAsync() => RunTaskCommandAsync(() => RunTaskOperationAsync(async () =>
    {
        var task = await Application.CreateWorkTaskAsync();
        await ActivateCommittedTaskAsync(task);
    }), Lang.Current.WorkTask.CreateFailed);

    private async Task ActivateCommittedTaskAsync(CodingAgentWorkTask task)
    {
        if (_isDisposed) return;
        try
        {
            var view = FindActiveWorkTask(task.Id) ?? throw new InvalidOperationException(
                $"Cannot activate saved work task {task.Id}: its view is missing.");
            await ActivateAsync(view);
        }
        catch (Exception error) { HandleCommandException(error); }
    }

    private Task SaveWorkTaskAgentAsync(WorkTaskItemViewModel? task) =>
        task?.WorkTask.SaveAgentAsync(task.EditedWorkTaskAgent) ?? Task.CompletedTask;

    private Task SaveTaskNameAsync(WorkTaskItemViewModel? task) => RunTaskCommandAsync(async () =>
    {
        if (task is null) return;
        await task.WorkTask.RenameAsync(task.EditedDisplayName);
        task.IsEditing = false;
    }, Lang.Current.WorkTask.RenameFailed);

    private Task MoveTaskToTopAsync(WorkTaskItemViewModel? task) => RunTaskCommandAsync(
        () => task is null ? Task.CompletedTask : Application.MoveToTopAsync(task.WorkTask), Lang.Current.Common.OperationFailed);

    private Task RestoreAndSelectWorkTaskAsync(WorkTaskInfo? item) => RunTaskCommandAsync(() => RunTaskOperationAsync(async () =>
    {
        if (item is null) return;
        var task = Application.Find(item.Id) ?? throw new InvalidOperationException($"Cannot restore missing work task {item.Id}.");
        await task.RestoreAsync();
        await ActivateCommittedTaskAsync(task);
    }), Lang.Current.WorkTask.RestoreFailed);

    private void OnWorkTaskChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (sender is not CodingAgentWorkTask task) return;
        if (task.Info.IsArchived)
        {
            var previous = ArchivedWorkTasks.FirstOrDefault(item => item.Id == task.Id);
            if (previous is not null) _archivedWorkTasks[_archivedWorkTasks.IndexOf(previous)] = task.Info;
        }
        else FindActiveWorkTask(task.Id)?.RefreshName();
        RefreshWorkTaskFilter();
    }

    private void OnDirectoryChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs args)
    {
        var task = (CodingAgentWorkTask)(args.NewItems ?? args.OldItems)![0]!;
        bool removed = args.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Remove;
        if (removed) task.PropertyChanged -= OnWorkTaskChanged;
        else if (args.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Add) task.PropertyChanged += OnWorkTaskChanged;

        var active = FindActiveWorkTask(task.Id);
        var archived = ArchivedWorkTasks.FirstOrDefault(item => item.Id == task.Id);
        if (archived is not null) _archivedWorkTasks.Remove(archived);
        if (removed || task.Info.IsArchived)
        {
            if (active is not null)
            {
                _workTasks.Remove(active);
                DisposeTaskView(active);
                if (active == ActiveWorkTask) SelectReplacement(_workTasks[0]);
            }
            if (!removed) _archivedWorkTasks.Add(task.Info);
        }
        else if (active is not null) _workTasks.Move(_workTasks.IndexOf(active), args.NewStartingIndex);
        else
        {
            var view = new WorkTaskItemViewModel(task, _abilityCatalog);
            AttachTask(view);
            _workTasks.Insert(args.NewStartingIndex, view);
        }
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
        catch (Exception exception) when (IsExpectedOperationException(exception))
        {
            HistoryOrganizationResult = Lang.Current.History.OrganizeFailed;
            await runtime.ChatLogger.LogDiagnosticAsync
            (
                runtime.ChatManager.SelectedSession.SessionId,
                "History", "[History][Organize] Failed.", exception
            ).ConfigureAwait(true);
            throw;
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
        catch (Exception exception) when (IsExpectedOperationException(exception))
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
        _ = ((DesktopApplication.Current as App)?.ProcessLogger).TryLogDiagnosticAsync("[MainViewModel]", message, exception);
        ErrorMessage = message;
    }

    private void HandleCommandException(Exception exception)
        => ReportError(Localizations.Lang.Format(Lang.Current.Common.OperationFailed, exception.Message), exception);

    private static bool IsExpectedOperationException(Exception exception)
        => exception is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException
            or Win32Exception or JsonException;

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        if (_disposeTask is null || _disposeTask.IsFaulted)
        {
            _disposeTask = DisposeCoreAsync();
        }

        return new ValueTask(_disposeTask);
    }

    private async Task DisposeCoreAsync()
    {
        _isDisposed = true;
        // 命令负责报告操作失败，退出只需等待操作结束。
        await _taskOperation.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        var failures = new List<Exception>();
        if (_application is not null)
        {
            try { await _application.DisposeAsync(); }
            catch (Exception error) { failures.Add(error); }
            _application.CollectionChanged -= OnDirectoryChanged;
            _application.ConfigurationSaveFailed -= OnConfigurationSaveFailed;
            _application.ObserverFailed -= OnObserverFailed;
            foreach (var task in _application.WorkTasks) task.PropertyChanged -= OnWorkTaskChanged;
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