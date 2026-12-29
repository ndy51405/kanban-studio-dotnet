namespace KanbanStudio.Api.Services;

/// <summary>
/// The AI provider is overloaded, unreachable or too slow right now, even after retries and the fallback model.
/// Trying again shortly may work, unlike other AI failures.
/// </summary>
public class AiBusyException(string message, Exception innerException) : Exception(message, innerException);
