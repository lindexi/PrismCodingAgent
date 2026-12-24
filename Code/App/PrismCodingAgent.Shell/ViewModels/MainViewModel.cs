using AgentLib.Logging.Sessions;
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
    private readonly WorkTaskManager _workTaskManager;
    private readonly ObservableCollection<WorkTaskItemViewModel> _workTasks = [];
    private readonly ObservableCollection<ArchivedWorkTaskItemViewModel> _archivedWorkTasks = [];
    private readonly HashSet<WorkTaskItemViewModel> _ownedTasks = [];
    private readonly HashSet<Task> _configurationSaves = [];
    private readonly Func<Task<CodingWorkTaskRuntime>>? _createRuntimeAsync;
    private readonly AbilityCatalog? _abilityCatalog;
    private readonly CodingChatRoomPaths? _paths;
    private WorkTaskItemViewModel _activeWorkTask;
    private string? _errorMessage;
    private bool _isSettingsOpen;
    private bool _isHistoryOpen;
    private bool _isArchiveOpen;
    private bool _isDisposed;
    private Task? _disposeTask;
    private bool _settingsDisposed;
    private Task _taskOperation = Task.CompletedTask;
    private bool _isChangingWorkTasks;
    private string _workTaskSearchText = string.Empty;

    /// <summary>创建未连接模型的设计期界面。</summary>
    public MainViewModel()
        : this([CreatePlaceholderTask()], null, null, null, null)
    {
    }

    private MainViewModel
    (
        IReadOnlyList<WorkTaskItemViewModel> tasks,
        WorkTaskManager? workTaskManager,
        CodingChatSettingsService? settingsService,
        Func<Task<CodingWorkTaskRuntime>>? createRuntimeAsync,
        AbilityCatalog? abilityCatalog,
        string? initialMessage = null,
        CodingChatRoomPaths? paths = null
    )
    {
        ArgumentNullException.ThrowIfNull(tasks);
        if (tasks.Count == 0)
        {
            throw new ArgumentException("至少需要一个工作任务。", nameof(tasks));
        }

        _settingsViewModel = settingsService is null
            ? null
            : new SettingsViewModel(settingsService, CloseNavigationPages);
        if (_settingsViewModel is not null)
        {
            _settingsViewModel.SettingsSaved += OnSettingsSaved;
        }

        _workTaskManager = workTaskManager ?? new WorkTaskManager(tasks.Select(task =>
            new WorkTaskRecord(task.Id, task.DisplayName, task.Chat.NextRunWorkspacePath,
                task.Chat.SelectedModel?.DisplayName, task.Chat.RunOptions.ReasoningEffort)).ToArray());
        WorkTasks = new(_workTasks);
        ArchivedWorkTasks = new(_archivedWorkTasks);
        _createRuntimeAsync = createRuntimeAsync;
        _abilityCatalog = abilityCatalog;
        _paths = paths;
        _errorMessage = initialMessage;
        _activeWorkTask = tasks[0];
        _activeWorkTask.IsActive = true;

        foreach (WorkTaskItemViewModel task in tasks)
        {
            _workTasks.Add(task);
            AttachTask(task);
        }

        foreach (WorkTaskRecord record in _workTaskManager.Records.Where(record => record.IsArchived))
        {
            _archivedWorkTasks.Add(new ArchivedWorkTaskItemViewModel(record));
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
            CreateAndSelectWorkTaskAsync, () => CanChangeWorkTasks && _createRuntimeAsync is not null,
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
                : RunTaskCommandAsync(() => ArchiveWorkTaskAsync(task.Id), Lang.Current.WorkTask.ArchiveFailed),
            CanRemoveActiveTask,
            HandleCommandException
        );
        DeleteWorkTaskCommand = new SimpleAsyncCommand<WorkTaskItemViewModel>
        (
            task => task is null ? Task.CompletedTask
                : RunTaskCommandAsync(() => DeleteWorkTaskAsync(task.Id), Lang.Current.WorkTask.DeleteFailed),
            CanRemoveActiveTask,
            HandleCommandException
        );
        RestoreWorkTaskCommand = new SimpleAsyncCommand<ArchivedWorkTaskItemViewModel>
        (
            RestoreAndSelectWorkTaskAsync,
            item => CanChangeWorkTasks && item is not null && ArchivedWorkTasks.Contains(item)
                && _createRuntimeAsync is not null,
            HandleCommandException
        );
        DeleteArchivedWorkTaskCommand = new SimpleAsyncCommand<ArchivedWorkTaskItemViewModel>
        (
            item => item is null ? Task.CompletedTask
                : RunTaskCommandAsync(() => DeleteWorkTaskAsync(item.Id), Lang.Current.WorkTask.DeleteArchiveFailed),
            item => CanChangeWorkTasks && item is not null && ArchivedWorkTasks.Contains(item),
            HandleCommandException
        );
    }

    internal static MainViewModel Create
    (
        IReadOnlyList<WorkTaskItemViewModel> tasks,
        WorkTaskManager workTaskManager,
        CodingChatSettingsService settingsService,
        Func<Task<CodingWorkTaskRuntime>> createRuntimeAsync,
        AbilityCatalog abilityCatalog,
        CodingChatRoomPaths paths,
        string? initialMessage = null
    )
    {
        ArgumentNullException.ThrowIfNull(settingsService);
        ArgumentNullException.ThrowIfNull(workTaskManager);
        ArgumentNullException.ThrowIfNull(createRuntimeAsync);
        ArgumentNullException.ThrowIfNull(abilityCatalog);
        ArgumentNullException.ThrowIfNull(paths);
        return new MainViewModel
            (tasks, workTaskManager, settingsService, createRuntimeAsync, abilityCatalog, initialMessage, paths);
    }

    internal static MainViewModel CreateForTests
    (
        SessionListViewModel sessions,
        ChatViewModel chat,
        CodingChatSettingsService? settingsService = null
    )
    {
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(chat);
        var record = new WorkTaskRecord(Guid.NewGuid(), GetTaskName(1), null, null, null);
        return new MainViewModel([new WorkTaskItemViewModel(record, chat, sessions)],
            null, settingsService, null, null);
    }

    internal static MainViewModel CreateForTests(params WorkTaskItemViewModel[] tasks)
        => new(tasks, null, null, null, null);

    /// <summary>获取应用级的收藏提示词文件。</summary>
    public FileInfo? PromptsFile => _paths?.PromptsFile;

    /// <summary>获取工作任务列表。</summary>
    public ReadOnlyObservableCollection<WorkTaskItemViewModel> WorkTasks { get; }

    /// <summary>获取已存档工作任务。</summary>
    public ReadOnlyObservableCollection<ArchivedWorkTaskItemViewModel> ArchivedWorkTasks { get; }

    internal IReadOnlyList<WorkTaskRecord> WorkTaskRecords => _workTaskManager.Records;

    internal WorkTaskItemViewModel? FindActiveWorkTask(Guid id) => WorkTasks.FirstOrDefault(task => task.Id == id);

    /// <summary>获取与侧栏搜索匹配的活动任务。</summary>
    public ObservableCollection<WorkTaskItemViewModel> FilteredWorkTasks { get; } = [];

    /// <summary>获取与侧栏搜索匹配的存档任务。</summary>
    public ObservableCollection<ArchivedWorkTaskItemViewModel> FilteredArchivedWorkTasks { get; } = [];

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

    internal static WorkTaskItemViewModel CreateRuntimeTask
    (
        CodingWorkTaskRuntime runtime,
        WorkTaskRecord record,
        AbilityCatalog? abilityCatalog = null
    )
    {
        return new WorkTaskItemViewModel(record, new ChatViewModel(runtime, abilityCatalog),
            new SessionListViewModel(runtime.Controller));
    }

    private static WorkTaskItemViewModel CreatePlaceholderTask()
        => new(new WorkTaskRecord(Guid.NewGuid(), GetTaskName(1), null, null, null), new ChatViewModel(), new SessionListViewModel());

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
        _ownedTasks.Add(task);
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

    private async void OnTaskPropertyChanged(object? sender, PropertyChangedEventArgs e)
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

        if (_isDisposed || sender is not WorkTaskItemViewModel task || !WorkTasks.Contains(task)
            || e.PropertyName is not (nameof(ChatViewModel.NextRunWorkspacePath) or nameof(ChatViewModel.SelectedModel)
                or nameof(ChatViewModel.SelectedReasoningEffort)))
        {
            return;
        }

        Task save = SaveTaskConfigurationAsync(task);
        _configurationSaves.Add(save);
        try
        {
            await save.ConfigureAwait(true);
        }
        finally
        {
            _configurationSaves.Remove(save);
        }
    }

    private async Task SaveTaskConfigurationAsync(WorkTaskItemViewModel task)
    {
        try
        {
            ChatViewModel chat = task.Chat;
            await _workTaskManager.UpdateConfigurationAsync(task.Id, chat.NextRunWorkspacePath,
                chat.SelectedModel?.DisplayName, chat.RunOptions.ReasoningEffort).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            ReportError(Lang.Format(Lang.Current.WorkTask.SaveFailed, exception.Message), exception);
        }
    }

    private async Task ActivateAsync(WorkTaskItemViewModel task)
    {
        await task.RestorePendingSessionAsync();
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
        && WorkTasks.Contains(task) && !task.IsWorking && _workTaskManager.CanRemove(task.Id);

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
        catch (WorkTaskCleanupException exception)
        {
            ReportError(Lang.Format(Lang.Current.WorkTask.CleanupFailed, exception.DisplayName,
                exception.InnerException?.Message), exception);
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
        (RestoreWorkTaskCommand as SimpleAsyncCommand<ArchivedWorkTaskItemViewModel>)?.RaiseCanExecuteChanged();
        (DeleteArchivedWorkTaskCommand as SimpleAsyncCommand<ArchivedWorkTaskItemViewModel>)?.RaiseCanExecuteChanged();
        RaiseRemoveTaskCanExecuteChanged();
    }

    private void RaiseRemoveTaskCanExecuteChanged()
    {
        (ArchiveWorkTaskCommand as SimpleAsyncCommand<WorkTaskItemViewModel>)?.RaiseCanExecuteChanged();
        (DeleteWorkTaskCommand as SimpleAsyncCommand<WorkTaskItemViewModel>)?.RaiseCanExecuteChanged();
    }

    private Task CreateAndSelectWorkTaskAsync() => RunTaskCommandAsync(async () =>
    {
        WorkTaskItemViewModel task = await CreateWorkTaskAsync().ConfigureAwait(true);
        if (!_isDisposed) await ActivateAsync(task);
    }, Lang.Current.WorkTask.CreateFailed);

    private async Task SaveWorkTaskAgentAsync(WorkTaskItemViewModel? task)
    {
        if (task is null) return;
        WorkTaskRecord saved = await _workTaskManager.UpdateWorkTaskAgentAsync(task.Id, task.EditedWorkTaskAgent);
        task.ApplyWorkTaskAgent(saved.WorkTaskAgent);
    }

    private Task SaveTaskNameAsync(WorkTaskItemViewModel? task) => RunTaskCommandAsync(async () =>
    {
        if (task is null) return;
        await RenameWorkTaskAsync(task.Id, task.EditedDisplayName).ConfigureAwait(true);
        task.IsEditing = false;
    }, Lang.Current.WorkTask.RenameFailed);

    private Task MoveTaskToTopAsync(WorkTaskItemViewModel? task) => RunTaskCommandAsync(() => RunTaskOperationAsync(async () =>
    {
        if (task is null) return;
        await _workTaskManager.MoveToTopAsync(task.Id).ConfigureAwait(true);
        int index = _workTasks.IndexOf(task);
        if (index > 0)
        {
            _workTasks.Move(index, 0);
            RefreshWorkTaskFilter();
        }
    }), Lang.Current.Common.OperationFailed);

    private Task RestoreAndSelectWorkTaskAsync(ArchivedWorkTaskItemViewModel? item) => RunTaskCommandAsync(async () =>
    {
        if (item is null) return;
        WorkTaskItemViewModel task = await RestoreWorkTaskAsync(item.Id).ConfigureAwait(true);
        if (!_isDisposed) await RunTaskOperationAsync(() => ActivateAsync(task));
    }, Lang.Current.WorkTask.RestoreFailed);

    internal Task<WorkTaskItemViewModel> CreateWorkTaskAsync(string? displayName = null) => RunTaskOperationAsync(async () =>
    {
        WorkTaskItemViewModel task = await PrepareTaskAsync(displayName: displayName).ConfigureAwait(true);
        AddTaskToView(task);
        return task;
    });

    internal Task RenameWorkTaskAsync(Guid id, string displayName) => RunTaskOperationAsync(async () =>
    {
        WorkTaskRecord record = await _workTaskManager.RenameAsync(id, displayName).ConfigureAwait(true);
        if (record.IsArchived)
        {
            int index = _archivedWorkTasks.IndexOf(_archivedWorkTasks.First(item => item.Id == id));
            _archivedWorkTasks[index] = new ArchivedWorkTaskItemViewModel(record);
            RefreshWorkTaskFilter();
        }
        else
        {
            WorkTasks.First(task => task.Id == id).DisplayName = record.DisplayName;
        }
    });

    internal Task ArchiveWorkTaskAsync(Guid id) => RunTaskOperationAsync(async () =>
    {
        WorkTaskItemViewModel task = FindActiveWorkTask(id)
            ?? throw new InvalidOperationException($"Cannot archive work task {id}: the task is not active.");
        EnsureTaskIsNotWorking(task, "archive");
        ChatViewModel chat = task.Chat;
        WorkTaskRecord record = await _workTaskManager.ArchiveAsync(id, chat.NextRunWorkspacePath,
            chat.SelectedModel?.DisplayName, chat.RunOptions.ReasoningEffort).ConfigureAwait(true);
        _archivedWorkTasks.Add(new ArchivedWorkTaskItemViewModel(record));
        OnPropertyChanged(nameof(IsArchiveEmpty));
        await RemoveTaskFromViewAsync(task).ConfigureAwait(true);
    });

    internal Task<WorkTaskItemViewModel> RestoreWorkTaskAsync(Guid id) => RunTaskOperationAsync(async () =>
    {
        WorkTaskRecord record = _workTaskManager.Find(id)
            ?? throw new InvalidOperationException($"Cannot restore work task {id}: the task does not exist.");
        if (!record.IsArchived)
        {
            throw new InvalidOperationException($"Cannot restore work task {id}: the task is already active.");
        }

        WorkTaskItemViewModel task = await PrepareTaskAsync(record).ConfigureAwait(true);
        _archivedWorkTasks.Remove(_archivedWorkTasks.First(item => item.Id == id));
        OnPropertyChanged(nameof(IsArchiveEmpty));
        AddTaskToView(task);
        return task;
    });

    internal Task DeleteWorkTaskAsync(Guid id) => RunTaskOperationAsync(async () =>
    {
        WorkTaskItemViewModel? task = FindActiveWorkTask(id);
        if (task is not null) EnsureTaskIsNotWorking(task, "delete");
        await _workTaskManager.DeleteAsync(id).ConfigureAwait(true);
        if (task is not null)
        {
            await RemoveTaskFromViewAsync(task).ConfigureAwait(true);
        }
        else
        {
            _archivedWorkTasks.Remove(_archivedWorkTasks.First(item => item.Id == id));
            RefreshWorkTaskFilter();
            OnPropertyChanged(nameof(IsArchiveEmpty));
        }
    });

    private static void EnsureTaskIsNotWorking(WorkTaskItemViewModel task, string operation)
    {
        if (task.IsWorking)
        {
            throw new InvalidOperationException($"Cannot {operation} work task {task.Id}: the task is running.");
        }
    }

    private void AddTaskToView(WorkTaskItemViewModel task)
    {
        AttachTask(task);
        _workTasks.Insert(0, task);
        RefreshWorkTaskFilter();
    }

    private async Task RemoveTaskFromViewAsync(WorkTaskItemViewModel task)
    {
        _workTasks.Remove(task);
        RefreshWorkTaskFilter();
        if (ReferenceEquals(task, _activeWorkTask)) await ActivateAsync(_workTasks[0]);

        try
        {
            await DisposeOwnedTaskAsync(task).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            throw new WorkTaskCleanupException(task, exception);
        }
    }

    private sealed class WorkTaskCleanupException(WorkTaskItemViewModel task, Exception cause)
        : InvalidOperationException($"The change to work task {task.Id} was saved, but its resources could not be released.", cause)
    {
        internal string DisplayName { get; } = task.DisplayName;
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
            foreach (ArchivedWorkTaskItemViewModel task in ArchivedWorkTasks.Where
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

    private void OnSettingsSaved(object? sender, CodingChatSettingsSavedEventArgs e)
    {
        if (e.Settings.ModelConfiguration is not { } modelConfiguration)
        {
            return;
        }

        foreach (WorkTaskItemViewModel task in WorkTasks)
        {
            string? selectedModelDisplayName = task.Chat.SelectedModel?.DisplayName;
            if (task.Runtime is { } runtime)
            {
                runtime.SettingsService.ApplyShellSettings(modelConfiguration, e.Settings.ShellSettings);
                runtime.EndpointManager.WebProxy = CodingWorkTaskRuntimeFactory
                    .CreateWebProxy(e.Settings.ShellSettings);
                runtime.ApplyModelConfiguration(modelConfiguration);
            }

            task.Chat.RefreshAvailableModels(selectedModelDisplayName);
        }
    }

    private async Task<WorkTaskItemViewModel> PrepareTaskAsync(WorkTaskRecord? archivedRecord = null, string? displayName = null)
    {
        var createRuntime = _createRuntimeAsync ?? throw new InvalidOperationException("No work task runtime factory is configured.");
        CodingWorkTaskRuntime runtime = await createRuntime().ConfigureAwait(true);
        ChatViewModel? chat = null;
        try
        {
            chat = new ChatViewModel(runtime, _abilityCatalog);
            if (archivedRecord is not null)
            {
                await RestoreTaskConfigurationAsync(chat, runtime, archivedRecord, validatePath: false).ConfigureAwait(true);
            }

            WorkTaskRecord committed = archivedRecord is null
                ? await _workTaskManager.CreateAsync(displayName ?? GetTaskName(WorkTasks.Count + 1), chat.NextRunWorkspacePath,
                    chat.SelectedModel?.DisplayName, chat.RunOptions.ReasoningEffort).ConfigureAwait(true)
                : await _workTaskManager.RestoreAsync(archivedRecord.Id, chat.NextRunWorkspacePath,
                    chat.SelectedModel?.DisplayName, chat.RunOptions.ReasoningEffort).ConfigureAwait(true);
            return new WorkTaskItemViewModel(committed, chat, new SessionListViewModel(runtime.Controller));
        }
        catch (Exception exception)
        {
            try
            {
                await runtime.DisposeAsync().ConfigureAwait(true);
            }
            catch (Exception cleanupError)
            {
                exception.Data["WorkTaskRuntimeCleanupError"] = cleanupError;
            }

            try
            {
                chat?.Dispose();
            }
            catch (Exception cleanupError)
            {
                exception.Data["WorkTaskChatCleanupError"] = cleanupError;
            }
            throw;
        }
    }

    internal static async Task RestoreTaskConfigurationAsync(ChatViewModel chat, CodingWorkTaskRuntime runtime,
        WorkTaskRecord record, bool validatePath)
    {
        if (!validatePath || !string.IsNullOrWhiteSpace(record.WorkspacePath))
        {
            await runtime.WorkspaceController.ChangeWorkspaceAsync(record.WorkspacePath, validatePath: validatePath)
                .ConfigureAwait(true);
        }

        LanguageModelOptionViewModel? model = chat.AvailableModels.FirstOrDefault
            (option => string.Equals(option.DisplayName, record.ModelReference, StringComparison.Ordinal));
        if (model is not null)
        {
            chat.SelectedModel = model;
        }

        ReasoningEffortOptionViewModel? reasoningEffort = chat.AvailableReasoningEfforts.FirstOrDefault
            (option => option.Value == record.ReasoningEffort);
        if (reasoningEffort is not null)
        {
            chat.SelectedReasoningEffort = reasoningEffort;
        }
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
        // The operation caller handles failures; shutdown still waits before disposing owned runtimes.
        await _taskOperation.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        await Task.WhenAll(_configurationSaves).ConfigureAwait(true);
        try
        {
            await _workTaskManager.SaveLastSessionsAsync(WorkTasks.ToDictionary(task => task.Id, task => task.LastSessionId));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            await ((DesktopApplication.Current as App)?.ProcessLogger).TryLogDiagnosticAsync("[MainViewModel][SaveLastSessions]",
                $"无法保存工作任务的最后会话。FilePath={_paths?.WorkTasksFile.FullName}", exception);
        }

        if (_settingsViewModel is not null && !_settingsDisposed)
        {
            _settingsViewModel.SettingsSaved -= OnSettingsSaved;
            await _settingsViewModel.DisposeAsync();
            _settingsDisposed = true;
        }

        Task[] cleanup = _ownedTasks.ToArray().Select(DisposeOwnedTaskAsync).ToArray();
        Task allCleanup = Task.WhenAll(cleanup);
        try
        {
            await allCleanup.ConfigureAwait(true);
        }
        catch
        {
            // WhenAll waits for every runtime, including those after a failed cleanup.
            throw allCleanup.Exception ?? throw new InvalidOperationException();
        }
    }

    private async Task DisposeOwnedTaskAsync(WorkTaskItemViewModel task)
    {
        if (task.Runtime is not null)
        {
            await task.Runtime.DisposeAsync().ConfigureAwait(true);
        }

        Unsubscribe(task);
        task.Chat.Dispose();
        task.Sessions.Dispose();
        _ownedTasks.Remove(task);
    }
}