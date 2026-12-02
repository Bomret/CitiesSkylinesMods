namespace WorkshopUpload;

/// <summary>
/// The Web API never confirmed the upload within the polling bound. Distinct from a refusal: the upload may
/// still have landed.
/// </summary>
internal sealed class UnverifiedException : Exception
{
    public UnverifiedException(string message)
        : base(message)
    {
    }

    public UnverifiedException()
    {
    }

    public UnverifiedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
