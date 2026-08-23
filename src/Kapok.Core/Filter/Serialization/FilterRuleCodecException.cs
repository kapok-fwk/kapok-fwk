namespace Kapok.BusinessLayer;

/// <summary>
/// Thrown by <see cref="FilterRuleCodec"/> when a document can not be decoded: an unknown operator key,
/// an unknown or <c>[NotMapped]</c> property, a malformed node shape, or a document past the node
/// budget. Both ends of the wire are Kapok's own, so any of these is a version mismatch or a hostile
/// document — never something to recover from by best-effort partial decoding.
/// </summary>
public class FilterRuleCodecException : Exception
{
    public FilterRuleCodecException(string message) : base(message)
    {
    }

    public FilterRuleCodecException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
