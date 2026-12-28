using System;

namespace PrismCodingAgent.CodingShell.Exceptions;

internal sealed class WorkTaskStateException(string message) : InvalidOperationException(message);
