using System.Runtime.CompilerServices;
using System.Security.Principal;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Kapok.Data;
using Kapok.BusinessLayer;
using Kapok.View.DataModel;
using NLog;

namespace Kapok.View;

public sealed class MetadataEngine
{
    private static readonly NLog.Logger Logger = LogManager.GetCurrentClassLogger();

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
    };

    public static MetadataEngine? ActiveMetadataEngine { get; set; }

    private readonly IDataDomain? _dataDomain;

    public MetadataEngine(IDataDomain? dataDomain = default, IIdentity? currentUserIdentity = null)
    {
        _dataDomain = dataDomain;

        if (currentUserIdentity != null && currentUserIdentity.GetType().Name == "DbUserIdentity")
        {
            // NOTE: this assumes that you use the Kapok.Acl module. We use reflection because we do not want to
            //       add it as a hard reference here.
            var dbUser = currentUserIdentity.GetType().GetProperty("DbUser")?.GetMethod
                ?.Invoke(currentUserIdentity, Array.Empty<object>());
            if (dbUser != null)
            {
                var userIdObj = dbUser.GetType().GetProperty("Id")?.GetMethod?.Invoke(dbUser, Array.Empty<object>());
                if (userIdObj is Guid userId)
                {
                    CurrentUserId = userId;
                }
            }
        }

        // If no global metadata manager is set, do it now.
        ActiveMetadataEngine ??= this;
    }

    public Guid? CurrentUserId { get; }

    private void CheckDataDomainSet([CallerMemberName] string? memberName = null)
    {
        if (_dataDomain == null)
            throw new NotSupportedException($"You have to instantiate the MetadataEngine with the dataDomain parameter to be able to call method {memberName}");
    }

    private void CheckCurrentUserIdSet([CallerMemberName] string? memberName = null)
    {
        if (CurrentUserId == null)
            throw new NotSupportedException(
                $"You have to instantiate the MetadataEngine with the currentUserIdentity parameter using the Kapok.Acl IIdentity instance to be able to call method {memberName}");
    }

    private async Task<DataModel.Page?> FindDataModelPage(Type pageType, IDataDomainScope dataDomainScope)
    {
        return await dataDomainScope.GetEntityService<DataModel.Page, BusinessLayer.IPageEntityService>()
            .FindFromType(pageType);
    }

    private async Task<DataModel.Page> GetOrCreateDataModelPage(Type pageType, IDataDomainScope dataDomainScope)
    {
        return await dataDomainScope.GetEntityService<DataModel.Page, BusinessLayer.IPageEntityService>()
            .GetOrCreateFromType(pageType);
    }

    public async ValueTask<string?> GetPageMetadata(Type pageType)
    {
        if (_dataDomain == null)
            return null;

        if (CurrentUserId == null)
            return null;

        using var dataDomainScope = _dataDomain.CreateScope();
        var pageDataModel = await FindDataModelPage(pageType, dataDomainScope);
        if (pageDataModel == null)
            return null;
        var pageUserMetadata = await dataDomainScope.GetEntityService<UserPageMetadata>().FindByKeyAsync(CurrentUserId, pageDataModel.PageId);
        await dataDomainScope.SaveAsync();
        return pageUserMetadata?.Data;
    }

    public async Task SavePageMetadata(Type pageType, string metadata)
    {
        CheckDataDomainSet();
        CheckCurrentUserIdSet();
#pragma warning disable CS8602 // Dereference of a possibly null reference.
        using var dataDomainScope = _dataDomain.CreateScope();
#pragma warning restore CS8602 // Dereference of a possibly null reference.
        var pageDataModel = await GetOrCreateDataModelPage(pageType, dataDomainScope);
        var userPageMetadataService = dataDomainScope.GetEntityService<UserPageMetadata>();
        var pageUserMetadata = userPageMetadataService.FindByKeyForUpdate(CurrentUserId, pageDataModel.PageId);
        if (pageUserMetadata != null)
        {
            pageUserMetadata.Data = metadata;
        }
        else
        {
            pageUserMetadata = userPageMetadataService.New();
#pragma warning disable CS8629 // Nullable value type may be null.
            pageUserMetadata.UserId = CurrentUserId.Value;
#pragma warning restore CS8629 // Nullable value type may be null.
            pageUserMetadata.PageId = pageDataModel.PageId;
            await userPageMetadataService.CreateAsync(pageUserMetadata);
        }
        await dataDomainScope.SaveAsync();
    }

    public async IAsyncEnumerable<DataSetListView> GetPageListViews(Type pageType, Type entityType)
    {
        if (_dataDomain == null)
            yield break;

        using var dataDomainScope = _dataDomain.CreateScope();
        var pageDataModel = await GetOrCreateDataModelPage(pageType, dataDomainScope);
        var listViewsSerivce = dataDomainScope.GetEntityService<PageListView>();
        foreach (var rawListViewData in from lv in listViewsSerivce.AsQueryable()
                                         where lv.PageId == pageDataModel.PageId
                                         select new
                                         {
                                             lv.Data
                                         })
        {
            var listView = DeserializeDataSetListView(rawListViewData.Data, entityType);
            if (listView != null)
                yield return listView;
        }

        // user list views
        if (CurrentUserId.HasValue)
        {
            var userListViewsService = dataDomainScope.GetEntityService<UserPageListView>();
            foreach (var rawListViewData in from lv in userListViewsService.AsQueryable()
                                             where lv.PageId == pageDataModel.PageId &&
                                                   lv.UserId == CurrentUserId.Value
                                             select new
                                             {
                                                 lv.Data
                                             })
            {
                var listView = DeserializeDataSetListView(rawListViewData.Data, entityType);
                if (listView != null)
                    yield return listView;
            }
        }
    }

    /// <summary>
    /// Deserializes a stored <see cref="DataSetListView"/> row, decoding its <see cref="DataSetListView.Filter"/>
    /// separately via <see cref="FilterRuleCodec"/> (see <see cref="DataSetListView.Filter"/>'s own doc
    /// comment for why it can't just be a normal JSON property).
    ///
    /// A payload from before this codec existed (a Bonsai/Nuqleon-serialized expression tree — see
    /// finding 2.9 of the query-remoting-and-filter-model plan) has the same non-filter shape (Name,
    /// DisplayName, Columns, SortDirection are unrelated to the filter format and always deserialize the
    /// same way) but a "Filter" value the new codec can never make sense of — its JSON object shape
    /// (Bonsai's own <c>Context</c>/<c>Expression</c>/<c>Types</c>/<c>Members</c> structure) never matches
    /// what <see cref="FilterRuleCodec.Read"/> expects, so it reliably throws
    /// <see cref="FilterRuleCodecException"/> rather than silently misreading it. On that failure: drop
    /// the filter, keep the rest of the view, log a warning — never keep a Bonsai reader around "just for
    /// migration"; that is exactly the RCE surface this phase removes. A row that fails to parse as JSON
    /// at all (should not happen — <see cref="PageListView.Data"/> is only ever written by this class) is
    /// dropped in full, also with a logged warning, rather than throwing and taking every other list view
    /// down with it.
    /// </summary>
    internal DataSetListView? DeserializeDataSetListView(string? rawData, Type entityType)
    {
        if (rawData == null)
            return null;

        JsonObject rootObject;
        try
        {
            rootObject = JsonNode.Parse(rawData)?.AsObject() ?? throw new JsonException("Expected a JSON object.");
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            Logger.Warn(ex, "Could not parse a stored list view; skipping it.");
            return null;
        }

        JsonNode? filterNode = null;
        if (rootObject.TryGetPropertyValue(nameof(DataSetListView.Filter), out var filterValue) && filterValue != null)
        {
            filterNode = filterValue;
            rootObject.Remove(nameof(DataSetListView.Filter));
        }

        DataSetListView? listView;
        try
        {
            listView = rootObject.Deserialize<DataSetListView>(SerializerOptions);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or NotSupportedException)
        {
            Logger.Warn(ex, "Could not parse a stored list view; skipping it.");
            return null;
        }

        if (listView == null)
            return null;

        if (filterNode != null)
        {
            try
            {
                listView.Filter = FilterRuleCodec.Read(filterNode, entityType);
            }
            catch (FilterRuleCodecException ex)
            {
                Logger.Warn(ex, "Could not decode the stored filter for list view '{ListViewName}'; dropping the filter, keeping the rest of the view.", listView.Name);
                listView.Filter = null;
            }
        }

        return listView;
    }

    /// <summary>
    /// Saves a dataSetListView in the database. If it already exists, it will be updated with the new version.
    /// </summary>
    /// <param name="pageType"></param>
    /// <param name="dataSetListView"></param>
    /// <param name="userSpecific">
    /// If the DataSetListView shall be written as user specific. Otherwise it is
    /// accessible to everyone.
    /// </param>
    public async Task SavePageListView(Type pageType, DataSetListView dataSetListView, bool userSpecific)
    {
        CheckDataDomainSet();
        if (userSpecific)
            CheckCurrentUserIdSet();
        if (string.IsNullOrEmpty(dataSetListView.Name))
            throw new ArgumentException("The Name property must be set of dataSetListView", nameof(dataSetListView));

        // DataSetListView.Filter is [JsonIgnore]d (see its own doc comment) and written here instead —
        // fixing a pre-existing asymmetry: this method never applied IFilterJsonConverter at all before
        // (only the read path, GetPageListViews, did), so a filter likely never actually round-tripped
        // through a save/load cycle correctly in the first place.
        var jsonObject = JsonSerializer.SerializeToNode(dataSetListView, SerializerOptions)!.AsObject();
        if (dataSetListView.Filter != null)
            jsonObject[nameof(DataSetListView.Filter)] = FilterRuleCodec.Write(dataSetListView.Filter);
        var jsonData = jsonObject.ToJsonString();

#pragma warning disable CS8602 // Dereference of a possibly null reference.
        using var dataDomainScope = _dataDomain.CreateScope();
#pragma warning restore CS8602 // Dereference of a possibly null reference.
        var pageDataModel = await GetOrCreateDataModelPage(pageType, dataDomainScope);

        if (userSpecific)
        {
            var service = dataDomainScope.GetEntityService<UserPageListView>();
            var lv = await service.FindByKeyAsync(CurrentUserId.Value, pageDataModel.PageId, dataSetListView.Name);
            if (lv == null)
            {
                lv.Data = jsonData;
                await dataDomainScope.SaveAsync();
                return;
            }

            lv = service.New();
            lv.UserId = CurrentUserId.Value;
            lv.PageId = pageDataModel.PageId;
            lv.Name = dataSetListView.Name;
            lv.Data = jsonData;
            await service.CreateAsync(lv);
            await dataDomainScope.SaveAsync();
        }
        else
        {
            var service = dataDomainScope.GetEntityService<PageListView>();
            var lv = await service.FindByKeyAsync(pageDataModel.PageId, dataSetListView.Name);
            if (lv == null)
            {
                lv.Data = jsonData;
                await dataDomainScope.SaveAsync();
                return;
            }
            lv = service.New();
            lv.PageId = pageDataModel.PageId;
            lv.Name = dataSetListView.Name;
            lv.Data = jsonData;
            await service.CreateAsync(lv);
            await dataDomainScope.SaveAsync();
        }
    }

    // TODO: implementation for ListPage, UserPageListView, UserPageMenu and UserPageMetadata
}