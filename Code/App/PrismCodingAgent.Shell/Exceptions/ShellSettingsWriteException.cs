using System;
using System.IO;

namespace PrismCodingAgent.CodingShell.Exceptions;

internal sealed class ShellSettingsWriteException(string path, Exception cause)
    : IOException($"Model configuration saved, but writing {path} failed.", cause);
