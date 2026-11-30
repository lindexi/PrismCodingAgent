namespace AgentLib.Tools;

/// <summary>记录已成功执行的工作区文件操作。</summary>
public interface IWorkspaceFileChangeRecorder
{
    /// <summary>记录文件的文本变更。</summary>
    void RecordModified(string filePath, IReadOnlyList<FileTextChange> changes);

    /// <summary>记录新建文件及其内容。</summary>
    void RecordCreated(string filePath, string content);

    /// <summary>记录删除文件及其原内容。</summary>
    void RecordDeleted(string filePath, string content);
}

/// <summary>一次文本变更的旧文本和新文本。</summary>
public readonly record struct FileTextChange(string OldText, string NewText);
