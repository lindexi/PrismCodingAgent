using System;
using System.Collections.Generic;

namespace PrismCodingAgent.CodingShell.Exceptions;

internal sealed class WorkTaskSyncException(IEnumerable<Exception> failures)
    : AggregateException("Settings saved, but some work task updates failed.", failures);
