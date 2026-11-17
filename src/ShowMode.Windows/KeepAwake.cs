namespace ShowMode.Windows;

/// <summary>
/// Belt and braces: while the app is open in Show Mode it also tells Windows directly that the
/// system and display are in use. This lasts only while the app runs; the power settings are
/// what protect the show if the app is closed.
/// </summary>
public static class KeepAwake
{
    public static void On() => Native.SetThreadExecutionState(
        Native.ExecutionState.ES_CONTINUOUS | Native.ExecutionState.ES_SYSTEM_REQUIRED | Native.ExecutionState.ES_DISPLAY_REQUIRED);

    public static void Off() => Native.SetThreadExecutionState(Native.ExecutionState.ES_CONTINUOUS);
}
