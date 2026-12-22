using Microsoft.Extensions.Logging;

namespace VoiceMute.Bench;

/// <summary>Shows warnings and errors of the measured components, so that a failed run explains itself.</summary>
internal sealed class ConsoleLogger<T> : ILogger<T>
{
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (IsEnabled(logLevel))
        {
            Console.WriteLine($"  {DateTime.Now:HH:mm:ss.fff} [{logLevel}] {typeof(T).Name}: {formatter(state, exception)} {exception}");
        }
    }
}
