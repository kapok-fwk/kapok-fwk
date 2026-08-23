using System.Reflection;
using Kapok.BusinessLayer;
using Kapok.Data.EntityFrameworkCore.UnitTest.SampleModel;
using Kapok.Data.InMemory;
using Kapok.Module;
using Microsoft.Extensions.DependencyInjection;

namespace Kapok.Data.EntityFrameworkCore.UnitTest;

public class VirtualEntityTest : EFUnitTestBase
{
    static VirtualEntityTest()
    {
        ModuleEngine.InitiateModule(typeof(SampleModelModule));
    }

    protected override void ConfigureServices(IServiceCollection serviceCollection)
    {
        base.ConfigureServices(serviceCollection);

        serviceCollection.AddDataModelServices();
    }

    /// <summary>
    /// Checks if the right repository is taken by dependency injection.
    /// </summary>
    [Fact]
    public void RepositoryTakeRightTest()
    {
        var scope = DataDomain.CreateScope();

        var studentService = scope.GetEntityService<Student>();
        var studentRepository = typeof(EntityService<Student>)
            .GetField("Repository", BindingFlags.GetProperty | BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(studentService);

        Assert.NotNull(studentRepository);
        Assert.Equal(typeof(EFCoreRepository<Student>), studentRepository.GetType());

        var studentVirtualService = scope.GetEntityService<StudentVirtual>();
        var studentVirtualRepository = typeof(EntityService<StudentVirtual>)
            .GetField("Repository", BindingFlags.GetProperty | BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(studentVirtualService);

        Assert.NotNull(studentRepository);
        Assert.Equal(typeof(InMemoryRepository<StudentVirtual>), studentVirtualRepository.GetType());
    }

    /// <summary>
    /// Regression test for finding 2.1 (query-remoting-and-filter-model plan): a wildcard filter used
    /// to throw on enumeration for a virtual entity because it compiled to EF.Functions.Like, which has
    /// no in-memory implementation. EntityService&lt;T&gt; must now retarget the string-matching part of
    /// the filter to InMemoryFilterOperatorProvider for a repository that declares it needs it.
    /// </summary>
    [Fact]
    public void WildcardFilterOnVirtualEntityDoesNotThrowTest()
    {
        var scope = DataDomain.CreateScope();
        var service = scope.GetEntityService<StudentVirtual>();

        service.Create(new StudentVirtual { LastName = "Smith", FirstMidName = "Alice" });
        service.Create(new StudentVirtual { LastName = "Jones", FirstMidName = "Bob" });
        service.Create(new StudentVirtual { LastName = "smithers", FirstMidName = "Carl" });
        // Some other test in this project leaves Kapok.Data.DataDomain.DefaultEntityServiceType set to
        // EntityDeferredCommitService<> (a static, process-wide, order-dependent property — see
        // DeferredEntityServiceSampleModelTests/JsonTest). Save() makes this test correct either way.
        scope.Save();

        var filter = new PropertyFilterStringFilter<StudentVirtual>(nameof(StudentVirtual.LastName))
        {
            FilterString = "Sm*"
        };
        service.Filter.UserLayer.Properties.Add(filter);

        var result = service.AsQueryable().ToList();

        // '_i…' operators are case-insensitive by contract (risk 3): "smithers" must match "Sm*" too.
        Assert.Equal(2, result.Count);
        Assert.Contains(result, s => s.LastName == "Smith");
        Assert.Contains(result, s => s.LastName == "smithers");
    }
}