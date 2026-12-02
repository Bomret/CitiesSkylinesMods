namespace WorkshopUpload;

/// <summary>A check refused the upload. The message is the one line the tool prints before it exits.</summary>
internal sealed class RefusalException : Exception
{
    public RefusalException(string message)
        : base(message)
    {
    }

    public RefusalException()
    {
    }

    public RefusalException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
