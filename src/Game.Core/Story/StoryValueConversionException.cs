namespace Game.Core.Story;

public sealed class StoryValueConversionException : Exception
{
    public StoryValueConversionException(string message) : base(message)
    {
    }

    public StoryValueConversionException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
