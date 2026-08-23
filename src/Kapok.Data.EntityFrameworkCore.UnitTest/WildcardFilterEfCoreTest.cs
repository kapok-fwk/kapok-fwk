using System.Data;
using Kapok.BusinessLayer;
using Kapok.Data.EntityFrameworkCore.UnitTest.SampleModel;
using Kapok.Module;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Kapok.Data.EntityFrameworkCore.UnitTest;

/// <summary>
/// Confirms WP1's <see cref="IFilterOperatorProviderSource"/> rewrite in
/// <c>EntityService&lt;T&gt;.AddFilterToQueryable</c> is a no-op for a real EF-Core-backed repository:
/// a wildcard filter still round-trips through SQLite exactly like it did before the filter node model
/// was introduced.
/// </summary>
public class WildcardFilterEfCoreTest : EFUnitTestBase, IDisposable
{
    static WildcardFilterEfCoreTest()
    {
        ModuleEngine.InitiateModule(typeof(SampleModelModule));
    }

    protected override void ConfigureServices(IServiceCollection serviceCollection)
    {
        base.ConfigureServices(serviceCollection);

        serviceCollection.AddDataModelServices();
    }

    // kept open for the lifetime of the test so the SQLite shared-memory database is not dropped
    private readonly IDbConnection _connection;
    private readonly EFCoreDataDomainScope _cacheScope;

    public WildcardFilterEfCoreTest()
    {
        _cacheScope = (EFCoreDataDomainScope)DataDomain.CreateScope();
        _connection = _cacheScope.DbContext!.Database.GetDbConnection();
        _connection.Open();
        _cacheScope.DbContext.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _connection.Close();
        _cacheScope.Dispose();
    }

    [Fact]
    public void WildcardFilterOnEfBackedEntityStillTranslatesToSqlTest()
    {
        using var scope = DataDomain.CreateScope();
        var service = scope.GetEntityService<Student>();

        service.Create(new Student { LastName = "Smith", FirstMidName = "Alice", EnrollmentDate = DateTime.Today });
        service.Create(new Student { LastName = "Jones", FirstMidName = "Bob", EnrollmentDate = DateTime.Today });
        service.Create(new Student { LastName = "smithers", FirstMidName = "Carl", EnrollmentDate = DateTime.Today });
        scope.Save();

        var filter = new PropertyFilterStringFilter<Student>(nameof(Student.LastName))
        {
            FilterString = "Sm*"
        };
        service.Filter.UserLayer.Properties.Add(filter);

        var result = service.AsQueryable().ToList();

        // SQL LIKE is case-insensitive under SQLite's default collation, matching the '_i…' family's contract.
        Assert.Equal(2, result.Count);
        Assert.Contains(result, s => s.LastName == "Smith");
        Assert.Contains(result, s => s.LastName == "smithers");
    }
}
