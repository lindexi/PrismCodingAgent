namespace AgentLib.Tools;

/// <summary>按登记顺序在内存中保存工作区文件操作。</summary>
public sealed class WorkspaceFileChangeRecorder : IWorkspaceFileChangeRecorder
{
    private readonly object _gate = new();
    private readonly List<FileChange> _changes = [];

    /// <summary>有新文件操作登记后触发。</summary>
    public event EventHandler? Changed;

    /// <summary>清空当前记录。</summary>
    public void Reset()
    {
        lock (_gate)
        {
            _changes.Clear();
        }
    }

    /// <summary>获取从指定索引开始的记录快照。</summary>
    /// <param name="startIndex">首次读取传 0，后续读取传已处理的记录数。</param>
    public IReadOnlyList<FileChange> GetSnapshot(int startIndex = 0)
    {
        lock (_gate)
        {
            if (startIndex < 0 || startIndex > _changes.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(startIndex));
            }

            int count = _changes.Count - startIndex;
            if (count == 0) return Array.Empty<FileChange>();

            var snapshot = new FileChange[count];
            _changes.CopyTo(startIndex, snapshot, 0, count);
            return snapshot;
        }
    }

    void IWorkspaceFileChangeRecorder.RecordModified(string filePath, IReadOnlyList<FileTextChange> changes) =>
        Add(new Modified(filePath, Array.AsReadOnly(changes.ToArray())));

    void IWorkspaceFileChangeRecorder.RecordCreated(string filePath, string content) =>
        Add(new Created(filePath, content));

    void IWorkspaceFileChangeRecorder.RecordDeleted(string filePath, string content) =>
        Add(new Deleted(filePath, content));

    private void Add(FileChange change)
    {
        lock (_gate)
        {
            _changes.Add(change);
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public abstract record FileChange(string FilePath)
    {
        /// <summary>获取与工具调用标题一致的短路径。</summary>
        public string? DisplayPath => ToolPathDisplayFormatter.Format(FilePath);
    }
    public sealed record Created(string FilePath, string Content) : FileChange(FilePath);
    public sealed record Modified(string FilePath, IReadOnlyList<FileTextChange> Changes) : FileChange(FilePath);
    public sealed record Deleted(string FilePath, string Content) : FileChange(FilePath);
}
