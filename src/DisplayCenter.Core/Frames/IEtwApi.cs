namespace DisplayCenter.Core.Frames;

internal delegate void EtwEventHandler(in EtwEvent e);

/// <summary>The trace session calls, so that the session's life can be tested without one. Results are Win32 errors.</summary>
internal interface IEtwApi
{
    int StartSession(string name, out ulong session);

    int EnableProvider(ulong session, Guid provider, ulong keywords, ReadOnlySpan<ushort> eventIds);

    int Flush(ulong session);

    /// <summary>Stops the session of that name, whoever started it.</summary>
    int StopSession(string name);

    /// <summary>Opens the session for real-time reading, or returns null and the error.</summary>
    IEtwConsumer? Open(string name, EtwEventHandler handler, out int error);

    /// <summary>
    /// Claims the session name for this instance until disposed (or until the process ends), or returns
    /// null if another running instance holds it.
    /// </summary>
    IDisposable? Claim(string name);
}

internal interface IEtwConsumer : IDisposable
{
    /// <summary>Delivers events on the calling thread until the session stops.</summary>
    int Process();
}
