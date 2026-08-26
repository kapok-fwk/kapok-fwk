namespace Kapok.Data;

/// <summary>
/// Thrown by <see cref="IDataDomainScope.Save"/>/<see cref="IDataDomainScope.SaveAsync"/> when a save
/// fails because another process already saved a conflicting change to the same row (an optimistic
/// concurrency conflict) — e.g. a row's timestamp/row-version column no longer matches what was read.
///
/// This is a provider-neutral translation of the underlying persistence backend's own concurrency
/// exception (for <c>Kapok.Data.EntityFrameworkCore</c>, <c>Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException</c>),
/// done at the repository boundary so that <c>Kapok.Core</c> and its consumers (e.g. <c>Kapok.View</c>)
/// never need a reference to that backend's package just to catch a concurrency failure.
///
/// Derives from <see cref="DataUpdateException"/>, mirroring
/// <c>DbUpdateConcurrencyException : DbUpdateException</c> — a concurrency conflict is a kind of update
/// failure, and a caller that only distinguishes the general case still catches this correctly.
/// </summary>
public class DataConcurrencyException : DataUpdateException
{
    public DataConcurrencyException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
