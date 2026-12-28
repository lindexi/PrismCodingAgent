using System;
using System.IO;

namespace PrismCodingAgent.CodingShell.Exceptions;

internal sealed class SessionSaveException(Guid sessionId, Exception cause)
    : IOException($"Failed to save session {sessionId}.", cause);
