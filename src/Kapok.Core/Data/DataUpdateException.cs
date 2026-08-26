namespace Kapok.Data;

/// <summary>
/// Thrown by <see cref="IDataDomainScope.Save"/>/<see cref="IDataDomainScope.SaveAsync"/> when a save
/// fails at the persistence backend for a reason other than a concurrency conflict (e.g. a constraint
/// violation, a connectivity failure while writing).
///
/// This is a provider-neutral translation of the underlying persistence backend's own update exception
/// (for <c>Kapok.Data.EntityFrameworkCore</c>, <c>Microsoft.EntityFrameworkCore.DbUpdateException</c>),
/// done at the repository boundary so that <c>Kapok.Core</c> and its consumers (e.g. <c>Kapok.View</c>)
/// never need a reference to that backend's package just to catch an update failure.
/// </summary>
public class DataUpdateException : Exception
{
    public DataUpdateException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
