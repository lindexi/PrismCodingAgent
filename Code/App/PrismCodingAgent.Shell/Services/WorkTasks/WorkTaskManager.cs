using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;

namespace PrismCodingAgent.CodingShell.Services.WorkTasks;

internal sealed class WorkTaskManager
{
    private readonly WorkTaskStore? _store;
    private readonly SemaphoreSlim _saveGate = new(1, 1);
    private volatile IReadOnlyList<WorkTaskRecord> _records;

    internal WorkTaskManager(IReadOnlyList<WorkTaskRecord> records, WorkTaskStore? store = null)
    {
        ArgumentNullException.ThrowIfNull(records);
        _store = store;
        _records = Array.AsReadOnly(records.OrderBy(record => record.IsArchived).ToArray());
    }

    internal IReadOnlyList<WorkTaskRecord> Records => _records;

    internal WorkTaskRecord? Find(Guid id) => Records.FirstOrDefault(record => record.Id == id);

    internal bool CanRemove(Guid id)
    {
        IReadOnlyList<WorkTaskRecord> records = Records;
        WorkTaskRecord? record = records.FirstOrDefault(record => record.Id == id);
        return record is not null && CanRemove(records, record);
    }

    internal Task<WorkTaskRecord> CreateAsync
    (
        string displayName,
        string? workspacePath,
        string? modelReference,
        ReasoningEffort? reasoningEffort
    ) => CommitAsync(records =>
    {
        var record = new WorkTaskRecord(Guid.NewGuid(), NormalizeDisplayName(displayName), workspacePath, modelReference,
            reasoningEffort);
        records.Insert(0, record);
        return record;
    });

    internal Task<WorkTaskRecord> RenameAsync(Guid id, string displayName) => CommitAsync(records =>
    {
        int index = GetIndex(records, id, "rename");
        WorkTaskRecord record = records[index];
        return records[index] = record with { DisplayName = NormalizeDisplayName(displayName) };
    });

    internal Task<WorkTaskRecord> UpdateWorkTaskAgentAsync(Guid id, WorkTaskAgent workTaskAgent)
    {
        bool isEmpty = string.IsNullOrWhiteSpace(workTaskAgent.Name)
            && string.IsNullOrWhiteSpace(workTaskAgent.Description)
            && string.IsNullOrWhiteSpace(workTaskAgent.SystemPrompt);
        WorkTaskAgent? snapshot = isEmpty ? null : workTaskAgent with { };

        return CommitAsync(records =>
        {
            int index = GetIndex(records, id, "update work task agent");
            return records[index] = records[index] with { WorkTaskAgent = snapshot };
        });
    }

    internal Task MoveToTopAsync(Guid id) => CommitAsync(records =>
    {
        int index = GetIndex(records, id, "move to top");
        WorkTaskRecord record = records[index];
        if (record.IsArchived)
        {
            throw new InvalidOperationException($"Cannot move work task {id} to top: the task is archived.");
        }

        if (index != 0)
        {
            records.RemoveAt(index);
            records.Insert(0, record);
        }

        return record;
    });

    internal Task SaveLastSessionsAsync(IReadOnlyDictionary<Guid, Guid> sessionIds) => CommitAsync(records =>
    {
        for (int i = 0; i < records.Count; i++)
        {
            var record = records[i];
            if (sessionIds.TryGetValue(record.Id, out Guid sessionId))
            {
                records[i] = record with { LastSessionId = sessionId };
            }
        }
        return true;
    });

    internal Task UpdateConfigurationAsync
    (
        Guid id,
        string? workspacePath,
        string? modelReference,
        ReasoningEffort? reasoningEffort
    ) => CommitAsync<WorkTaskRecord?>(records =>
    {
        int index = records.FindIndex(record => record.Id == id && !record.IsArchived);
        if (index < 0)
        {
            return null;
        }

        return records[index] = records[index] with
        {
            WorkspacePath = workspacePath,
            ModelReference = modelReference,
            ReasoningEffort = reasoningEffort,
        };
    });

    internal Task<WorkTaskRecord> ArchiveAsync
    (
        Guid id,
        string? workspacePath,
        string? modelReference,
        ReasoningEffort? reasoningEffort
    ) => CommitAsync(records =>
    {
        int index = GetIndex(records, id, "archive");
        WorkTaskRecord record = records[index];
        if (record.IsArchived)
        {
            throw new InvalidOperationException($"Cannot archive work task {id}: the task is already archived.");
        }

        EnsureCanRemove(records, record, "archive");
        WorkTaskRecord archived = record with
        {
            IsArchived = true,
            WorkspacePath = workspacePath,
            ModelReference = modelReference,
            ReasoningEffort = reasoningEffort,
        };
        records.RemoveAt(index);
        records.Add(archived);
        return archived;
    });

    internal Task<WorkTaskRecord> RestoreAsync
    (
        Guid id,
        string? workspacePath,
        string? modelReference,
        ReasoningEffort? reasoningEffort
    ) => CommitAsync(records =>
    {
        int index = GetIndex(records, id, "restore");
        WorkTaskRecord record = records[index];
        if (!record.IsArchived)
        {
            throw new InvalidOperationException($"Cannot restore work task {id}: the task is already active.");
        }

        WorkTaskRecord restored = record with
        {
            IsArchived = false,
            WorkspacePath = workspacePath,
            ModelReference = modelReference,
            ReasoningEffort = reasoningEffort,
        };
        records.RemoveAt(index);
        records.Insert(0, restored);
        return restored;
    });

    internal Task DeleteAsync(Guid id) => CommitAsync(records =>
    {
        int index = GetIndex(records, id, "delete");
        WorkTaskRecord record = records[index];
        EnsureCanRemove(records, record, "delete");
        records.RemoveAt(index);
        return record;
    });

    private async Task<TResult> CommitAsync<TResult>(Func<List<WorkTaskRecord>, TResult> change)
    {
        await _saveGate.WaitAsync().ConfigureAwait(false);
        try
        {
            IReadOnlyList<WorkTaskRecord> current = Records;
            var next = new List<WorkTaskRecord>(current);
            TResult result = change(next);
            if (!next.SequenceEqual(current))
            {
                IReadOnlyList<WorkTaskRecord> snapshot = next.AsReadOnly();
                if (_store is not null)
                {
                    await _store.SaveAsync(snapshot).ConfigureAwait(false);
                }

                _records = snapshot;
            }

            return result;
        }
        finally
        {
            _saveGate.Release();
        }
    }

    private static string NormalizeDisplayName(string displayName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        return displayName.Trim();
    }

    private static int GetIndex(List<WorkTaskRecord> records, Guid id, string operation)
    {
        int index = records.FindIndex(record => record.Id == id);
        if (index < 0)
        {
            throw new InvalidOperationException($"Cannot {operation} work task {id}: the task does not exist.");
        }

        return index;
    }

    private static bool CanRemove(IReadOnlyList<WorkTaskRecord> records, WorkTaskRecord record)
        => record.IsArchived || records.Any(other => !other.IsArchived && other.Id != record.Id);

    private static void EnsureCanRemove(IReadOnlyList<WorkTaskRecord> records, WorkTaskRecord record, string operation)
    {
        if (!CanRemove(records, record))
        {
            throw new InvalidOperationException($"Cannot {operation} work task {record.Id}: it is the last active task.");
        }
    }
}
