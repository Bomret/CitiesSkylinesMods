namespace WorkshopUpload;

/// <summary>
/// A check refused the upload, or the upload could not be confirmed. The message is the one line the tool prints
/// before it exits with <see cref="ExitCode"/>.
/// </summary>
internal sealed class RefusalException(string message, int exitCode = 1) : Exception(message)
{
    /// <summary>The process exit code: 1 for a refusal or failure, 2 for an upload the Web API never confirmed.</summary>
    public int ExitCode { get; } = exitCode;
}
